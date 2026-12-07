using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Geometry;
using Xunit;

namespace Diligent.Render.Tests;

/// The mesh upload cache: a mesh's streams reach the GPU once and are reused after.
public sealed class GpuMeshCacheTests
{
    [Fact]
    public void AMeshUploadsOnceAndIsReusedAfter()
    {
        using RenderHarness harness = new RenderHarness();
        using GpuMeshCache cache = new GpuMeshCache(harness.Device);

        StaticMesh cube = Primitives.Cube(1.0f);

        Assert.True(cache.GetOrUpload(cube).TryGetValue(out GpuMesh uploaded));
        Assert.True(uploaded.VertexBuffer.IsValid);
        Assert.True(uploaded.IndexBuffer.IsValid);
        Assert.Equal(cube.IndexCount, uploaded.IndexCount);
        Assert.Equal(1, cache.Size);

        // The SAME entry comes back, rather than the streams being sent again.
        Assert.True(cache.GetOrUpload(cube).TryGetValue(out GpuMesh again));
        Assert.Equal(uploaded.VertexBuffer, again.VertexBuffer);
        Assert.Equal(uploaded.VertexOffset, again.VertexOffset);
        Assert.Equal(uploaded.IndexOffset, again.IndexOffset);
        Assert.Equal(1, cache.Size);
    }

    /// Two meshes are two entries, and they land at DIFFERENT places in the pooled buffers: the
    /// pool is shared, so an offset collision would draw one mesh's indices over the other's
    /// vertices.
    [Fact]
    public void ASecondMeshIsItsOwnEntry()
    {
        using RenderHarness harness = new RenderHarness();
        using GpuMeshCache cache = new GpuMeshCache(harness.Device);

        StaticMesh cube = Primitives.Cube(1.0f);
        StaticMesh sphere = Primitives.Sphere(1.0f, 8, 4);

        Assert.True(cache.GetOrUpload(cube).TryGetValue(out GpuMesh first));
        Assert.True(cache.GetOrUpload(sphere).TryGetValue(out GpuMesh second));

        Assert.Equal(sphere.IndexCount, second.IndexCount);
        Assert.Equal(2, cache.Size);
        Assert.True((first.VertexBuffer != second.VertexBuffer)
            || (first.VertexOffset != second.VertexOffset));
    }

    [Fact]
    public void ClearingFreesEverything()
    {
        using RenderHarness harness = new RenderHarness();
        using GpuMeshCache cache = new GpuMeshCache(harness.Device);

        StaticMesh cube = Primitives.Cube(1.0f);

        Assert.True(cache.GetOrUpload(cube).IsOk);
        Assert.Equal(1, cache.Size);

        cache.Clear();
        Assert.Equal(0, cache.Size);

        // And it still works after, rather than being left in a torn down state.
        Assert.True(cache.GetOrUpload(cube).IsOk);
        Assert.Equal(1, cache.Size);
    }

    /// NO MESH is a normal state and uploads nothing. A mesh with an empty stream is not normal,
    /// but the draw path is indexed only, so it would draw nothing anyway: it is refused rather
    /// than cached as a draw of no triangles.
    [Fact]
    public void NothingAndAnEmptyMeshUploadNothing()
    {
        using RenderHarness harness = new RenderHarness();
        using GpuMeshCache cache = new GpuMeshCache(harness.Device);

        Assert.True(cache.GetOrUpload(null).IsError);

        StaticMesh empty = new StaticMesh();
        Assert.True(cache.GetOrUpload(empty).IsError);
        Assert.Equal(0, cache.Size);
    }

    /// A mesh that is gone gives its streams back once the frames in flight are past, and the next
    /// mesh is placed in what it left.
    ///
    /// The Beef deleted the mesh outright. A C# mesh goes when it is collected, so the one that
    /// must die is made and dropped inside a method of its own (a local would still be rooted in
    /// this frame) and the collection is then ASSERTED rather than assumed: the whole case rests on
    /// the cache seeing a dead life token, so a mesh that survived would make it pass for the wrong
    /// reason.
    [Fact]
    public void AMeshGoneGivesItsStreamsBackAfterTheFramesInFlight()
    {
        using RenderHarness harness = new RenderHarness();
        using GpuMeshCache cache = new GpuMeshCache(harness.Device, 2);

        StaticMesh keep = Primitives.Cube(1.0f);
        Assert.True(cache.GetOrUpload(keep).IsOk);

        WeakReference<StaticMeshLife> gone = UploadAndDrop(cache);
        Assert.Equal(2, cache.Size);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(gone.TryGetTarget(out _), "the dropped mesh was collected");

        cache.Tick();
        Assert.Equal(1, cache.Size);
        Assert.Equal(1, cache.RetiredCount);

        // The frames in flight may still draw it.
        Assert.Equal(0ul, cache.FreeVertexBytes);
        cache.Tick();
        Assert.Equal(1, cache.RetiredCount);
        cache.Tick();
        Assert.Equal(0, cache.RetiredCount);
        ulong freed = cache.FreeVertexBytes;
        Assert.True(freed > 0);

        StaticMesh next = Primitives.Cube(2.0f);
        Assert.True(cache.GetOrUpload(next).IsOk);

        // Placed in what the sphere left.
        Assert.True(cache.FreeVertexBytes < freed);

        // The kept meshes stay rooted to here, so only the dropped one was ever collectable.
        GC.KeepAlive(keep);
        GC.KeepAlive(next);
    }

