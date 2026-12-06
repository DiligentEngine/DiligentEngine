using System.Threading;

namespace Diligent.RHI;

/// A device's counts, for the profiler's counters: totals since it was made (a reader takes
/// differences per frame) and what it holds now.
public struct DeviceCounters
{
    /// Draw calls of every kind; a bundle's each time it is executed.
    public ulong Draws;

    /// Compute dispatches, and ray traces.
    public ulong Dispatches;

    public ulong RenderPasses;
    public ulong ComputePasses;

    /// SetPipeline and SetBindGroup, render and compute.
    public ulong PipelineBinds;

    public ulong BindGroupBinds;

    /// Written through transfer batches.
    public ulong TransferBytes;

    /// Held now: the GPU memory of the buffers and textures this device made (render targets,
    /// depth included, apart), and how many of each.
    public ulong BufferBytes;

    public ulong TextureBytes;
    public ulong RenderTargetBytes;
    public ulong Buffers;
    public ulong Textures;
}

/// The counts a backend keeps for IDevice.Counters, bumped where it records and allocates.
/// Interlocked, so encoders on any recording thread (bundles are built on workers) may bump them;
/// they are tallies, nothing is published through them.
public sealed class DeviceCounterBlock
{
    private ulong m_draws;
    private ulong m_dispatches;
    private ulong m_renderPasses;
    private ulong m_computePasses;
    private ulong m_pipelineBinds;
    private ulong m_bindGroupBinds;
    private ulong m_transferBytes;
    private ulong m_bufferBytes;
    private ulong m_textureBytes;
    private ulong m_renderTargetBytes;
    private ulong m_buffers;
    private ulong m_textures;

    public void Draws(ulong count = 1) => Interlocked.Add(ref m_draws, count);

    public void Dispatches(ulong count = 1) => Interlocked.Add(ref m_dispatches, count);

    public void RenderPass() => Interlocked.Increment(ref m_renderPasses);

    public void ComputePass() => Interlocked.Increment(ref m_computePasses);

    public void PipelineBinds(ulong count = 1) => Interlocked.Add(ref m_pipelineBinds, count);

    public void BindGroupBinds(ulong count = 1) => Interlocked.Add(ref m_bindGroupBinds, count);

    public void Transfer(ulong bytes) => Interlocked.Add(ref m_transferBytes, bytes);

    public void BufferMade(ulong bytes)
    {
        Interlocked.Add(ref m_bufferBytes, bytes);
        Interlocked.Increment(ref m_buffers);
    }

    public void BufferFreed(ulong bytes)
    {
        Subtract(ref m_bufferBytes, bytes);
        Interlocked.Decrement(ref m_buffers);
    }

    public void TextureMade(ulong bytes, bool renderTarget)
    {
        if (renderTarget)
        {
            Interlocked.Add(ref m_renderTargetBytes, bytes);
        }
        else
        {
            Interlocked.Add(ref m_textureBytes, bytes);
        }

        Interlocked.Increment(ref m_textures);
    }

    public void TextureFreed(ulong bytes, bool renderTarget)
    {
        if (renderTarget)
        {
            Subtract(ref m_renderTargetBytes, bytes);
        }
        else
        {
            Subtract(ref m_textureBytes, bytes);
        }

        Interlocked.Decrement(ref m_textures);
    }

    public DeviceCounters Snapshot()
    {
        DeviceCounters counters = default;
        counters.Draws = Volatile.Read(ref m_draws);
        counters.Dispatches = Volatile.Read(ref m_dispatches);
        counters.RenderPasses = Volatile.Read(ref m_renderPasses);
        counters.ComputePasses = Volatile.Read(ref m_computePasses);
        counters.PipelineBinds = Volatile.Read(ref m_pipelineBinds);
        counters.BindGroupBinds = Volatile.Read(ref m_bindGroupBinds);
        counters.TransferBytes = Volatile.Read(ref m_transferBytes);
        counters.BufferBytes = Volatile.Read(ref m_bufferBytes);
        counters.TextureBytes = Volatile.Read(ref m_textureBytes);
        counters.RenderTargetBytes = Volatile.Read(ref m_renderTargetBytes);
        counters.Buffers = Volatile.Read(ref m_buffers);
        counters.Textures = Volatile.Read(ref m_textures);
        return counters;
    }

    /// The bytes a texture takes, from its description: every mip of every layer at every sample.
    /// For a backend that cannot ask its driver (Vulkan asks); a driver may pad more.
    public static ulong EstimateTextureBytes(TextureDesc desc)
    {
        ulong layers = desc.Dimension == TextureDimension.Texture3D
            ? 1
            : System.Math.Max(desc.ArrayLayerCount, 1u);

        ulong total = 0;
        uint width = System.Math.Max(desc.Width, 1u);
        uint height = System.Math.Max(desc.Height, 1u);
        uint depth = System.Math.Max(desc.Depth, 1u);

        for (uint mip = 0; mip < System.Math.Max(desc.MipLevelCount, 1u); mip++)
        {
            ulong level = TextureFormats.IsCompressed(desc.Format)
                ? TextureFormats.CompressedLevelBytes(desc.Format, width, height)
                : (ulong)width * height * TextureFormats.BytesPerPixel(desc.Format);
            total += level * depth;
            width = System.Math.Max(width / 2, 1u);
            height = System.Math.Max(height / 2, 1u);
            depth = System.Math.Max(depth / 2, 1u);
        }

        return total * layers * System.Math.Max(desc.SampleCount, 1u);
    }

    /// Whether a texture counts as a render target, a colour or depth attachment.
    public static bool CountsAsRenderTarget(TextureDesc desc) =>
        (desc.Usage & (TextureUsage.RenderTarget | TextureUsage.DepthStencil))
            != TextureUsage.None;

    /// Beef had Interlocked.Sub; C# has no unsigned subtract, so this adds the two's complement,
    /// which is the same operation the hardware performs either way.
    private static void Subtract(ref ulong field, ulong amount) =>
        Interlocked.Add(ref field, unchecked(0UL - amount));
}

/// What a render bundle recorded, added to the device's counts each time the bundle runs (a bundle
/// is recorded once and replayed). Its own encoder's thread only.
public struct RecordedCounts
{
    public ulong Draws;
    public ulong PipelineBinds;
    public ulong BindGroupBinds;

    public void AddTo(DeviceCounterBlock block)
    {
        System.ArgumentNullException.ThrowIfNull(block);

        block.Draws(Draws);
        block.PipelineBinds(PipelineBinds);
        block.BindGroupBinds(BindGroupBinds);
    }
}
