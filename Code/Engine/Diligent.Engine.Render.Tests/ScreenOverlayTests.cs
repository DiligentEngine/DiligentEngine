using Diligent.Render;
using Diligent.RHI;
using Diligent.RHI.Null;
using Xunit;

namespace Diligent.Engine.Render.Tests;

/// The screen overlay pass: what it tells the window space overlays about their target.
public sealed class ScreenOverlayTests
{
    /// A host with a UNORM view of its sRGB target hands it to the overlay pass: the overlays are
    /// told the target is encoded, and its format is the view's, so VG blends encoded values.
    /// Without one, the target as it is.
    [Fact]
    public void TheOverlayPassDrawsThroughTheTargetsUnormViewWhenGivenOne()
    {
        using NullDevice device = new NullDevice();
        using RenderSubsystem subsystem = new RenderSubsystem(device, 2, null);

        // Shut down at the end, which is what frees the pass's depth stencil.
        subsystem.Init();
        RecordingOverlay overlay = new RecordingOverlay();
        subsystem.RegisterOverlay(overlay);

        TextureDesc textureDesc = TextureDesc.RenderTarget(TextureFormat.RGBA8UnormSrgb, 8, 8);
        textureDesc.AlternateViewFormat = TextureFormat.RGBA8Unorm;
        TextureHandle target = device.CreateTexture(textureDesc).Value;
        TextureViewHandle view = device.CreateTextureView(target, new TextureViewDesc()).Value;
        TextureViewDesc unormDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA8Unorm,
        };
        TextureViewHandle unorm = device.CreateTextureView(target, unormDesc).Value;
        ICommandPool? pool = device.CreateCommandPool(QueueType.Graphics).Value;
        ICommandEncoder? encoder = pool!.CreateEncoder().Value;

        subsystem.RenderOverlays(encoder!, view, TextureFormat.RGBA8UnormSrgb, 8, 8, 0);
        Assert.Equal(1, overlay.Calls);
        Assert.False(overlay.Last.EncodedTarget);
        Assert.Equal(TextureFormat.RGBA8UnormSrgb, overlay.Last.TargetFormat);

        subsystem.RenderOverlays(encoder!, view, TextureFormat.RGBA8UnormSrgb, 8, 8, 0, unorm);
        Assert.Equal(2, overlay.Calls);
        Assert.True(overlay.Last.EncodedTarget);
        Assert.Equal(TextureFormat.RGBA8Unorm, overlay.Last.TargetFormat);

        // Each pass is prepared first, outside it, with the view the pass then hands the
        // overlay.
        Assert.Equal(2, overlay.Prepares);
        Assert.True(overlay.PreparedBeforeRender);
        Assert.True(overlay.Prepared.EncodedTarget);
        Assert.Equal(overlay.Last.TargetFormat, overlay.Prepared.TargetFormat);
        Assert.Equal(overlay.Last.DepthStencilFormat, overlay.Prepared.DepthStencilFormat);

        // A target with no twin draws as it is, whatever view is offered.
        subsystem.RenderOverlays(encoder!, view, TextureFormat.RGBA16Float, 8, 8, 0, unorm);
        Assert.Equal(3, overlay.Calls);
        Assert.False(overlay.Last.EncodedTarget);
        Assert.Equal(TextureFormat.RGBA16Float, overlay.Last.TargetFormat);

        subsystem.UnregisterOverlay(overlay);
        pool.DestroyEncoder(ref encoder);
        device.DestroyCommandPool(ref pool);
        device.DestroyTextureView(ref unorm);
        device.DestroyTextureView(ref view);
        device.DestroyTexture(ref target);
        subsystem.Shutdown();
    }

    /// The overlay pass makes its stencil target on first use, on a subsystem initialized or
    /// not, so the subsystem lets it go when it is disposed as well as when it shuts down.
    [Fact]
    public void ASubsystemNeverInitializedLetsItsOverlayDepthTargetGo()
    {
        using NullDevice device = new NullDevice();
        {
            using RenderSubsystem subsystem = new RenderSubsystem(device, 2, null);
            RecordingOverlay overlay = new RecordingOverlay();
            subsystem.RegisterOverlay(overlay);
            TextureHandle target = device.CreateTexture(
                TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 8, 8)).Value;
            TextureViewHandle view =
                device.CreateTextureView(target, new TextureViewDesc()).Value;
            ICommandPool? pool = device.CreateCommandPool(QueueType.Graphics).Value;
            ICommandEncoder? encoder = pool!.CreateEncoder().Value;

            subsystem.RenderOverlays(encoder!, view, TextureFormat.RGBA8Unorm, 8, 8, 0);
            Assert.Equal(1, overlay.Calls);

            subsystem.UnregisterOverlay(overlay);
            pool.DestroyEncoder(ref encoder);
            device.DestroyCommandPool(ref pool);
            device.DestroyTextureView(ref view);
            device.DestroyTexture(ref target);

            // The overlay pass's depth target.
            Assert.Equal(1u, device.Counters().Textures);
        }

        Assert.Equal(0u, device.Counters().Textures);
    }

    /// Records the view each pass hands it, and the one its prepare step had.
    private sealed class RecordingOverlay : IScreenOverlay
    {
        public ScreenOverlayView Last;
        public ScreenOverlayView Prepared;
        public int Calls;
        public int Prepares;
        public bool PreparedBeforeRender;

        public void PrepareOverlay(ICommandEncoder encoder, ScreenOverlayView view)
        {
            Prepared = view;
            Prepares++;
            PreparedBeforeRender = Prepares == (Calls + 1);
        }

        public void Render(IRenderPassEncoder encoder, ScreenOverlayView view)
        {
            Last = view;
            Calls++;
        }
    }
}
