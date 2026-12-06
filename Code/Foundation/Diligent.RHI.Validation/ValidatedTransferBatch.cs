using System;
using System.Globalization;
using Diligent.Core;

namespace Diligent.RHI.Validation;

/// Watches an upload batch: what it is handed, and whether it is used after it is gone.
public sealed class ValidatedTransferBatch : ITransferBatch
{
    private readonly ITransferBatch m_inner;
    private bool m_destroyed;
    private int m_pendingWrites;

    public ValidatedTransferBatch(ITransferBatch inner) => m_inner = inner;

    public ITransferBatch Inner => m_inner;

    public void WriteBuffer(BufferHandle dst, ulong dstOffset, ReadOnlySpan<byte> data)
    {
        if (Destroyed("WriteBuffer"))
        {
            return;
        }

        if (!dst.IsValid)
        {
            ValidationLog.Error("TransferBatch.WriteBuffer: dst is null");
            return;
        }

        // An empty write is not recorded: there is nothing to stage, and counting it would make a
        // batch of nothing look like a batch with work in it.
        if (data.IsEmpty)
        {
            ValidationLog.Warn("TransferBatch.WriteBuffer: data is empty");
            return;
        }

        m_pendingWrites++;
        m_inner.WriteBuffer(dst, dstOffset, data);
    }

    public void WriteTexture(TextureHandle dst, ReadOnlySpan<byte> data, TextureDataLayout layout,
        Extent3D extent, uint mipLevel = 0, uint arrayLayer = 0)
    {
        if (Destroyed("WriteTexture"))
        {
            return;
        }

        if (!dst.IsValid)
        {
            ValidationLog.Error("TransferBatch.WriteTexture: dst is null");
            return;
        }

        if (data.IsEmpty)
        {
            ValidationLog.Warn("TransferBatch.WriteTexture: data is empty");
            return;
        }

        // A zero in any dimension writes nothing, which is almost always a size that was never
        // filled in rather than a deliberate empty write. Depth is checked too: a flat write into
        // a volume is the same mistake.
        if ((extent.Width == 0) || (extent.Height == 0) || (extent.Depth == 0))
        {
            ValidationLog.Error("TransferBatch.WriteTexture: extent has a zero dimension");
            return;
        }

        m_pendingWrites++;
        m_inner.WriteTexture(dst, data, layout, extent, mipLevel, arrayLayer);
    }

    public Result Submit()
    {
        if (Destroyed("Submit"))
        {
            return ErrorCode.Unknown;
        }

        if (m_pendingWrites == 0)
        {
            ValidationLog.Warn("TransferBatch.Submit: no writes were recorded");
        }

        Result result = m_inner.Submit();
        m_pendingWrites = 0;
        return result;
    }

    public Result SubmitAsync(IFence fence, ulong signalValue)
    {
        if (Destroyed("SubmitAsync"))
        {
            return ErrorCode.Unknown;
        }

        if (fence == null)
        {
            ValidationLog.Error("TransferBatch.SubmitAsync: fence is null");
            return ErrorCode.Unknown;
        }

        if (m_pendingWrites == 0)
        {
            ValidationLog.Warn("TransferBatch.SubmitAsync: no writes were recorded");
        }

        if (fence is ValidatedFence validated)
        {
            validated.RecordSignal(signalValue);
            Result wrapped = m_inner.SubmitAsync(validated.Inner, signalValue);
            m_pendingWrites = 0;
            return wrapped;
        }

        Result result = m_inner.SubmitAsync(fence, signalValue);
        m_pendingWrites = 0;
        return result;
    }

    public void Reset()
    {
        m_pendingWrites = 0;
        m_inner.Reset();
    }

    public void Destroy()
    {
        if (m_destroyed)
        {
            ValidationLog.Warn("TransferBatch.Destroy: already destroyed");
            return;
        }

        m_destroyed = true;
        m_inner.Destroy();
    }

    private bool Destroyed(string operation)
    {
        if (!m_destroyed)
        {
            return false;
        }

        ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
            $"TransferBatch.{operation}: the batch is already destroyed"));
        return true;
    }
}
