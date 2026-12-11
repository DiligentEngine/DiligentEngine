using Diligent.Core;
using Diligent.Geometry;
using Diligent.Scenes;
using Xunit;
using static Diligent.Engine.Render.Tests.Near;

namespace Diligent.Engine.Render.Tests;

/// The meshes answer rays against what they draw (ISceneSurfaceQuery): the nearest hit among
/// them, the hit triangle's nearest corner in world space (scaled and moved), the entities a
/// caller turns away, and inactive ones never.
public sealed class SurfaceQueryTests
{
    [Fact]
    public void ARayFindsTheNearestMeshAndTheVertexNearestItsHit()
    {
        using Scene scene = new Scene("world");
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();

        // Faces at plus and minus 1.
        StaticMesh cube = Primitives.Cube(2.0f);

        // A cube at x = 10, doubled: its faces at plus and minus 2 about (10, 0, 0).
        EntityHandle nearCube = scene.CreateEntity("near");
        Transform transform = new Transform
        {
            Position = new Float3(10.0f, 0.0f, 0.0f),
            Scale = new Float3(2.0f, 2.0f, 2.0f),
        };
        scene.SetLocalTransform(nearCube, transform);
        meshes.Add(nearCube).Mesh.SetDirect(cube);

        // A second cube behind it, at x = 20.
        EntityHandle farCube = scene.CreateEntity("far");
        scene.SetLocalPosition(farCube, new Float3(20.0f, 0.0f, 0.0f));
        meshes.Add(farCube).Mesh.SetDirect(cube);
        scene.UpdateTransforms();

        // Along +x through (0, 0.5, 0.3): the near cube's face at x = 8 first.
        Assert.True(scene.RaycastSurface(new Float3(0, 0.5f, 0.3f), new Float3(1, 0, 0), 100.0f,
            null, out SceneSurfaceHit hit));
        Assert.Equal(nearCube, hit.Entity);
        Assert.True(IsNear(hit.Distance, 8.0f) && IsNear(hit.Position.X, 8.0f));
        Assert.True(IsNear(hit.Normal.X, -1.0f));

        // The face's corners are (8, +-2, +-2); the one nearest (8, 0.5, 0.3) is (8, 2, 2).
        Assert.True(IsNear(hit.Vertex.X, 8.0f) && IsNear(hit.Vertex.Y, 2.0f)
            && IsNear(hit.Vertex.Z, 2.0f));

        // Turn the near cube away (a dragged entity never snaps onto itself): the far one.
        Assert.True(scene.RaycastSurface(new Float3(0, 0.5f, 0.3f), new Float3(1, 0, 0), 100.0f,
            entity => entity != nearCube, out hit));
        Assert.Equal(farCube, hit.Entity);
        Assert.True(IsNear(hit.Distance, 19.0f));

        // Out of reach: a miss.
        Assert.False(scene.RaycastSurface(new Float3(0, 0.5f, 0.3f), new Float3(1, 0, 0), 5.0f,
            null, out hit));

        // An inactive entity draws nothing, so a ray meets nothing of it.
        scene.SetActive(nearCube, false);
        Assert.True(scene.RaycastSurface(new Float3(0, 0.5f, 0.3f), new Float3(1, 0, 0), 100.0f,
            null, out hit));
        Assert.Equal(farCube, hit.Entity);
    }
}
