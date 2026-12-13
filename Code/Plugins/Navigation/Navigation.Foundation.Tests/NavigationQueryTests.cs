using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Xunit;
using static Navigation.Tests.NavigationFixture;

namespace Navigation.Tests;

/// Pathfinding, and the debug surface the mesh reports.
public class NavigationQueryTests
{
    /// A straight line through an obstacle has to DETOUR, and a destination that is not on the
    /// mesh at all fails rather than quietly answering something.
    [Fact]
    public void APathRoutesAroundAnObstacleAndAnOffMeshEndFails()
    {
        List<byte> blob = [];
        Assert.True(BakeGround(blob, 10.0f, true).IsOk);

        using NavigationMesh mesh = new NavigationMesh();
        Assert.True(mesh.Load(CollectionsMarshal.AsSpan(blob)).IsOk);
        Assert.True(mesh.IsValid);

        using NavigationMeshQuery query = new NavigationMeshQuery(mesh);
        Assert.True(query.IsValid);

        NavigationPath path = new NavigationPath();
        Assert.True(query.FindPath(new Float3(-8, 0, 0), new Float3(8, 0, 0), path).IsOk);
        Assert.True(path.Complete);
        Assert.True(path.Corners.Count >= 3, "a start, a detour corner and an end");

        float maxAbsZ = 0.0f;
        foreach (Float3 corner in path.Corners)
        {
            maxAbsZ = MathF.Max(maxAbsZ, MathF.Abs(corner.Z));
        }

        // The box is two either side of the line, which runs along z of nought.
        Assert.True(maxAbsZ > 1.5f, "it went round rather than through");

        NavigationPath offMesh = new NavigationPath();
        Assert.True(query.FindPath(new Float3(-8, 0, 0), new Float3(100, 0, 100),
            offMesh).IsError);
        Assert.False(offMesh.Complete);
    }

    /// A destination on the mesh but UNREACHABLE is reported rather than failed: the corners
    /// lead as far as they can, which is almost always what a caller wants.
    [Fact]
    public void ADisconnectedDestinationIsReportedIncompleteRatherThanFailed()
    {
        List<Float3> verts = [];
        List<uint> indices = [];

        // Two islands with a gap: both ends snap onto the mesh, and nothing joins them.
        AddGround(verts, indices, -10, -3, -5, 5);
        AddGround(verts, indices, 3, 10, -5, 5);

        List<byte> blob = [];
        Assert.True(NavigationMeshBuilder.Build(verts.ToArray(), indices.ToArray(),
            new NavigationBakeParams(), blob).IsOk);

        using NavigationMesh mesh = new NavigationMesh();
        Assert.True(mesh.Load(CollectionsMarshal.AsSpan(blob)).IsOk);
        using NavigationMeshQuery query = new NavigationMeshQuery(mesh);
        Assert.True(query.IsValid);

        NavigationPath path = new NavigationPath();
        Assert.True(query.FindPath(new Float3(-6, 0, 0), new Float3(6, 0, 0), path).IsOk,
            "both ends are on it");
        Assert.False(path.Complete, "and there is no way between them");
    }

    [Fact]
    public void TheNearestPointSnapsOntoTheMesh()
    {
        List<byte> blob = [];
        Assert.True(BakeGround(blob, 10.0f).IsOk);

        using NavigationMesh mesh = new NavigationMesh();
        Assert.True(mesh.Load(CollectionsMarshal.AsSpan(blob)).IsOk);
        using NavigationMeshQuery query = new NavigationMeshQuery(mesh);

        // Above the floor, within the search box.
        Assert.True(query.FindNearestPoint(new Float3(3.0f, 2.0f, 3.0f), out Float3 onMesh));
        Assert.True(MathF.Abs(onMesh.Y) < 1.0f);
        Assert.True(MathF.Abs(onMesh.X - 3.0f) < 1.0f);

        // Nowhere near it.
        Assert.False(query.FindNearestPoint(new Float3(500.0f, 0.0f, 500.0f), out _));
    }

    /// The debug triangles come off the LIVE mesh, which is exactly what queries path on: an
    /// outline captured at bake time would hide a load or version drift rather than show it.
    [Fact]
    public void TheDebugTrianglesEnumerateTheLiveSurface()
    {
        List<byte> blob = [];
        Assert.True(BakeGround(blob, 10.0f).IsOk);

        using NavigationMesh mesh = new NavigationMesh();
        Assert.True(mesh.Load(CollectionsMarshal.AsSpan(blob)).IsOk);

        List<Float3> tris = [];
        mesh.DebugTriangles(tris);
        Assert.NotEmpty(tris);
        Assert.True((tris.Count % 3) == 0, "whole triangles");

        // Everything sits within the ground, allowing a cell of slack at the edges.
        const float Pad = 0.3f + 0.001f;
        foreach (Float3 v in tris)
        {
            Assert.True(v.X >= -10.0f - Pad);
            Assert.True(v.X <= 10.0f + Pad);
            Assert.True(v.Z >= -10.0f - Pad);
            Assert.True(v.Z <= 10.0f + Pad);
        }

        // APPENDS rather than fills, so several meshes may draw into one buffer.
        int firstCount = tris.Count;
        mesh.DebugTriangles(tris);
        Assert.Equal(firstCount * 2, tris.Count);
    }

    /// A query over a mesh that holds nothing is INVALID rather than crashing, and every call
    /// on it is a no-op.
    [Fact]
    public void AQueryOverAnEmptyMeshIsSafelyInvalid()
    {
        using NavigationMesh mesh = new NavigationMesh();
        Assert.False(mesh.IsValid);

        using NavigationMeshQuery query = new NavigationMeshQuery(mesh);
        Assert.False(query.IsValid);

        NavigationPath path = new NavigationPath();
        Assert.True(query.FindPath(new Float3(0, 0, 0), new Float3(1, 0, 1), path).IsError);
        Assert.False(query.FindNearestPoint(new Float3(0, 0, 0), out _));

        // And so is a crowd.
        using NavigationCrowd crowd = new NavigationCrowd(mesh, 4, 0.6f);
        Assert.False(crowd.IsValid);
        Assert.False(crowd.AddAgent(new Float3(0, 0, 0), new NavigationAgentParams()).IsValid);
        Assert.False(crowd.IsAgentValid(NavigationAgentId.Invalid));
    }
}
