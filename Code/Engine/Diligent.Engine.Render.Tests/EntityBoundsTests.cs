using Diligent.Core;
using Diligent.Geometry;
using Diligent.Render;
using Diligent.Scenes;
using Xunit;
using static Diligent.Engine.Render.Tests.Near;

namespace Diligent.Engine.Render.Tests;

/// The render managers measure their entities for the scene (ISceneEntityBounds): a mesh
/// through its world matrix, an instanced set by its merged sphere once extraction has
/// measured it.
public sealed class EntityBoundsTests
{
    [Fact]
    public void AMeshMeasuresThroughItsWorldMatrixAndASetByItsSphere()
    {
        using Scene scene = new Scene("world");
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();
        InstancedMeshComponentManager sets = scene.AddSystem<InstancedMeshComponentManager>();
        StaticMesh cube = Primitives.Cube(1.0f);
        AABB local = cube.Bounds;
        Assert.True(local.IsValid());

        // A mesh scaled 2 and moved: its bounds through that matrix.
        EntityHandle crate = scene.CreateEntity("crate");
        Transform transform = new Transform
        {
            Position = new Float3(3.0f, 0.0f, 0.0f),
            Scale = new Float3(2.0f, 2.0f, 2.0f),
        };
        scene.SetLocalTransform(crate, transform);
        _ = meshes.Add(crate);
        scene.UpdateTransforms();

        // No mesh assigned yet.
        Assert.False(scene.EntityWorldBounds(crate, out _));
        meshes.Edit(crate).Mesh.SetDirect(cube);
        Assert.True(scene.EntityWorldBounds(crate, out AABB meshBounds));
        Assert.True(IsNear(meshBounds.Min.X, 3.0f + (2.0f * local.Min.X)));
        Assert.True(IsNear(meshBounds.Max.X, 3.0f + (2.0f * local.Max.X)));
        Assert.True(IsNear(meshBounds.Max.Y, 2.0f * local.Max.Y));

        // An instanced set: nothing until extraction has measured it, then its merged sphere.
        EntityHandle scatter = scene.CreateEntity("scatter");
        scene.SetLocalPosition(scatter, new Float3(-5.0f, 0.0f, 0.0f));
        sets.Add(scatter).Mesh.SetDirect(cube);
        scene.UpdateTransforms();

        // Not measured by extraction yet.
        Assert.False(scene.EntityWorldBounds(scatter, out _));
        using ExtractedScene snapshot = new ExtractedScene();
        RenderExtract.ExtractInstancedMeshesInto(scene, snapshot);
        Assert.True(scene.EntityWorldBounds(scatter, out AABB sphere));
        Assert.True(IsNear(sphere.Center().X, -5.0f));
        Assert.True(sphere.Extents().X > 0.0f);

        // An entity with neither.
        Assert.False(scene.EntityWorldBounds(scene.CreateEntity("empty"), out _));
    }
}
