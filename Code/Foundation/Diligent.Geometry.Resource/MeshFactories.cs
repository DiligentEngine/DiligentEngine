using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;

namespace Diligent.Geometry;

/// Builds a cooked mesh source into a runtime StaticMesh.
///
/// The product is PURE CPU: vertex and index arrays and a submesh table, with the renderer
/// uploading to GPU buffers separately. So the whole build, blob copy included, happens in the
/// decode stage on a worker, and finalize just hands the result over. That is the cheapest
/// possible shape for the two stage path, and it is only safe because nothing here touches the
/// manager: the content database opens its own stream per read, and the types were registered on
/// the main thread at startup.
public sealed class StaticMeshFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<StaticMesh>();

    public Type CookedType => typeof(StaticMeshSource);

    public bool SupportsAsync => true;

    public object? Create(ResourceManager manager, Instance instance) => Build(instance);

    public object? DecodeStage(Instance instance) => Build(instance);

    public object? FinalizeStage(ResourceManager manager, object decoded) => decoded;

    /// A SkinnedMeshSource IS a StaticMeshSource, so a reference typed as StaticMesh can
    /// legitimately name a skinned asset. Build the REAL SkinnedMesh in that case: filling only
    /// the static half would silently drop the skin stream, and the mesh could then never animate
    /// while looking perfectly fine.
    private static StaticMesh? Build(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        ISerializable? source = instance.ReadObject();

        if (source is SkinnedMeshSource skinned)
        {
            if (!skinned.HasParallelSkinningStream)
            {
                return null;
            }

            SkinnedMesh skinnedMesh = new SkinnedMesh();
            skinned.FillSkinned(skinnedMesh);
            return skinnedMesh;
        }

        if (source is StaticMeshSource staticSource)
        {
            StaticMesh mesh = new StaticMesh();
            staticSource.FillStatic(mesh);
            return mesh;
        }

        return null;
    }
}

/// Builds a cooked skinned mesh source into a runtime SkinnedMesh. Pure CPU, for the same reason
/// as StaticMeshFactory, so the decode stage does the whole build.
public sealed class SkinnedMeshFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<SkinnedMesh>();

    public Type CookedType => typeof(SkinnedMeshSource);

    public bool SupportsAsync => true;

    public object? Create(ResourceManager manager, Instance instance) => Build(instance);

    public object? DecodeStage(Instance instance) => Build(instance);

    public object? FinalizeStage(ResourceManager manager, object decoded) => decoded;

    private static SkinnedMesh? Build(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        if (instance.ReadObject() is not SkinnedMeshSource skinned)
        {
            return null;
        }

        // A stream that is not parallel to the vertices means the payload was read at the wrong
        // offset. Fail the build rather than animate garbage.
        if (!skinned.HasParallelSkinningStream)
        {
            return null;
        }

        SkinnedMesh mesh = new SkinnedMesh();
        skinned.FillSkinned(mesh);
        return mesh;
    }
}

/// Registration for the geometry resource types.
///
/// Calling this stays the application's business, the same as everywhere else: WHEN the
/// serializable table is populated and which factories a host wants are not decisions this
/// project should make for it.
[SerializableRegistry]
public static partial class GeometryResources
{
    private static ResourceModule? s_module;

    /// This library's resource module: its type registration and the factory descriptions the
    /// engine composition creates from, built on first use so no static initialisation order
    /// matters. The factories belong here, with the resources they produce, not with an engine
    /// subsystem and not with an executable.
    public static ResourceModule Module => s_module ??= new ResourceModule("geometry",
        () => RegisterAll(),
        [
            ResourceFactoryDesc.ByDefault<StaticMesh, StaticMeshSource, StaticMeshFactory>(),
            ResourceFactoryDesc.ByDefault<SkinnedMesh, SkinnedMeshSource, SkinnedMeshFactory>(),
        ]);

    /// Registers the mesh factories with a manager. The manager does not take ownership, so the
    /// caller keeps the factories alive for as long as it keeps the manager.
    public static void AddFactories(ResourceManager manager, StaticMeshFactory staticMeshes,
        SkinnedMeshFactory skinnedMeshes)
    {
        ArgumentNullException.ThrowIfNull(manager);

        manager.AddFactory(staticMeshes);
        manager.AddFactory(skinnedMeshes);
    }
}
