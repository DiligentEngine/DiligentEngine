using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.RHI;

namespace Diligent.Render;

/// Where one mesh lives on the GPU, ready to bind and draw.
///
/// The buffers are POOLED and shared, so a mesh is a pair of offsets into them rather than a pair
/// of buffers of its own. A skinned mesh carries a parallel skinning stream in a second vertex
/// buffer, which the skinned pipeline binds beside the first.
public struct GpuMesh
{
    /// Bytes a vertex takes in a mesh's depth stream: float3 position, float2 uv.
    public const uint DepthStreamStride = 20;

    public BufferHandle VertexBuffer = BufferHandle.Invalid;
    public ulong VertexOffset = 0;

    public BufferHandle IndexBuffer = BufferHandle.Invalid;
    public ulong IndexOffset = 0;
    public uint IndexCount = 0;
    public IndexFormat IndexFormat = IndexFormat.UInt32;

    /// Invalid for a static mesh.
    public BufferHandle SkinBuffer = BufferHandle.Invalid;
    public ulong SkinOffset = 0;

    /// The depth only stream of a static mesh (position + uv, DepthStreamStride bytes a vertex,
    /// VertexLayoutType.DepthStream): what its shadow and depth prepass draws read, a fraction of
    /// the full vertex. Invalid for a skinned mesh, whose depth draws take the full stream.
    public BufferHandle DepthBuffer = BufferHandle.Invalid;
    public ulong DepthOffset = 0;

    public GpuMesh()
    {
    }

    /// A static mesh's depth stream, built from its full vertices: each one's position and uv,
    /// packed.
    ///
    /// The Beef wrote through a moving `uint8*` into the list's storage. This writes the two fields
    /// with MemoryMarshal over a span of the same storage, which needs no unsafe block and cannot
    /// run past the end.
    public static void BuildDepthStream(ReadOnlySpan<StaticMeshVertex> vertices, List<byte> outStream)
    {
        ArgumentNullException.ThrowIfNull(outStream);

        outStream.Clear();
        CollectionsMarshal.SetCount(outStream, vertices.Length * (int)DepthStreamStride);
        Span<byte> stream = CollectionsMarshal.AsSpan(outStream);

        for (int i = 0; i < vertices.Length; i++)
        {
            Span<byte> slot = stream.Slice(i * (int)DepthStreamStride, (int)DepthStreamStride);
            MemoryMarshal.Write(slot, vertices[i].Position);
            MemoryMarshal.Write(slot[12..], vertices[i].TexCoord);
        }
    }
}
