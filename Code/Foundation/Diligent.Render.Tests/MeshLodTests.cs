using Diligent.Core;
using Diligent.Geometry;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Render.Tests;

/// Choosing a mesh's level of detail.
public sealed class MeshLodTests
{
    private static bool Near(float a, float b, float epsilon = 0.01f) => Abs(a - b) <= epsilon;

    /// A ninety degree field of view, which makes the projection's vertical term exactly one and
    /// the arithmetic checkable by hand.
    private static ViewCamera PerspectiveCam()
    {
        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.Identity(),
            Projection = Float4x4.PerspectiveFovRH(HalfPi, 1.0f, 0.1f, 1000.0f),
        };
        return camera;
    }

    /// Three levels, taking over at a quarter and at a twentieth of the screen.
    private static StaticMesh ThreeLodMesh()
    {
        StaticMesh mesh = new StaticMesh
        {
            LodCount = 3,
        };
        mesh.LodCoverage.Add(1.0f);
        mesh.LodCoverage.Add(0.25f);
        mesh.LodCoverage.Add(0.05f);
        return mesh;
    }

    /// Coverage HALVES with distance under perspective, which is what makes the thresholds mean
    /// something in world terms.
    [Fact]
    public void CoverageHalvesWithDistance()
    {
        ViewCamera camera = PerspectiveCam();

        float near = MeshLod.LodCoverageFor(camera, new Float3(0, 0, -10.0f), 1.0f, 0.0f);
        float far = MeshLod.LodCoverageFor(camera, new Float3(0, 0, -20.0f), 1.0f, 0.0f);

        Assert.True(Near(near, 0.1f));
        Assert.True(Near(far, near * 0.5f));
    }

    /// Something BEHIND the camera clamps rather than dividing by nothing or going negative.
    [Fact]
    public void SomethingBehindTheCameraStillAnswers()
    {
        ViewCamera camera = PerspectiveCam();
        Assert.True(MeshLod.LodCoverageFor(camera, new Float3(0, 0, 5.0f), 1.0f, 0.0f) > 0.0f);
    }

    /// An orthographic view is DEPTH FREE: an object does not shrink with distance, so its coverage
    /// does not either.
    [Fact]
    public void OrthographicCoverageIgnoresDepth()
    {
        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.Identity(),
            Projection = Float4x4.OrthographicRH(10.0f, 10.0f, 0.1f, 100.0f),
        };

        float near = MeshLod.LodCoverageFor(camera, new Float3(0, 0, -1.0f), 1.0f, 0.0f);
        float far = MeshLod.LodCoverageFor(camera, new Float3(0, 0, -90.0f), 1.0f, 0.0f);
        Assert.True(Near(near, far));
    }

    /// Each unit of bias halves the effective coverage, in either direction.
    [Fact]
    public void EachUnitOfBiasHalvesTheCoverage()
    {
        ViewCamera camera = PerspectiveCam();
        float unbiased = MeshLod.LodCoverageFor(camera, new Float3(0, 0, -10.0f), 1.0f, 0.0f);

        Assert.True(Near(MeshLod.LodCoverageFor(camera, new Float3(0, 0, -10.0f), 1.0f, 1.0f),
            unbiased * 0.5f));
        Assert.True(Near(MeshLod.LodCoverageFor(camera, new Float3(0, 0, -10.0f), 1.0f, -1.0f),
            unbiased * 2.0f));
    }

    [Fact]
    public void ThePickWalksTheDescendingThresholds()
    {
        StaticMesh mesh = ThreeLodMesh();

        Assert.Equal(0u, MeshLod.PickLodLevel(mesh, 0.50f));
        Assert.Equal(0u, MeshLod.PickLodLevel(mesh, 0.25f));
        Assert.Equal(1u, MeshLod.PickLodLevel(mesh, 0.20f));
        Assert.Equal(2u, MeshLod.PickLodLevel(mesh, 0.04f));
        Assert.Equal(2u, MeshLod.PickLodLevel(mesh, 0.0f));
    }

    /// A mesh with no chain is always its only level.
    [Fact]
    public void AChainlessMeshIsAlwaysLevelZero()
    {
        StaticMesh mesh = new StaticMesh();
        Assert.Equal(0u, MeshLod.PickLodLevel(mesh, 0.0f));
        Assert.Equal(0u, MeshLod.PickLodLevel(mesh, 1.0f));
    }

    /// A malformed, non descending tail STOPS the walk rather than coarsening past it: a broken
    /// chain should not make a mesh vanish into its lowest level.
    [Fact]
    public void AMalformedTailStopsTheWalk()
    {
        StaticMesh mesh = ThreeLodMesh();
        mesh.LodCoverage[2] = 0.9f;

        Assert.Equal(0u, MeshLod.PickLodLevel(mesh, 0.5f));
    }

    /// A coverage list LONGER than the level count is clamped: selecting a level the mesh does not
    /// have would index past its submeshes.
    [Fact]
    public void TheThresholdsAreClampedToTheLevelsThatExist()
    {
        StaticMesh mesh = ThreeLodMesh();
        mesh.LodCoverage.Add(0.001f);

        Assert.Equal(3, MeshLod.MeshThresholds(mesh).Length);
        Assert.Equal(2u, MeshLod.PickLodLevel(mesh, 0.0f));
    }

    /// Hysteresis keeps the previous level NEAR A BOUNDARY, which is where an item hovering would
    /// otherwise flicker between two levels every frame.
    [Fact]
    public void HysteresisHoldsTheLevelNearABoundary()
    {
        StaticMesh mesh = ThreeLodMesh();

        // Just under the boundary: the raw pick drops a level, but the previous one is still inside
        // the band, so it stays.
        Assert.Equal(1u, MeshLod.PickLodLevel(mesh, 0.246f));
        Assert.Equal(0u, MeshLod.ApplyLodHysteresis(mesh, 0.246f, 1, 0));

        // And just over it, the other way.
        Assert.Equal(0u, MeshLod.PickLodLevel(mesh, 0.253f));
        Assert.Equal(1u, MeshLod.ApplyLodHysteresis(mesh, 0.253f, 0, 1));
    }

    /// FAR from any boundary the raw pick wins: hysteresis never pins a stale level.
    [Fact]
    public void HysteresisNeverPinsAStaleLevel()
    {
        StaticMesh mesh = ThreeLodMesh();

        Assert.Equal(0u, MeshLod.ApplyLodHysteresis(mesh, 0.8f, 0, 2));
        Assert.Equal(2u, MeshLod.ApplyLodHysteresis(mesh, 0.01f, 2, 0));
        Assert.Equal(1u, MeshLod.ApplyLodHysteresis(mesh, 0.246f, 1, 1));
    }
}
