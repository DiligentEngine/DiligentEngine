using System;
using Diligent.Core;
using Diligent.RHI;

namespace Diligent.RHI.Null;

/// Accepts writes and drops them. Submitting SUCCEEDS, and the async form signals its fence at
/// once, so a caller that waits on the upload makes progress instead of hanging.
public sealed class NullTransferBatch : ITransferBatch
{
    /// The device's counts, BORROWED.
    public DeviceCounterBlock? Counters;

    public void WriteBuffer(BufferHandle dst, ulong dstOffset, ReadOnlySpan<byte> data) =>
        Counters?.Transfer((ulong)data.Length);

    public void WriteTexture(TextureHandle dst, ReadOnlySpan<byte> data, TextureDataLayout layout,
        Extent3D extent, uint mipLevel = 0, uint arrayLayer = 0) =>
        Counters?.Transfer((ulong)data.Length);

    public Result Submit() => Result.Ok;

    public Result SubmitAsync(IFence fence, ulong signalValue)
    {
        if (fence is NullFence nullFence)
        {
            nullFence.Signal(signalValue);
        }

        return Result.Ok;
    }

    public void Reset()
    {
    }

    public void Destroy()
    {
    }
}
