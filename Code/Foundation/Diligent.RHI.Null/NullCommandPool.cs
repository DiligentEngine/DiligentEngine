using Diligent.Core;
using Diligent.RHI;

namespace Diligent.RHI.Null;

/// Owns ONE encoder and hands it back to every caller.
///
/// Which mirrors the real contract in the way that matters: an encoder belongs to its pool, not to
/// whoever asked for it, so DestroyEncoder releases the caller's handle without freeing anything.
///
/// What the encoder began is a recording the device's tracker counts until it is submitted, or
/// discarded by DestroyEncoder, Reset or the pool's end, so a buffer destroyed meanwhile waits.
public sealed class NullCommandPool : ICommandPool
{
    private readonly NullCommandEncoder m_encoder;
    private readonly SubmissionTracker m_tracker;
    private ulong m_bundle;

    /// `counters`, `tracker` and `pipelines` are the device's, BORROWED: the pool's encoder counts
    /// its work there and looks its bound pipelines up there, and its recordings are reported to
    /// the tracker.
    public NullCommandPool(DeviceCounterBlock? counters, SubmissionTracker tracker,
        ResourceTable<RenderPipelineTag, NullRenderPipeline>? pipelines = null)
    {
        m_encoder = new NullCommandEncoder(counters, pipelines);
        m_tracker = tracker;
    }

    public Result<ICommandEncoder> CreateEncoder()
    {
        m_tracker.End(m_encoder.Recording); // one left open by an encoder never finished
        m_encoder.Recording = m_tracker.Begin();
        return Result<ICommandEncoder>.Ok(m_encoder);
    }

    /// Drops the caller's handle, and discards what it recorded. The pool keeps the encoder alive
    /// until the pool itself goes, which is what the real backends do.
    public void DestroyEncoder(ref ICommandEncoder? encoder)
    {
        m_tracker.End(m_encoder.Recording);
        m_encoder.Recording = 0;
        encoder = null;
    }

    public void Reset() => Discard();

    public IRenderBundleEncoder? CreateRenderBundleEncoder(RenderBundleDesc desc)
    {
        // A bundle may be executed by any later command buffer until the pool resets.
        if (m_bundle == 0)
        {
            m_bundle = m_tracker.Begin();
        }

        return m_encoder.BundleEncoder;
    }

    /// What the Beef's destructor did: the pool's own end, which a device's DestroyCommandPool
    /// reaches instead, since a C# finalizer must not touch the tracker it shares.
    public void Discard()
    {
        m_tracker.End(m_encoder.Recording);
        m_tracker.End(m_encoder.CommandBuffer.Recording);
        m_tracker.End(m_bundle);
        m_encoder.Recording = 0;
        m_encoder.CommandBuffer.Recording = 0;
        m_bundle = 0;
    }
}
