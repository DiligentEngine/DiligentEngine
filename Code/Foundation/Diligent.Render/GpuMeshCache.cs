using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.RHI;

namespace Diligent.Render;

/// Uploads a mesh's streams on first use and keeps them while the mesh lives.
///
/// A mesh that is gone (Tick finds its life token dead) or rebuilt in place (its ContentVersion
/// moved) has its streams retired: they wait out the frames in flight, which may still draw from
/// them, and then go back to the pools for later uploads to reuse.
///
/// The streams are SUB ALLOCATED from shared pools rather than given buffers of their own, so a
/// scene of a thousand meshes is a handful of buffers: a mesh records its pool buffer and its
/// offsets, and a draw binds with those.
///
/// Part of the scene agnostic renderer: it consumes geometry rather than a scene.
public sealed class GpuMeshCache : IDisposable
{
    private const ulong VertexChunk = 4 * 1024 * 1024;
    private const ulong IndexChunk = 1 * 1024 * 1024;

    /// A safe offset alignment for a vertex stream.
    private const ulong VertexAlign = 16;

    /// Covers both index widths.
    private const ulong IndexAlign = 4;

    /// How many times an unusable mesh is complained about before it goes quiet.
    private const int WarnLimit = 8;

    private static int s_warned;

    private readonly IQueue? m_queue;
    private readonly uint m_framesInFlight;
    private readonly GpuBufferPool m_vertexPool;
    private readonly GpuBufferPool m_indexPool;
    private readonly GpuBufferPool m_skinPool;

    /// Static meshes' depth streams (position + uv).
    private readonly GpuBufferPool m_depthPool;

    /// Keyed by the mesh's IDENTITY, never its reference: a collected mesh must not have its
    /// geometry inherited by whatever comes after it.
    private readonly Dictionary<ulong, Entry> m_cache = [];

    /// Streams of meshes gone or rebuilt, waiting out the frames in flight before reuse.
    private readonly List<Retired> m_retired = [];

