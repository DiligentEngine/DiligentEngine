using Diligent.RHI;
using Xunit;

namespace Diligent.RenderGraph.Tests;

/// The descriptors, and how a relative size resolves.
public class RGDescriptorTests
{
    [Fact]
    public void FullSizeTakesTheOutputSize()
    {
        RGTextureDesc desc = new RGTextureDesc(TextureFormat.RGBA8Unorm, SizeMode.FullSize);
        desc.Resolve(1920, 1080);
        Assert.Equal(1920u, desc.Width);
        Assert.Equal(1080u, desc.Height);
    }

    [Fact]
    public void HalfAndQuarterDivideIt()
    {
        RGTextureDesc half = new RGTextureDesc(TextureFormat.RGBA8Unorm, SizeMode.HalfSize);
        half.Resolve(1920, 1080);
        Assert.Equal(960u, half.Width);
        Assert.Equal(540u, half.Height);

        RGTextureDesc quarter = new RGTextureDesc(TextureFormat.RGBA8Unorm, SizeMode.QuarterSize);
        quarter.Resolve(1920, 1080);
        Assert.Equal(480u, quarter.Width);
        Assert.Equal(270u, quarter.Height);
    }

    /// A custom size is the caller's, and the output size does not touch it.
    [Fact]
    public void ACustomSizeIsLeftAlone()
    {
        RGTextureDesc desc = new RGTextureDesc(TextureFormat.RGBA8Unorm, 256, 128);
        Assert.Equal(SizeMode.Custom, desc.SizeMode);

        desc.Resolve(1920, 1080);
        Assert.Equal(256u, desc.Width);
        Assert.Equal(128u, desc.Height);
    }

    /// NEVER zero in either axis: a target with no extent is not a target, and dividing a small
    /// output down produces one.
    [Fact]
    public void ADimensionNeverResolvesToNothing()
    {
        RGTextureDesc custom = new RGTextureDesc(TextureFormat.RGBA8Unorm, 0, 0);
        custom.Resolve(1920, 1080);
        Assert.Equal(1u, custom.Width);
        Assert.Equal(1u, custom.Height);

        RGTextureDesc full = new RGTextureDesc(TextureFormat.RGBA8Unorm, SizeMode.FullSize);
        full.Resolve(0, 0);
        Assert.Equal(1u, full.Width);
        Assert.Equal(1u, full.Height);

        RGTextureDesc half = new RGTextureDesc(TextureFormat.RGBA8Unorm, SizeMode.HalfSize);
        half.Resolve(1, 1);
        Assert.Equal(1u, half.Width);
        Assert.Equal(1u, half.Height);
    }

    /// The graph texture description becomes an RHI one, which is what the device is handed.
    [Fact]
    public void ItConvertsToATextureDescription()
    {
        RGTextureDesc desc = new RGTextureDesc(TextureFormat.RGBA8Unorm, 64, 32);
        desc.MipLevelCount = 3;
        desc.ArrayLayerCount = 4;
        desc.SampleCount = 4;
        desc.Usage = TextureUsage.RenderTarget;

        TextureDesc converted = desc.ToTextureDesc("Scene");
        Assert.Equal(TextureFormat.RGBA8Unorm, converted.Format);
        Assert.Equal(64u, converted.Width);
        Assert.Equal(32u, converted.Height);
        Assert.Equal(3u, converted.MipLevelCount);
        Assert.Equal(4u, converted.ArrayLayerCount);
        Assert.Equal(4u, converted.SampleCount);
        Assert.Equal(TextureUsage.RenderTarget, converted.Usage);
        Assert.Equal("Scene", converted.Label);
    }

    /// A colour target CLEARS and STORES by default, which is what most passes want and what makes
    /// forgetting to say so harmless.
    [Fact]
    public void AColorTargetDefaultsToClearAndStore()
    {
        RGColorTarget target = new RGColorTarget();
        Assert.Equal(LoadOp.Clear, target.LoadOp);
        Assert.Equal(StoreOp.Store, target.StoreOp);
        Assert.False(target.Handle.IsValid);
        Assert.False(target.ResolveHandle.IsValid, "no resolve unless one is asked for");
        Assert.True(target.Subresource.IsAll);
    }

    /// Depth clears to the FAR plane, and its stencil is left alone unless asked for.
    [Fact]
    public void ADepthTargetDefaultsToTheFarPlane()
    {
        RGDepthTarget target = new RGDepthTarget();
        Assert.Equal(LoadOp.Clear, target.DepthLoadOp);
        Assert.Equal(StoreOp.Store, target.DepthStoreOp);

        // The far plane.
        Assert.Equal(Depth.ClearValue, target.DepthClearValue);
        Assert.False(target.ReadOnly);
        Assert.Equal(LoadOp.DontCare, target.StencilLoadOp);
        Assert.Equal(StoreOp.DontCare, target.StencilStoreOp);
        Assert.Equal(0u, target.StencilClearValue);
    }

    [Fact]
    public void TheConfigDefaultsToDoubleBuffering()
    {
        Assert.Equal(2, new RenderGraphConfig().FrameBufferCount);
        Assert.Equal(3, new RenderGraphConfig(3).FrameBufferCount);
    }

    [Fact]
    public void ABufferDescriptionCarriesItsSizeAndUsage()
    {
        RGBufferDesc desc = new RGBufferDesc(1024, BufferUsage.Storage);
        Assert.Equal(1024ul, desc.Size);
        Assert.Equal(BufferUsage.Storage, desc.Usage);
        Assert.Equal(0ul, new RGBufferDesc().Size);
    }
}
