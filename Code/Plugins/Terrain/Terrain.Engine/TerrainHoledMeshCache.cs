using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.RHI;

namespace Terrain;

/// The holed chunks' index buffers, cached per heightfield.
///
/// A chunk whose sample block holds a cut sample cannot draw the shared grid, so it gets its
/// own index buffer per level, built by the terrain mesh's holed walk and rebuilt in place
/// when the heightfield's version moves: a cut, a fill or a sculpt.
///
/// Keyed by the heightfield's UID rather than its reference, the way every other terrain cache
/// is, and the buffers are destroyed through the device, which keeps them for frames in flight.
public sealed unsafe class TerrainHoledMeshCache
{
    private readonly List<Entry> m_entries = [];

    public int Count => m_entries.Count;

    /// The holed chunk records held for a heightfield, nought meaning none: the test's
    /// observable.
    public int MeshCount(ulong uid)
    {
        foreach (Entry entry in m_entries)
        {
            if (entry.Key == uid)
            {
                return entry.Meshes.Count;
            }
        }

        return 0;
    }

    /// The holed chunks' meshes for a field at a version, empty when it has no holes at all:
    /// built on a miss or a stale version, else the cached set.
    ///
    /// The span is the CACHE's own storage; the extraction copies it into the frame arena.
    public ReadOnlySpan<HoledChunkMesh> GetOrBuild(IDevice device,
        Diligent.Heightfield.Heightfield field, ReadOnlySpan<TerrainChunk> chunks, ulong version)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(field);

        foreach (Entry entry in m_entries)
        {
            if (entry.Key != field.Uid)
            {
                continue;
            }

            if (entry.Version != version)
            {
                Release(device, entry);
                Build(device, field, chunks, entry);
                entry.Version = version;
            }

            return CollectionsMarshal.AsSpan(entry.Meshes);
        }

        // The common terrain: no entry and no allocation.
        if (!field.HasHoles)
        {
            return default;
        }

        Entry fresh = new Entry
        {
            Key = field.Uid,
            Version = version,
        };

        Build(device, field, chunks, fresh);
        m_entries.Add(fresh);
        return CollectionsMarshal.AsSpan(fresh.Meshes);
    }

    /// Drops every entry, which a scene destroy or a shutdown does; the device keeps the
    /// buffers for frames in flight.
    public void Clear(IDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        foreach (Entry entry in m_entries)
        {
            Release(device, entry);
        }

        m_entries.Clear();
    }

    private static void Build(IDevice device, Diligent.Heightfield.Heightfield field,
        ReadOnlySpan<TerrainChunk> chunks, Entry entry)
    {
        entry.Meshes.Clear();

        List<uint> indices = [];
        for (int i = 0; i < chunks.Length; i++)
        {
            TerrainChunk chunk = chunks[i];

            // The shared grid, or nothing at all.
            if (!chunk.HasHoles || chunk.AllCut)
            {
                continue;
            }

            HoledChunkMesh mesh = new HoledChunkMesh { ChunkIndex = (uint)i };
            for (uint lod = 0; lod <= TerrainMesh.MaxChunkLod; lod++)
            {
                // The DRAW rule: a quad goes only when every sample in its block is cut, and
                // the HOLES pixel shaders' mask shapes the rim inside the ones that stay.
                TerrainMesh.BuildHoledChunkIndices(field, chunk.GridX0, chunk.GridZ0, lod,
                    indices, out uint surface, false);
                mesh.IndexCounts[(int)lod] = (uint)indices.Count;
                mesh.SurfaceIndexCounts[(int)lod] = surface;

                // This level's quads all went: no buffer, and so no draw.
                if (indices.Count == 0)
                {
                    continue;
                }

                BufferDesc desc = new BufferDesc
                {
                    Size = (ulong)indices.Count * sizeof(uint),
                    Usage = BufferUsage.Index | BufferUsage.CopyDst,
                    Memory = MemoryLocation.CpuToGpu,
                    Label = "terrain.holed.indices",
                };

                if (!device.CreateBuffer(desc).TryGetValue(out BufferHandle buffer))
                {
                    mesh.IndexCounts[(int)lod] = 0;
                    continue;
                }

                void* mapped = device.Map(buffer);
                if (mapped != null)
                {
                    CollectionsMarshal.AsSpan(indices)
                        .CopyTo(new Span<uint>(mapped, indices.Count));
                    device.Unmap(buffer);
                }

                mesh.IndexBuffers[(int)lod] = buffer;
            }

            entry.Meshes.Add(mesh);
        }
    }

    private static void Release(IDevice device, Entry entry)
    {
        for (int i = 0; i < entry.Meshes.Count; i++)
        {
            HoledChunkMesh mesh = entry.Meshes[i];
            for (uint lod = 0; lod <= TerrainMesh.MaxChunkLod; lod++)
            {
                if (mesh.IndexBuffers[(int)lod].IsValid)
                {
                    BufferHandle buffer = mesh.IndexBuffers[(int)lod];
                    device.DestroyBuffer(ref buffer);
                    mesh.IndexBuffers[(int)lod] = buffer;
                }
            }

            entry.Meshes[i] = mesh;
        }

        entry.Meshes.Clear();
    }

    private sealed class Entry
    {
        public ulong Key;
        public ulong Version;

        public List<HoledChunkMesh> Meshes { get; } = [];
    }
}