    /// `framesInFlight` is how many Ticks a retired mesh's streams are kept for before they are
    /// reused, since the frames still in flight may draw from them.
    public GpuMeshCache(IDevice device, uint framesInFlight = 3)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_queue = device.GetQueue(QueueType.Graphics, 0);
        m_framesInFlight = (framesInFlight < 1) ? 1 : framesInFlight;
        m_vertexPool = new GpuBufferPool(device, BufferUsage.Vertex | BufferUsage.CopyDst,
            VertexChunk, "mesh.vertexPool");
        m_indexPool = new GpuBufferPool(device, BufferUsage.Index | BufferUsage.CopyDst,
            IndexChunk, "mesh.indexPool");
        m_skinPool = new GpuBufferPool(device, BufferUsage.Vertex | BufferUsage.CopyDst,
            VertexChunk, "mesh.skinPool");
        m_depthPool = new GpuBufferPool(device, BufferUsage.Vertex | BufferUsage.CopyDst,
            VertexChunk, "mesh.depthPool");
    }

    public int Size => m_cache.Count;

    public int RetiredCount => m_retired.Count;

    /// Bytes of vertex streams given back for reuse.
    public ulong FreeVertexBytes => m_vertexPool.FreeBytes;

    /// Uploads a mesh the first time it is asked for, and again when its geometry was rebuilt in
    /// place (ContentVersion), and answers where it lives.
    ///
    /// An error when there is nothing to draw. NO MESH is a normal state and stays silent; a mesh
    /// with an empty stream is not, and says so a few times before going quiet, since a broken mesh
    /// is resubmitted every frame.
    public Result<GpuMesh> GetOrUpload(StaticMesh? mesh)
    {
        if (mesh == null)
        {
            return Result<GpuMesh>.Fail(ErrorCode.Unknown);
        }

        // The draw path is indexed only, so either stream being empty means nothing would be
        // drawn: almost always a construction bug in whatever produced the mesh.
        if ((mesh.VertexCount == 0) || (mesh.IndexCount == 0))
        {
            if (s_warned < WarnLimit)
            {
                s_warned++;
                string name = string.IsNullOrEmpty(mesh.Name) ? "<unnamed>" : mesh.Name;
                string suffix = (s_warned == WarnLimit)
                    ? "; further such warnings are suppressed" : string.Empty;
                Console.Error.WriteLine($"GpuMeshCache: mesh '{name}' has {mesh.VertexCount} vertices and {mesh.IndexCount} indices, so there is nothing to draw{suffix}");
            }

            return Result<GpuMesh>.Fail(ErrorCode.Unknown);
        }

        if (m_cache.TryGetValue(mesh.Uid, out Entry cached))
        {
            if (cached.Version == mesh.ContentVersion)
            {
                return Result<GpuMesh>.Ok(cached.Gpu);
            }

            // Rebuilt in place: the old streams go once the GPU is done with them.
            Retire(cached);
            _ = m_cache.Remove(mesh.Uid);
        }

        GpuBufferAlloc vertices = m_vertexPool.Allocate(mesh.VertexDataSize, VertexAlign);
        GpuBufferAlloc indices = m_indexPool.Allocate(mesh.Indices.DataSize, IndexAlign);
        if (!vertices.Ok || !indices.Ok)
        {
            return Result<GpuMesh>.Fail(ErrorCode.Unknown);
        }

        // A skinned mesh carries a parallel stream of joints and weights, in its own pool.
        ReadOnlySpan<VertexSkinning> skinning = mesh.SkinningStream;
        bool hasSkin = mesh.IsSkinned && !skinning.IsEmpty;
        ulong skinSize = hasSkin
            ? (ulong)skinning.Length * (ulong)Marshal.SizeOf<VertexSkinning>() : 0;
        GpuBufferAlloc skin = default;
        if (hasSkin)
        {
            skin = m_skinPool.Allocate(skinSize, VertexAlign);
            if (!skin.Ok)
            {
                return Result<GpuMesh>.Fail(ErrorCode.Unknown);
            }
        }

        // A static mesh's depth stream: what its shadow and depth prepass draws read.
        List<byte> depthStream = [];
        GpuBufferAlloc depth = default;
        if (!mesh.IsSkinned)
        {
            GpuMesh.BuildDepthStream(CollectionsMarshal.AsSpan(mesh.Vertices), depthStream);
            depth = m_depthPool.Allocate((ulong)depthStream.Count, VertexAlign);
            if (!depth.Ok)
            {
                return Result<GpuMesh>.Fail(ErrorCode.Unknown);
            }
        }

        GpuMesh gpuMesh = new GpuMesh
        {
            VertexBuffer = vertices.Buffer,
            VertexOffset = vertices.Offset,
            IndexBuffer = indices.Buffer,
            IndexOffset = indices.Offset,
            IndexCount = mesh.IndexCount,
            IndexFormat = (mesh.Indices.IndexFormat == IndexBuffer.Format.U16)
                ? IndexFormat.UInt16 : IndexFormat.UInt32,
        };

        if (hasSkin)
        {
            gpuMesh.SkinBuffer = skin.Buffer;
            gpuMesh.SkinOffset = skin.Offset;
        }

        if (depth.Ok)
        {
            gpuMesh.DepthBuffer = depth.Buffer;
            gpuMesh.DepthOffset = depth.Offset;
        }

        Upload(mesh, gpuMesh, skinning, hasSkin, depthStream);

        Entry entry = new Entry
        {
            Gpu = gpuMesh,
            Life = mesh.Life,
            Version = mesh.ContentVersion,
            Vertex = vertices,
            VertexSize = mesh.VertexDataSize,
            Index = indices,
            IndexSize = mesh.Indices.DataSize,
        };

        if (hasSkin)
        {
            entry.Skin = skin;
            entry.SkinSize = skinSize;
        }

        if (depth.Ok)
        {
            entry.Depth = depth;
            entry.DepthSize = (ulong)depthStream.Count;
        }

        m_cache[mesh.Uid] = entry;
        return Result<GpuMesh>.Ok(gpuMesh);
    }

    /// Once a frame: retired streams old enough that no frame in flight reads them go back to the
    /// pools, and the streams of meshes that are gone are retired.
    public void Tick()
    {
        for (int i = m_retired.Count - 1; i >= 0; i--)
        {
            Retired retired = m_retired[i];
            if (retired.FramesLeft <= 1)
            {
                m_vertexPool.Free(retired.Vertex, retired.VertexSize);
                m_indexPool.Free(retired.Index, retired.IndexSize);
                m_skinPool.Free(retired.Skin, retired.SkinSize);
                m_depthPool.Free(retired.Depth, retired.DepthSize);
                m_retired.RemoveAt(i);
                continue;
            }

            retired.FramesLeft--;
            m_retired[i] = retired;
        }

        List<ulong> gone = [];
        foreach (KeyValuePair<ulong, Entry> pair in m_cache)
        {
            // The Beef asked WeakRef.IsAlive; TryGetTarget is the same question.
            if (!pair.Value.Life.TryGetTarget(out _))
            {
                gone.Add(pair.Key);
            }
        }

        foreach (ulong uid in gone)
        {
            if (m_cache.TryGetValue(uid, out Entry entry))
            {
                Retire(entry);
                _ = m_cache.Remove(uid);
            }
        }
    }

    /// Frees every pooled buffer and the cache with them.
    ///
    /// The Beef also called Forget on each entry's life token, its WeakRef over a reference counted
    /// object needing that; a C# WeakReference needs nothing.
    public void Clear()
    {
        m_vertexPool.Clear();
        m_indexPool.Clear();
        m_skinPool.Clear();
        m_depthPool.Clear();
        m_cache.Clear();
        m_retired.Clear();
    }

    /// DISPOSABLE where the Beef had a destructor: the pools hold device buffers.
    public void Dispose()
    {
        Clear();
        m_vertexPool.Dispose();
        m_indexPool.Dispose();
        m_skinPool.Dispose();
        m_depthPool.Dispose();
    }

    /// Queues an entry's streams to wait out the frames in flight.
    private void Retire(Entry entry)
    {
        m_retired.Add(new Retired
        {
            Vertex = entry.Vertex,
            Index = entry.Index,
            Skin = entry.Skin,
            Depth = entry.Depth,
            VertexSize = entry.VertexSize,
            IndexSize = entry.IndexSize,
            SkinSize = entry.SkinSize,
            DepthSize = entry.DepthSize,
            FramesLeft = m_framesInFlight,
        });
    }

    private void Upload(StaticMesh mesh, GpuMesh gpuMesh, ReadOnlySpan<VertexSkinning> skinning,
        bool hasSkin, List<byte> depthStream)
    {
        if (m_queue == null)
        {
            return;
        }

        if (!m_queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch)
            || (batch == null))
        {
            return;
        }

        try
        {
            batch.WriteBuffer(gpuMesh.VertexBuffer, gpuMesh.VertexOffset, mesh.VertexData);
            batch.WriteBuffer(gpuMesh.IndexBuffer, gpuMesh.IndexOffset, mesh.Indices.RawData);

            if (hasSkin)
            {
                batch.WriteBuffer(gpuMesh.SkinBuffer, gpuMesh.SkinOffset,
                    MemoryMarshal.AsBytes(skinning));
            }

            if (gpuMesh.DepthBuffer.IsValid)
            {
                batch.WriteBuffer(gpuMesh.DepthBuffer, gpuMesh.DepthOffset,
                    CollectionsMarshal.AsSpan(depthStream));
            }

            _ = batch.Submit();
        }
        finally
        {
            m_queue.DestroyTransferBatch(ref batch);
        }
    }

    private struct Entry
    {
        public GpuMesh Gpu;

        /// Held WEAKLY: it dies with the mesh, which is how the cache learns the mesh is gone.
        public WeakReference<StaticMeshLife> Life;

        /// The mesh's ContentVersion this upload was made from.
        public uint Version;

        public GpuBufferAlloc Vertex;
        public GpuBufferAlloc Index;
        public GpuBufferAlloc Skin;
        public GpuBufferAlloc Depth;
        public ulong VertexSize;
        public ulong IndexSize;
        public ulong SkinSize;
        public ulong DepthSize;
    }

    private struct Retired
    {
        public GpuBufferAlloc Vertex;
        public GpuBufferAlloc Index;
        public GpuBufferAlloc Skin;
        public GpuBufferAlloc Depth;
        public ulong VertexSize;
        public ulong IndexSize;
        public ulong SkinSize;
        public ulong DepthSize;
        public uint FramesLeft;
    }
}
