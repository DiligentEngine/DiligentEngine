using Diligent.RHI;
using Xunit;

namespace Diligent.RHI.Null.Tests;

/// Textures, views and samplers by handle, and when a destroyed one is really freed. A destroyed
/// one's handle is stale at once; the object waits, as a buffer does, for every recording begun
/// before the destroy (the null device's submissions complete as they are made).
public class TextureLifetimeTests
{
    [Fact]
    public void DestroyedTexturesViewsAndSamplersAreStaleAtOnceEveryCopyAndCallsOnThemDoNothing()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;
        TextureHandle texture = MakeTexture(device, 32);
        TextureViewHandle view = device.CreateTextureView(texture, new TextureViewDesc()).Value;

        SamplerDesc samplerDesc = new SamplerDesc
        {
            MaxAnisotropy = 4,
        };

        SamplerHandle sampler = device.CreateSampler(samplerDesc).Value;
        Assert.Equal(32u, device.Describe(texture)!.Value.Width);
        Assert.Equal(texture, device.TextureOf(view));
        Assert.Equal(4u, device.Describe(sampler)!.Value.MaxAnisotropy);

        TextureHandle textureCopy = texture;
        TextureViewHandle viewCopy = view;
        SamplerHandle samplerCopy = sampler;
        device.DestroySampler(ref sampler);
        device.DestroyTextureView(ref view);
        device.DestroyTexture(ref texture);
        Assert.False(texture.IsValid); // the caller's own copies are cleared
        Assert.False(view.IsValid);
        Assert.False(sampler.IsValid);
        Assert.Null(device.Describe(textureCopy));
        Assert.Null(device.Describe(viewCopy));
        Assert.False(device.TextureOf(viewCopy).IsValid);
        Assert.Null(device.Describe(samplerCopy));

        Assert.True(device.CreateTextureView(textureCopy, new TextureViewDesc()).IsError);
        TextureHandle again = textureCopy;
        device.DestroyTexture(ref again); // destroying twice does nothing
        Assert.False(again.IsValid);

        // A new texture in the freed slot is another handle; the old one still names nothing.
        TextureHandle next = MakeTexture(device, 8);
        Assert.Equal(textureCopy.Index, next.Index);
        Assert.NotEqual(textureCopy, next);
        Assert.Null(device.Describe(textureCopy));
        Assert.Equal(8u, device.Describe(next)!.Value.Width);
        device.DestroyTexture(ref next);
    }

    /// Caches key on view handles: a view made where a destroyed one was must never compare equal
    /// to it, or a cached bind group built for the old view would be handed back.
    [Fact]
    public void AViewMadeInADestroyedOnesSlotHasADifferentHandle()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;
        TextureHandle texture = MakeTexture(device);
        TextureViewHandle first = device.CreateTextureView(texture, new TextureViewDesc()).Value;
        TextureViewHandle oldFirst = first;
        TextureViewHandle second = device.CreateTextureView(texture, new TextureViewDesc()).Value;
        Assert.NotEqual(oldFirst, second);
        device.DestroyTextureView(ref first);
        TextureViewHandle third = device.CreateTextureView(texture, new TextureViewDesc()).Value;
        Assert.Equal(oldFirst.Index, third.Index); // the freed slot, taken again
        Assert.NotEqual(oldFirst, third);
        Assert.Null(device.Describe(oldFirst));
        Assert.Equal(texture, device.TextureOf(third));
        device.DestroyTextureView(ref second);
        device.DestroyTextureView(ref third);
        device.DestroyTexture(ref texture);
    }

    [Fact]
    public void AViewOutlivesItsTexturesDestroyAndThenNamesAStaleTexture()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;
        TextureHandle texture = MakeTexture(device);
        TextureViewHandle view = device.CreateTextureView(texture, new TextureViewDesc()).Value;
        TextureHandle kept = texture;
        device.DestroyTexture(ref texture);
        Assert.NotNull(device.Describe(view)); // the view is still its own
        Assert.Equal(kept, device.TextureOf(view));
        Assert.Null(device.Describe(device.TextureOf(view)));
        device.DestroyTextureView(ref view);
    }

    [Fact]
    public void ATextureDestroyedWhileARecordingMadeBeforeItIsOpenIsFreedAtThatRecordingsSubmit()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;
        ulong before = Textures(device);
        TextureHandle texture = MakeTexture(device);
        Assert.Equal(before + 1, Textures(device));

        ICommandPool? pool = device.CreateCommandPool(QueueType.Graphics).Value;
        ICommandEncoder? encoder = pool.CreateEncoder().Value;
        device.DestroyTexture(ref texture);
        Assert.Equal(before + 1, Textures(device)); // the open recording may name it
        ICommandBuffer commandBuffer = encoder.Finish();
        pool.DestroyEncoder(ref encoder);
        Assert.Equal(before + 1, Textures(device)); // finished, not submitted

        ICommandBuffer[] commandBuffers = [commandBuffer];
        device.GetQueue(QueueType.Graphics, 0).Submit(commandBuffers);
        Assert.Equal(before, Textures(device)); // submitted and (here) complete: freed
        device.DestroyCommandPool(ref pool);
    }

    [Fact]
    public void ASwapChainsImageHandlesNameItsImagesWhileItLivesAndNothingAfter()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;

        SwapChainDesc desc = new SwapChainDesc
        {
            Width = 64,
            Height = 32,
            Format = TextureFormat.BGRA8UnormSrgb,
        };

        ISwapChain? swapChain = device.CreateSwapChain(null!, desc).Value;
        Assert.True(swapChain.AcquireNextImage().IsOk);
        TextureHandle image = swapChain.CurrentTexture;
        TextureViewHandle imageView = swapChain.CurrentTextureView;
        Assert.NotNull(device.Describe(image));
        Assert.Equal(image, device.TextureOf(imageView));
        Assert.False(swapChain.CurrentAlternateTextureView.IsValid); // none asked for
        device.DestroySwapChain(ref swapChain);
        Assert.Null(device.Describe(image));
        Assert.Null(device.Describe(imageView));
    }

    [Fact]
    public void ATextureHandleFromOneDeviceIsRefusedByAnother()
    {
        using NullHost host = new NullHost();
        IDevice a = host.Device;
        IDevice b = host.MakeDevice();
        TextureHandle fromA = MakeTexture(a, 4);
        TextureHandle fromB = MakeTexture(b, 8);
        Assert.Equal(fromB.Index, fromA.Index); // the same slot in each device's table
        Assert.Null(b.Describe(fromA));
        Assert.Null(a.Describe(fromB));
        Assert.True(b.CreateTextureView(fromA, new TextureViewDesc()).IsError);
        Assert.Equal(4u, a.Describe(fromA)!.Value.Width);
        a.DestroyTexture(ref fromA);
        b.DestroyTexture(ref fromB);
    }

    private static TextureHandle MakeTexture(IDevice device, uint size = 16)
    {
        TextureDesc desc = new TextureDesc
        {
            Label = "TextureLifetimeTests",
            Width = size,
            Height = size,
            Format = TextureFormat.RGBA8Unorm,
            Usage = TextureUsage.Sampled,
        };

        return device.CreateTexture(desc).Value;
    }

    private static ulong Textures(IDevice device) => device.Counters().Textures;
}
