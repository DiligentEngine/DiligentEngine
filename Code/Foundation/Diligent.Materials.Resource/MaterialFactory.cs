namespace Diligent.Materials.Resource;

using System;
using Diligent.Content;
using Diligent.Core.Logging;
using Diligent.Resource;
using Diligent.Shaders;
using Diligent.Shaders.Resource;
using Diligent.Textures.Resource;

/// Builds an authored material source into a runtime material.
///
/// It BINDS the referenced shader and textures through the manager mid build, which records
/// the dependency edges: reloading a shader or a texture then reloads every material that
/// referenced it, without anything here having to know who did.
///
/// The product is the data only material. Its GPU bind group layout is still inferred later
/// by the material system, which is what keeps this layer device free.
public sealed class MaterialFactory : IResourceFactory
{
    /// BORROWED; null in a host without one.
    private readonly ShaderSystem? m_system;

    public MaterialFactory()
    {
    }

    /// With the shader system (borrowed; may be null): the factory re-lays each material's
    /// effect groups on the effects' live tables, by what its shader's vertex stage declares (a
    /// material saved before an effect existed gains its group; one whose shader no longer
    /// declares the effect loses it). Without one, a material keeps the groups its source
    /// carries, which is all it needs to draw them.
    public MaterialFactory(ShaderSystem? system) => m_system = system;

    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<Material>();

    public Type CookedType => typeof(MaterialSource);

    /// NOT async: the build binds other resources through the manager, and the manager is
    /// the main thread's.
    public bool SupportsAsync => false;

    public object? Create(ResourceManager manager, Instance instance)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(instance);

        if (instance.ReadObject() is not MaterialSource source)
        {
            return null;
        }

        if (!ForwardMaterialContract.IsComplete(source, out string missing))
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Materials: material '{source.Name}' is missing the forward shader property '{missing}'. The source is stale; re-create the material.");
            return null;
        }

        // Where the material's effects are declared: the shader's vertex variants, and the
        // shader system serving the effects' tables (a custom shader's own, else the host's).
        ShaderNames names = ResolveShaderName(manager, source);

        // A distortion material draws an offset, which only a distortion surface writes, and such
        // a surface draws nothing else: a pair that disagrees would draw a colour as an offset, or
        // an offset as a colour.
        bool distortion = source.BlendMode == BlendMode.Distortion;
        if (distortion != names.DistortionSurface)
        {
            if (distortion)
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"Materials: material '{source.Name}' has the Distortion blend but its shader '{names.Name}' is not a distortion surface (// surface: distortion).");
            }
            else
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"Materials: material '{source.Name}' draws with the distortion surface '{names.Name}' but its blend is {source.BlendMode}, not Distortion.");
            }

            return null;
        }
        ShaderSystem? effectSystem = names.EffectSystem;
        Shaders.ShaderFlags vertexVariants = names.VertexVariants;
        if ((effectSystem == null) && (m_system != null) && (names.Name.Length != 0))
        {
            effectSystem = m_system;
            vertexVariants = m_system.DeclaredVariants(names.Name, Shaders.ShaderStage.Vertex);
        }

        Material material = source.ToMaterial(names.Name);
        material.DepthShaderName = names.DepthName;
        material.PickShaderName = names.PickName;

        // An empty library says nothing (a shader system with no corpus): the stored groups
        // stand.
        if ((effectSystem != null) && !effectSystem.Effects.IsEmpty)
        {
            material.AdoptDeclaredEffects(effectSystem.Effects.All, vertexVariants);
        }

        BindDefaultTextures(manager, source, material);
        return material;
    }

    /// The cooked shader's name, or the builtin named directly when there is no resource to
    /// point at; and the shader's own depth and pick programs, where the material needs them.
    ///
    /// ANSWERS a record where the Beef filled an out-string and two `ref` parameters: six
    /// results of one lookup read better as one value than as five slots the caller declares.
    private static ShaderNames ResolveShaderName(ResourceManager manager, MaterialSource source)
    {
        string name = string.Empty;
        string depthName = string.Empty;
        string pickName = string.Empty;
        ShaderSystem? effectSystem = null;
        Shaders.ShaderFlags vertexVariants = Shaders.ShaderFlags.None;
        bool distortionSurface = false;

        if (source.ShaderId != Guid.Empty)
        {
            // The bind is what records the material to shader edge, so this is not merely
            // a lookup: it is how a shader reload reaches every material using it.
            Proxy<ShaderResource> shader = manager.Bind<ShaderResource>(source.ShaderId);
            if (shader.Get != null)
            {
                name = shader.Get.Name;
                bool masked = source.BlendMode == BlendMode.Masked;
                depthName = shader.Get.DepthProgram(masked);
                pickName = shader.Get.PickProgram(masked);
                effectSystem = shader.Get.System;
                vertexVariants = shader.Get.VertexVariants;
                distortionSurface = shader.Get.IsDistortionSurface;
            }
        }

        if (name.Length == 0)
        {
            name = source.ShaderName;
        }

        return new ShaderNames(name, depthName, pickName, effectSystem, vertexVariants,
            distortionSurface);
    }

    /// Resolves the stored texture slots and installs them as the material's defaults.
    ///
    /// A slot that cannot be filled is left UNBOUND rather than failing the material: the
    /// system substitutes a neutral texture, so a material whose textures are not cooked yet
    /// still draws.
    private static void BindDefaultTextures(ResourceManager manager, MaterialSource source,
        Material material)
    {
        int count = System.Math.Min(source.TextureSlots.Count, source.TextureIds.Count);
        for (int i = 0; i < count; i++)
        {
            Guid id = source.TextureIds[i];
            if (id == Guid.Empty)
            {
                continue;
            }

            string slot = source.TextureSlots[i];

            // Routed by the manager's own async flag, which whatever is driving the load
            // sets. A direct bind never consults it, and THIS loop is where a serial load
            // stalls: a scene's worth of textures decoded on the calling thread, inside
            // material builds.
            Proxy<Texture> texture = manager.AsyncBindsEnabled
                ? manager.BindAsync<Texture>(id)
                : manager.Bind<Texture>(id);

            if (texture.Get == null)
            {
                // Still decoding on a worker, or waiting for the cook: the slot stays unbound
                // QUIETLY, because the recorded edge brings this material back once the texture
                // settles or is built.
                if ((texture.State == ResourceState.Pending) || (texture.State == ResourceState.Unbuilt))
                {
                    continue;
                }

                GlobalLogger.Log(LogLevel.Warning,
                    $"Materials: material '{source.Name}' slot '{slot}' failed to bind. No product, or no texture factory registered.");
                continue;
            }

            if (!texture.Get.View.IsValid)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Materials: material '{source.Name}' slot '{slot}' has no GPU view.");
                continue;
            }

            if (!material.FindProperty(slot, out _))
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Materials: material '{source.Name}' has no texture property named '{slot}' in its layout.");
                continue;
            }

            // The material holds the texture whose view it draws with. HANDED OVER rather than
            // shared: C#'s ResourceHold has one owner, which is the material, where the Beef's
            // was a shared object the factory then released its own share of.
            material.SetDefaultTexture(slot, texture.Get.View, new ResourceHold(texture.Handle));
        }
    }

    /// What one shader lookup answers.
    private readonly record struct ShaderNames(string Name, string DepthName, string PickName,
        ShaderSystem? EffectSystem, Shaders.ShaderFlags VertexVariants, bool DistortionSurface);
}
