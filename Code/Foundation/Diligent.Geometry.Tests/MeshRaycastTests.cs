using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Geometry.Tests;

/// A ray against a mesh's triangles: the nearest hit, from either side, and its nearest corner.
public class MeshRaycastTests
{
    [Fact]
    public void TheNearestTriangleHitFromEitherSideAndItsNearestCorner()
    {
        // A 2 unit cube centred on the origin: its faces at plus and minus 1.
        StaticMesh cube = Primitives.Cube(2.0f);

        // Straight down onto the top face: the hit at y = 1, the normal facing the ray.
        Assert.True(MeshRaycast.Raycast(cube, new Float3(0.6f, 5.0f, 0.7f),
            new Float3(0, -1, 0), 100.0f, out MeshRayHit hit));
        Assert.True(Near(hit.Distance, 4.0f));
        Assert.True(Near(hit.Position.Y, 1.0f));
        Assert.True(Near(hit.Normal.Y, 1.0f));

        // The corner nearest (0.6, 1, 0.7) is the top face's (1, 1, 1).
        Float3 corner = MeshRaycast.NearestCorner(hit);
        Assert.True(Near(corner.X, 1.0f));
        Assert.True(Near(corner.Y, 1.0f));
        Assert.True(Near(corner.Z, 1.0f));

        // From inside, the far face counts too (both faces).
        Assert.True(MeshRaycast.Raycast(cube, new Float3(0, 0, 0), new Float3(1, 0, 0), 100.0f,
            out hit));
        Assert.True(Near(hit.Distance, 1.0f));

        // A distance in units of an unnormalized direction (a world ray in the mesh's space).
        Assert.True(MeshRaycast.Raycast(cube, new Float3(0.2f, 5.0f, 0.2f),
            new Float3(0, -2, 0), 100.0f, out hit));
        Assert.True(Near(hit.Distance, 2.0f));

        // Out of reach, or past it: no hit.
        Assert.False(MeshRaycast.Raycast(cube, new Float3(5, 5, 5), new Float3(0, 1, 0), 100.0f,
            out hit));
        Assert.False(MeshRaycast.Raycast(cube, new Float3(0.2f, 5.0f, 0.2f),
            new Float3(0, -1, 0), 3.5f, out hit));

        // A mesh without triangles on the CPU never hits.
        StaticMesh empty = new StaticMesh();
        Assert.False(MeshRaycast.Raycast(empty, new Float3(0, 5, 0), new Float3(0, -1, 0),
            100.0f, out hit));
    }

    private static bool Near(float a, float b) => Abs(a - b) < 1e-4f;
}
