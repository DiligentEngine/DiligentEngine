using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;

namespace Diligent.Engine.Render;

/// The cooked Environment Profile: the environment's value fields, written by the same
/// serializer as the scene's block. No source: a profile IS the source.
///
/// Describes itself rather than carrying [Serialized], because its fields are a settings block's
/// values and the block's own serializer is what writes them.
public sealed class EnvironmentProfileSource : ISerializable
{
    public EnvironmentSettings Values { get; } = new EnvironmentSettings();

    public void Serialize(ISerializer ar) =>
        RenderSettingsValues.SerializeEnvironment(ar, Values, true);
}

/// The cooked Post Process Profile. One cooked before the antialiasing mode left it is cooked
/// again (its builder's version), never read.
public sealed class PostProcessProfileSource : ISerializable
{
    public PostProcessSettings Values { get; } = new PostProcessSettings();

    public void Serialize(ISerializer ar) =>
        RenderSettingsValues.SerializePost(ar, Values, false);
}

/// The cooked Render Quality: a quality level's values.
public sealed class RenderQualitySource : ISerializable
{
    public RenderQualitySettings Values { get; } = new RenderQualitySettings();

    public void Serialize(ISerializer ar) => Values.SerializeValues(ar);
}

/// Loads an Environment Profile, binding its sky texture through the manager. The bind records
/// the dependency, so a texture's reload reaches the profile; it is the manager's to write on the
/// thread that owns it, hence synchronous.
public sealed class EnvironmentProfileFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<EnvironmentProfile>();

    public Type CookedType => typeof(EnvironmentProfileSource);

    public object? Create(ResourceManager manager, Instance instance)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(instance);

        if (instance.ReadObject() is not EnvironmentProfileSource source)
        {
            return null;
        }

        EnvironmentProfile profile = new EnvironmentProfile();
        source.Values.CopyTo(profile.Values);
        profile.Values.SkyTexture.Bind(manager);
        return profile;
    }
}

/// Loads a Post Process Profile, binding its grading lookup texture.
public sealed class PostProcessProfileFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<PostProcessProfile>();

    public Type CookedType => typeof(PostProcessProfileSource);

    public object? Create(ResourceManager manager, Instance instance)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(instance);

        if (instance.ReadObject() is not PostProcessProfileSource source)
        {
            return null;
        }

        PostProcessProfile profile = new PostProcessProfile();
        source.Values.CopyTo(profile.Values);
        profile.Values.GradingLut.Bind(manager);
        return profile;
    }
}

/// Loads a quality level (it references nothing).
public sealed class RenderQualityFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<RenderQualityLevel>();

    public Type CookedType => typeof(RenderQualitySource);

    public object? Create(ResourceManager manager, Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        if (instance.ReadObject() is not RenderQualitySource source)
        {
            return null;
        }

        RenderQualityLevel quality = new RenderQualityLevel();
        source.Values.CopyTo(quality.Values);
        return quality;
    }
}

/// Registration for the render profiles and the quality levels: their cooked records and the
/// factories that load them, a resource module of the render domain.
public static class RenderProfileResources
{
    private static ResourceModule? s_module;

    public static ResourceModule Module => s_module ??= new ResourceModule(
        "render.profiles",
        () => RegisterAll(),
        [
            ResourceFactoryDesc.ByDefault<EnvironmentProfile, EnvironmentProfileSource,
                EnvironmentProfileFactory>(),
            ResourceFactoryDesc.ByDefault<PostProcessProfile, PostProcessProfileSource,
                PostProcessProfileFactory>(),
            ResourceFactoryDesc.ByDefault<RenderQualityLevel, RenderQualitySource,
                RenderQualityFactory>(),
        ]);

    /// Into the global registry unless another is given. The records describe themselves rather
    /// than carrying [Serialized], so they are named here.
    ///
    /// THE IDS ARE THIS ENGINE'S, not the Beef's: a type id is a hash of the QUALIFIED name, so
    /// these read `Diligent.Engine.Render.*` where the Beef wrote `Sedulous.Engine.Render.*`.
    /// That is open question 5's clean break, and what the content migration re-stamps.
    public static void RegisterAll(SerializableRegistry? registry = null)
    {
        SerializableRegistry target = registry ?? GlobalSerializableRegistry.Current;
        target.Register(
            TypeId.Of("Diligent.Engine.Render.EnvironmentProfileSource"),
            () => new EnvironmentProfileSource());
        target.Register(
            TypeId.Of("Diligent.Engine.Render.PostProcessProfileSource"),
            () => new PostProcessProfileSource());
        target.Register(
            TypeId.Of("Diligent.Engine.Render.RenderQualitySource"),
            () => new RenderQualitySource());
    }
}
