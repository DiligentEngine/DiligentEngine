using Wgpu;

namespace Diligent.RHI.WebGPU;

/// A finished render bundle: pre-recorded commands a pass can replay.
///
/// Owned by the encoder that made it, which releases it.
public sealed unsafe class WebGpuRenderBundle : IRenderBundle
{
    private WGPURenderBundle* m_handle;

    /// What it recorded, counted each time it is executed.
    public RecordedCounts Counts;

    /// The aspects it leaves unwritten, and its label: a pass that executes it checks them
    /// (WebGPU refuses a bundle that may write an aspect the pass holds read-only).
    public bool DepthReadOnly;

    public bool StencilReadOnly;

    /// A plain string where Beef owned an appendable String it deleted: nothing appends to it,
    /// so there is nothing to own.
    public string Label = string.Empty;

    public WGPURenderBundle* Handle => m_handle;

    /// TAKES the handle.
    public void Adopt(WGPURenderBundle* bundle)
    {
        Release();
        m_handle = bundle;
    }

    /// Releases whatever is held. Called by the owner, where Beef had a destructor.
    public void Release()
    {
        if (m_handle != null)
        {
            WgpuNative.wgpuRenderBundleRelease(m_handle);
            m_handle = null;
        }
    }
}
