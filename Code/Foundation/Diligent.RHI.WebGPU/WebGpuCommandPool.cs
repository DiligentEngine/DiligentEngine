using System.Collections.Generic;
using Diligent.Core;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// The pool, which is bookkeeping rather than a pool.
///
/// WebGPU has no pool object: encoders come straight from the device and are one shot. So this
/// OWNS the encoder wrappers it hands out and releases them in Cleanup, and Reset does nothing
/// for them, each wrapper already opening a fresh encoder after it finishes.
public sealed unsafe class WebGpuCommandPool : ICommandPool
{
    private WGPUDevice* m_device;

    /// BORROWED: the device owns it and it outlives every pool.
    private WebGpuBlitHelper? m_blitHelper;

    private readonly List<WebGpuCommandEncoder> m_encoders = [];
    private readonly List<WebGpuRenderBundleEncoder> m_bundleEncoders = [];

    /// The device's counts, BORROWED, handed to every encoder this pool makes.
    public DeviceCounterBlock? Counters;

    /// The device's tables, BORROWED, by which its encoders look their buffer handles up.
    public WebGpuTables? Tables;

    public void Initialize(WGPUDevice* device, WebGpuBlitHelper blitHelper)
    {
        m_device = device;
        m_blitHelper = blitHelper;
    }

    public Result<ICommandEncoder> CreateEncoder()
    {
        WebGpuCommandEncoder encoder = new WebGpuCommandEncoder();
        encoder.Initialize(m_device, m_blitHelper!);
        encoder.Counters = Counters;
        encoder.Tables = Tables;
        m_encoders.Add(encoder);
        return Result<ICommandEncoder>.Ok(encoder);
    }

    public void DestroyEncoder(ref ICommandEncoder? encoder)
    {
        if (encoder is WebGpuCommandEncoder wrapped)
        {
            m_encoders.Remove(wrapped);

            // Released, not just dropped: the wrapper holds an open WGPUCommandEncoder, which
            // is unmanaged. Vulkan's pool only clears its lists here, a command buffer handle
            // there belonging to the pool itself.
            wrapped.Destroy();
        }

        encoder = null;
    }

    /// Nothing to recycle for the encoders: a one shot encoder re-opens lazily.
    public void Reset()
    {
        // The ENCODERS are not released here, matching the Vulkan pool: a caller may reset and
        // then destroy an encoder it still holds, and releasing them here would make that a
        // use after free. Each one already re-opens a fresh WGPUCommandEncoder after Finish,
        // so there is nothing to recycle for them.
        //
        // The BUNDLE ENCODERS are. The renderer's parallel emit mints one per worker pool
        // EVERY frame and relies on this reset to reclaim it: "the pool never holds an open
        // primary list and its per frame reset stays legal on every backend", as ForwardPass
        // puts it. A pool that reset nothing would accumulate those for its whole life,
        // holding a finished WGPURenderBundle each and, through it, every resource that bundle
        // referenced. Vulkan's pool has always reclaimed them here.
        foreach (WebGpuRenderBundleEncoder bundleEncoder in m_bundleEncoders)
        {
            bundleEncoder.Destroy();
        }

        m_bundleEncoders.Clear();
    }

    public IRenderBundleEncoder? CreateRenderBundleEncoder(RenderBundleDesc desc)
    {
        WebGpuRenderBundleEncoder encoder = new WebGpuRenderBundleEncoder
        {
            Tables = Tables,
        };

        if (encoder.Initialize(m_device, desc).IsError)
        {
            encoder.Destroy();
            return null;
        }

        m_bundleEncoders.Add(encoder);
        return encoder;
    }

    /// Releases everything the pool still owns, where Beef deleted its lists' items.
    ///
    /// Unlike Vulkan's, each wrapper here holds an unmanaged handle of its own, so clearing
    /// the lists is not enough: a collector that forgot them would leak a WGPUCommandEncoder
    /// and a WGPURenderBundle apiece.
    public void Cleanup()
    {
        foreach (WebGpuCommandEncoder encoder in m_encoders)
        {
            encoder.Destroy();
        }

        m_encoders.Clear();

        foreach (WebGpuRenderBundleEncoder bundleEncoder in m_bundleEncoders)
        {
            bundleEncoder.Destroy();
        }

        m_bundleEncoders.Clear();
    }
}
