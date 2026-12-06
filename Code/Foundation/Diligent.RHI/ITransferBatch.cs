using System;
using Diligent.Core;

namespace Diligent.RHI;

/// Batches CPU to GPU writes through staging memory.
///
/// Batched because each write would otherwise want its own staging allocation and its own
/// submission; collecting them lets the backend use one staging buffer and one copy.
public interface ITransferBatch
{
    void WriteBuffer(BufferHandle dst, ulong dstOffset, ReadOnlySpan<byte> data);

    void WriteTexture(TextureHandle dst, ReadOnlySpan<byte> data, TextureDataLayout layout,
        Extent3D extent, uint mipLevel = 0, uint arrayLayer = 0);

    /// Submits everything staged and WAITS for it.
    Result Submit();

    /// Submits everything staged and signals fence with signalValue when the GPU is done, rather
    /// than blocking.
    Result SubmitAsync(IFence fence, ulong signalValue);

    /// Drops what is staged so the batch can be filled again.
    void Reset();

    void Destroy();
}
