using Diligent.Core;
using Diligent.RHI;
using Xunit;

namespace Diligent.Render.Tests;

/// The overlay registry, and the two views handed to overlay sources.
///
/// These exercise Render.Api, which has no suite of its own because the Beef has none: the Beef
/// keeps these cases in the RENDERER's suite, and so do we.
public sealed class OverlayRegistryTests
{
    [Fact]
    public void OverlaysAreKeptInOrder()
    {
        OverlayRegistry<ISceneOverlay> registry = new OverlayRegistry<ISceneOverlay>();
        TestOverlay last = new TestOverlay(10);
        TestOverlay first = new TestOverlay(-5);
        TestOverlay middle = new TestOverlay(0);

        registry.Add(last);
        registry.Add(first);
        registry.Add(middle);

        Assert.Equal(3, registry.Count);
        Assert.Same(first, registry.Items[0]);
        Assert.Same(middle, registry.Items[1]);
        Assert.Same(last, registry.Items[2]);
    }

    /// A TIE keeps the order they registered in, so two overlays at the same order do not shuffle
    /// between frames.
    [Fact]
    public void TiesKeepTheirRegistrationOrder()
    {
        OverlayRegistry<ISceneOverlay> registry = new OverlayRegistry<ISceneOverlay>();
        TestOverlay first = new TestOverlay(0);
        TestOverlay second = new TestOverlay(0);
        TestOverlay third = new TestOverlay(0);

        registry.Add(first);
        registry.Add(second);
        registry.Add(third);

        Assert.Same(first, registry.Items[0]);
        Assert.Same(second, registry.Items[1]);
        Assert.Same(third, registry.Items[2]);
    }

    /// Registering is IDEMPOTENT, so a source that registers twice does not draw twice.
    [Fact]
    public void RegisteringTwiceRegistersOnce()
    {
        OverlayRegistry<ISceneOverlay> registry = new OverlayRegistry<ISceneOverlay>();
        TestOverlay overlay = new TestOverlay(0);

        registry.Add(overlay);
        registry.Add(overlay);

        Assert.Equal(1, registry.Count);
        Assert.True(registry.Contains(overlay));
    }

    [Fact]
    public void RemovingTakesItOut()
    {
        OverlayRegistry<ISceneOverlay> registry = new OverlayRegistry<ISceneOverlay>();
        TestOverlay overlay = new TestOverlay(0);
        TestOverlay other = new TestOverlay(1);

        registry.Add(overlay);
        registry.Add(other);
        registry.Remove(overlay);

        Assert.False(registry.Contains(overlay));
        Assert.True(registry.Contains(other));
        Assert.Equal(1, registry.Count);

        // Removing something that is not there changes nothing.
        registry.Remove(overlay);
        Assert.Equal(1, registry.Count);
    }

    [Fact]
    public void NothingIsNotAnOverlay()
    {
        OverlayRegistry<ISceneOverlay> registry = new OverlayRegistry<ISceneOverlay>();

        registry.Add(null);
        Assert.True(registry.IsEmpty);
    }

    /// Both overlay views are COLOUR ONLY by default: a source may record stencil work only when
    /// the pass carries a depth stencil attachment AND its format matches what the source's own
    /// pipelines were built against.
    [Fact]
    public void TheOverlayViewsAreColourOnlyByDefault()
    {
        SceneOverlayView sceneView = new SceneOverlayView();
        Assert.Equal(TextureFormat.Undefined, sceneView.DepthStencilFormat);
        Assert.Equal(TextureFormat.BGRA8Unorm, sceneView.TargetFormat);
        Assert.Equal(Float4x4.Identity(), sceneView.ViewProjection);

        ScreenOverlayView screenView = new ScreenOverlayView();
        Assert.Equal(TextureFormat.Undefined, screenView.DepthStencilFormat);
        Assert.Equal(TextureFormat.BGRA8Unorm, screenView.TargetFormat);
    }

    /// A debug view is OFF until something names a resource or a semantic mode.
    ///
    /// The Beef's `Resource` was a borrowed String with a `Set`; the C# one is a string property.
    [Fact]
    public void ADebugViewIsOffUntilItNamesSomething()
    {
        ViewDebugView debug = new ViewDebugView();
        Assert.True(debug.IsOff);

        debug.Semantic = ViewDebugSemantic.Albedo;
        Assert.False(debug.IsOff);

        debug.Semantic = ViewDebugSemantic.Off;
        debug.Resource = "ao.ao";
        Assert.False(debug.IsOff);
    }

    /// A multisampled debug source is listed but NOT blittable: its resolved twin is the one to
    /// pick.
    [Fact]
    public void AMultisampledSourceIsNotBlittable()
    {
        DebugResourceInfo single = new DebugResourceInfo("scene.color", 1920, 1080, 1, false);
        Assert.True(single.IsBlittable);

        DebugResourceInfo multisampled =
            new DebugResourceInfo("scene.colorMS", 1920, 1080, 4, false);
        Assert.False(multisampled.IsBlittable);
    }

    /// The camera's view projection composes in ROW VECTOR order: the view applies first.
    [Fact]
    public void TheCameraComposesViewThenProjection()
    {
        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.Translation(new Float3(1, 2, 3)),
            Projection = Float4x4.Scale(new Float3(2, 2, 2)),
        };

        Assert.Equal(camera.View * camera.Projection, camera.ViewProjection);
    }

    /// A viewport of no width means the WHOLE target rather than nothing.
    [Fact]
    public void AZeroWidthViewportMeansTheWholeTarget()
    {
        Assert.True(new ViewportRect().IsFullTarget);
        Assert.False(new ViewportRect(0, 0, 320, 240).IsFullTarget);
    }

    /// A scene overlay that records nothing and answers a stated order.
    private sealed class TestOverlay : ISceneOverlay
    {
        private readonly int m_order;

        public TestOverlay(int order) => m_order = order;

        public int OverlayOrder => m_order;

        public void Render(IRenderPassEncoder encoder, SceneOverlayView view)
        {
        }
    }
}