    /// A mesh rebuilt in place (ContentChanged) uploads again rather than keeping its first upload.
    [Fact]
    public void AMeshRebuiltInPlaceUploadsAgain()
    {
        using RenderHarness harness = new RenderHarness();
        using GpuMeshCache cache = new GpuMeshCache(harness.Device);

        StaticMesh mesh = Primitives.Cube(1.0f);
        Assert.True(cache.GetOrUpload(mesh).TryGetValue(out GpuMesh first));

        // Unchanged: the same upload.
        Assert.True(cache.GetOrUpload(mesh).TryGetValue(out GpuMesh again));
        Assert.Equal(first.VertexOffset, again.VertexOffset);

        StaticMesh bigger = Primitives.Sphere(1.0f, 16, 8);
        mesh.Vertices.Clear();
        foreach (StaticMeshVertex vertex in bigger.Vertices)
        {
            mesh.Vertices.Add(vertex);
        }

        // Sized first: Add writes into the count.
        mesh.Indices.Resize(bigger.IndexCount);
        for (uint i = 0; i < bigger.IndexCount; i++)
        {
            mesh.Indices.Add(bigger.Indices.Get(i));
        }

        mesh.ContentChanged();

        Assert.True(cache.GetOrUpload(mesh).TryGetValue(out GpuMesh rebuilt));

        // The new geometry, not the cube's.
        Assert.Equal(bigger.IndexCount, rebuilt.IndexCount);
        Assert.NotEqual(first.VertexOffset, rebuilt.VertexOffset);

        // The cube's streams wait for the frames in flight.
        Assert.Equal(1, cache.RetiredCount);
        Assert.Equal(1, cache.Size);
    }

    /// A static mesh has a depth stream of its positions and uvs (what its shadow and depth prepass
    /// draws read), a skinned one none.
    [Fact]
    public void AStaticMeshHasADepthStreamOfItsPositionsAndUvsASkinnedOneNone()
    {
        using RenderHarness harness = new RenderHarness();
        using GpuMeshCache cache = new GpuMeshCache(harness.Device);
        StaticMesh cube = Primitives.Cube(1.0f);
        Assert.True(cache.GetOrUpload(cube).TryGetValue(out GpuMesh uploaded));
        Assert.True(uploaded.DepthBuffer.IsValid);

        // Each vertex's position then uv, packed: 20 bytes, not the full 52.
        List<byte> stream = [];
        GpuMesh.BuildDepthStream(CollectionsMarshal.AsSpan(cube.Vertices), stream);
        Assert.Equal((int)cube.VertexCount * (int)GpuMesh.DepthStreamStride, stream.Count);

        int uvs = 0;
        ReadOnlySpan<byte> bytes = CollectionsMarshal.AsSpan(stream);
        for (int i = 0; i < cube.Vertices.Count; i++)
        {
            StaticMeshVertex vertex = cube.Vertices[i];
            ReadOnlySpan<byte> at =
                bytes.Slice(i * (int)GpuMesh.DepthStreamStride, (int)GpuMesh.DepthStreamStride);
            Assert.Equal(vertex.Position, MemoryMarshal.Read<Float3>(at));
            Assert.Equal(vertex.TexCoord, MemoryMarshal.Read<Float2>(at[12..]));
            if (vertex.TexCoord != new Float2(0, 0))
            {
                uvs++;
            }
        }

        Assert.True(uvs > 0, "the cube's uvs are not all zero, so the check reads them");

        // A skinned mesh's depth draws take its full stream and its skinning: no depth stream.
        SkinnedMesh skinned = new SkinnedMesh();
        for (uint i = 0; i < 3; i++)
        {
            skinned.Vertices.Add(new StaticMeshVertex(new Float3(i, 0.0f, 0.0f),
                new Float3(0.0f, 1.0f, 0.0f), new Float2(0.0f, 0.0f), 0xFFFFFFFF,
                new Float3(1.0f, 0.0f, 0.0f)));
            VertexSkinning skin = new VertexSkinning
            {
                Weights = new Float4(1.0f, 0.0f, 0.0f, 0.0f),
            };
            skinned.Skinning.Add(skin);
        }

        skinned.Indices.Resize(3);
        skinned.Indices.AddTriangle(0, 1, 2);
        Assert.True(cache.GetOrUpload(skinned).TryGetValue(out GpuMesh deformed));
        Assert.False(deformed.DepthBuffer.IsValid);
        Assert.True(deformed.SkinBuffer.IsValid);
    }

    /// Uploads a mesh and keeps no reference to it, so the collector may take it once this returns.
    /// NoInlining matters: inlined, the mesh would be a local of the caller and stay rooted there.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<StaticMeshLife> UploadAndDrop(GpuMeshCache cache)
    {
        StaticMesh gone = Primitives.Sphere(1.0f, 16, 8);
        Assert.True(cache.GetOrUpload(gone).IsOk);
        return gone.Life;
    }
}
