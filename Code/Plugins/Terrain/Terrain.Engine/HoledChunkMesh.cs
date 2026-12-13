using Diligent.Core;
using Diligent.RHI;

namespace Terrain;

/// The index buffers of ONE holed chunk, per level of detail.
///
/// Built on the CPU by the terrain mesh's holed index walk whenever the heightfield's version
/// changes, owned by the manager's cache, and copied into the frame arena BY VALUE: the
/// device keeps the buffers themselves for the frames using them.
///
/// A chunk with no holes draws the renderer's shared grid instead, which is the common case
/// and costs nothing.
///
/// Its three per level arrays are INLINE buffers, which is what keeps the record a value the
/// frame can copy: a C# array field would put them on the heap and share them between copies.
/// Buffer8 covers the seven levels (MaxChunkLod + 1).
public struct HoledChunkMesh
{
    public uint ChunkIndex;
    public Buffer8<BufferHandle> IndexBuffers;
    public Buffer8<uint> IndexCounts;
    public Buffer8<uint> SurfaceIndexCounts;

    public HoledChunkMesh()
    {
    }
}
