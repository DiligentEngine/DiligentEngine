using System;
using Diligent.Content;
using Diligent.Pipeline.Core;

namespace Diligent.Geometry.Pipeline;

/// The geometry domain's New Asset creators: one per primitive shape, a static mesh under Meshes/
/// unless a group was picked.
public static class GeometryCreators
{
    public static void Register(AssetCreatorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _ = registry.Register(new AssetCreator("Cube", "Primitives", typeof(StaticMeshAsset),
            context => CreatePrimitive(context.Target, context.NameOr("Cube"),
                Primitives.Cube())).Under("Meshes"));
        _ = registry.Register(new AssetCreator("Sphere", "Primitives", typeof(StaticMeshAsset),
            context => CreatePrimitive(context.Target, context.NameOr("Sphere"),
                Primitives.Sphere())).Under("Meshes"));
        _ = registry.Register(new AssetCreator("Plane", "Primitives", typeof(StaticMeshAsset),
            context => CreatePrimitive(context.Target, context.NameOr("Plane"),
                Primitives.Plane())).Under("Meshes"));
        _ = registry.Register(new AssetCreator("Cylinder", "Primitives", typeof(StaticMeshAsset),
            context => CreatePrimitive(context.Target, context.NameOr("Cylinder"),
                Primitives.Cylinder())).Under("Meshes"));
        _ = registry.Register(new AssetCreator("Cone", "Primitives", typeof(StaticMeshAsset),
            context => CreatePrimitive(context.Target, context.NameOr("Cone"),
                Primitives.Cone())).Under("Meshes"));
        _ = registry.Register(new AssetCreator("Torus", "Primitives", typeof(StaticMeshAsset),
            context => CreatePrimitive(context.Target, context.NameOr("Torus"),
                Primitives.Torus())).Under("Meshes"));
    }

    /// A static mesh asset authored from an in memory mesh, uniquely named in `target`: the
    /// creators' body, and the new-project seed's.
    ///
    /// The Beef deleted the mesh on the way out, having taken it; here the collector does that.
    public static Instance? CreatePrimitive(Group? target, string baseName, StaticMesh? mesh)
    {
        if ((target == null) || (mesh == null))
        {
            return null;
        }

        string name = target.UniqueInstanceName(baseName);
        Instance? instance = target.CreateInstance(name, typeof(StaticMeshAsset).FullName!);
        if (instance == null)
        {
            return null;
        }

        StaticMeshAsset asset = new StaticMeshAsset();
        MeshImporter.Import(mesh, asset);
        return MeshAssetStorage.WriteStatic(instance, asset).IsOk ? instance : null;
    }
}
