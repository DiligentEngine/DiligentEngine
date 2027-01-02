namespace Diligent.GUI.Hosting.Tests;

using System;
using Diligent.Core;
using Diligent.GUI;
using Diligent.Imaging;
using Diligent.RHI;
using Diligent.VG;
using Diligent.VG.Renderer;
using Diligent.VG.SVG;
using Xunit;
using Action = Diligent.GUI.Action;

/// GuiPassRenderer on the Null RHI backend: a root drawn into a pass its caller opened, at a
/// region of the target; a renderer per kind of pass, rewound once a frame so a frame's roots keep
/// their slices; the bakes recorded once a frame and learned by renderers made later, as the
/// images registered by key are.
public class PassRendererTests
{
    [Fact]
    public void ARootIsDrawnIntoAPassItsCallerOpenedAtTheViewsRegion()
    {
        using Bed bed = new Bed();
        Assert.True(bed.Renderer.IsUsable);
        SceneRoot root = bed.MakeRoot();
        bed.Renderer.BeginFrame();
        ICommandEncoder encoder = bed.Rhi.Encoder();
        GuiPassRenderer.Prepared prepared = bed.Renderer.Prepare(root, ViewOf(0), encoder);
        Assert.NotNull(prepared.Renderer);
        Assert.True(prepared.Slice.IsValid);
        Assert.True(prepared.Slice.DrawCommandCount > 0);
        Assert.Equal(320, prepared.View.X);
        bed.InPass(encoder, pass => bed.Renderer.Draw(pass, prepared));
        bed.Rhi.Done(encoder);
        Assert.Equal(1, bed.Renderer.RendererCount);

        // Nothing to draw into: an empty region.
        GuiPassView empty = ViewOf(0);
        empty.Width = 0;
        Assert.Null(bed.Renderer.Prepare(root, empty).Renderer);
    }

    [Fact]
    public void ARendererPerKindOfPassRewoundOnceAFrameSoAFramesRootsKeepTheirSlices()
    {
        using Bed bed = new Bed();
        SceneRoot first = bed.MakeRoot();
        SceneRoot second = bed.MakeRoot();
        bed.Renderer.BeginFrame();
        ICommandEncoder encoder = bed.Rhi.Encoder();
        GuiPassRenderer.Prepared a = bed.Renderer.Prepare(first, ViewOf(0));
        GuiPassRenderer.Prepared b = bed.Renderer.Prepare(second, ViewOf(0));
        Assert.NotNull(a.Renderer);

        // The same kind of pass: one renderer.
        Assert.Same(a.Renderer, b.Renderer);

        // The first's draws kept.
        Assert.True(
            b.Slice.DrawCommandStart >= a.Slice.DrawCommandStart + a.Slice.DrawCommandCount);
        Assert.True(b.Slice.UniformByteOffset > a.Slice.UniformByteOffset);
        bed.InPass(encoder, pass =>
        {
            bed.Renderer.Draw(pass, a);
            bed.Renderer.Draw(pass, b);
        });

        bed.Rhi.Done(encoder);

        // Another kind of pass (the screen's, encoded, on an sRGB target's UNORM view): another
        // renderer.
        GuiPassRenderer.Prepared c =
            bed.Renderer.Prepare(first, ViewOf(0, TextureFormat.BGRA8Unorm, true));
        Assert.NotNull(c.Renderer);
        Assert.NotSame(a.Renderer, c.Renderer);
        Assert.Equal(2, bed.Renderer.RendererCount);

        // The next frame rewinds each renderer once: the first root's draws start over.
        bed.Renderer.BeginFrame();
        GuiPassRenderer.Prepared again = bed.Renderer.Prepare(first, ViewOf(1));
        Assert.Same(a.Renderer, again.Renderer);
        Assert.Equal(0, again.Slice.DrawCommandStart);
    }

    [Fact]
    public void TheBakesRecordOnceAFrameAndARendererMadeLaterLearnsThemAndTheRegisteredImages()
    {
        using Bed bed = new Bed();
        GpuPictureBaker? baker = bed.Renderer.Baker;
        Assert.NotNull(baker);
        SceneRoot root = bed.MakeRoot();

        // The first kind of pass, then a picture asked for and baked on the frame's encoder.
        bed.Renderer.BeginFrame();
        _ = bed.Renderer.Prepare(root, ViewOf(0));
        SVGDocument? document = HostingFixtures.LoadPicture(HostingFixtures.SquarePicture);
        Assert.NotNull(document);

        // Queued.
        Assert.Null(baker.Baked(document, 16, 16));
        ICommandEncoder encoder = bed.Rhi.Encoder();
        Assert.True(bed.Renderer.RecordBakes(encoder, 0));

        // Once a frame.
        Assert.False(bed.Renderer.RecordBakes(encoder, 0));
        bed.Rhi.Done(encoder);
        ImageData? key = baker.Baked(document, 16, 16);
        Assert.NotNull(key);
        Assert.True(bed.Renderer.FindRenderer(ViewOf(0))!.IsExternalTextureRegistered(key));

        // An image the caller's provider answers by key, sampled from a texture of its own.
        ImageDataRef picture = new ImageDataRef(4, 4);
        bed.Renderer.RegisterTexture(picture, bed.View);
        Assert.True(bed.Renderer.FindRenderer(ViewOf(0))!.IsExternalTextureRegistered(picture));

        // A renderer made after both learns both.
        GuiPassView encoded = ViewOf(0, TextureFormat.RGBA8Unorm, true);
        _ = bed.Renderer.Prepare(root, encoded);
        VGRenderer? later = bed.Renderer.FindRenderer(encoded);
        Assert.NotNull(later);
        Assert.True(later.IsExternalTextureRegistered(key));
        Assert.True(later.IsExternalTextureRegistered(picture));

        // Let go: every renderer forgets the image.
        bed.Renderer.UnregisterTexture(picture);
        Assert.False(later.IsExternalTextureRegistered(picture));
        Assert.False(bed.Renderer.FindRenderer(ViewOf(0))!.IsExternalTextureRegistered(picture));

        // The next frame records again.
        bed.Renderer.BeginFrame();
        encoder = bed.Rhi.Encoder();
        _ = bed.Renderer.RecordBakes(encoder, 1);
        Assert.False(bed.Renderer.RecordBakes(encoder, 1));
        bed.Rhi.Done(encoder);
    }

    [Fact]
    public void WithoutTheShadersEveryDrawNeedsNothingIsDrawnAndNothingBakes()
    {
        using NullRhiBed rhi = new NullRhiBed();
        using GuiPassRenderer renderer =
            new GuiPassRenderer(rhi.Device, 2, null, new VgShaderSet());
        Assert.False(renderer.IsUsable);
        Assert.Null(renderer.Baker);
        using GUIContext context = new GUIContext();
        SceneRoot root = new SceneRoot(context);
        renderer.BeginFrame();
        Assert.Null(renderer.Prepare(root, ViewOf(0)).Renderer);
        Assert.Equal(0, renderer.RendererCount);
    }

    /// Added in the port: a pass with a depth-stencil attachment is a kind of its own, its
    /// renderer built for the stencil fills the plain pass's lacks.
    [Fact]
    public void APassWithADepthStencilAttachmentGetsARendererOfItsOwnThatFillsThroughTheStencil()
    {
        using Bed bed = new Bed();
        SceneRoot root = bed.MakeRoot();
        TextureFormat stencilFormat = VGRenderer.PickStencilCapableFormat(bed.Rhi.Device, 1);

        // The Null backend takes one.
        Assert.NotEqual(TextureFormat.Undefined, stencilFormat);
        GuiPassView deep = ViewOf(0);
        deep.DepthStencilFormat = stencilFormat;
        bed.Renderer.BeginFrame();
        GuiPassRenderer.Prepared plain = bed.Renderer.Prepare(root, ViewOf(0));
        GuiPassRenderer.Prepared stenciled = bed.Renderer.Prepare(root, deep);
        Assert.NotNull(plain.Renderer);
        Assert.NotNull(stenciled.Renderer);
        Assert.NotSame(plain.Renderer, stenciled.Renderer);
        Assert.True(stenciled.Renderer.StencilFillsSupported);
        Assert.False(plain.Renderer.StencilFillsSupported);
        Assert.Equal(2, bed.Renderer.RendererCount);
        Assert.Same(stenciled.Renderer, bed.Renderer.FindRenderer(deep));
    }

    [Fact]
    public void APathFillGoesThroughTheStencilOnlyInAPassWithOne()
    {
        using Bed bed = new Bed();
        SceneRoot root = new SceneRoot(bed.Context)
        {
            ViewportSize = new Float2(320.0f, 180.0f),
        };

        TwoSquares shape = new TwoSquares
        {
            Size = new Float2(40.0f, 20.0f),
        };

        root.AddChild(shape);
        GuiPassView deep = ViewOf(0);
        deep.DepthStencilFormat = VGRenderer.PickStencilCapableFormat(bed.Rhi.Device, 1);
        bed.Renderer.BeginFrame();
        GuiPassRenderer.Prepared plain = bed.Renderer.Prepare(root, ViewOf(0));
        GuiPassRenderer.Prepared stenciled = bed.Renderer.Prepare(root, deep);
        Assert.True(plain.Slice.DrawCommandCount > 0);

        // The stencil pass and its cover each a command of their own.
        Assert.True(stenciled.Slice.DrawCommandCount > plain.Slice.DrawCommandCount);
    }

    private static GuiPassView ViewOf(uint frame,
        TextureFormat format = TextureFormat.BGRA8Unorm, bool encoded = false) =>
        new GuiPassView
        {
            // The right half of the target, a split screen's second view.
            X = 320,
            Y = 0,
            Width = 320,
            Height = 180,
            Format = format,
            Encoded = encoded,
            FrameIndex = frame,
        };

    /// Two squares in one path: a fill that needs the stencil where there is one.
    private sealed class TwoSquares : Panel
    {
        public override void OnDraw(DrawContext ctx, Rect localBounds)
        {
            ArgumentNullException.ThrowIfNull(ctx);

            base.OnDraw(ctx, localBounds);
            PathBuilder builder = new PathBuilder();
            for (int i = 0; i < 2; i++)
            {
                float x = 4.0f + (20.0f * i);
                builder.MoveTo(x, 4.0f);
                builder.LineTo(x + 12.0f, 4.0f);
                builder.LineTo(x + 12.0f, 16.0f);
                builder.LineTo(x, 16.0f);
                builder.Close();
            }

            ctx.VG.FillPath(builder.ToPath(), new Color(1.0f, 1.0f, 1.0f, 1.0f));
        }
    }

    /// A Null device, the two VG shaders, a pass renderer on them, a colour target the caller's
    /// pass draws into, and roots showing a red box.
    private sealed class Bed : IDisposable
    {
        public Bed()
        {
            Rhi = new NullRhiBed();
            Renderer = new GuiPassRenderer(Rhi.Device, 2, null, Rhi.Shaders);
            Target = Rhi.Device.CreateTexture(
                TextureDesc.RenderTarget(TextureFormat.BGRA8Unorm, 640, 360)).Value;
            View = Rhi.Device.CreateTextureView(Target, new TextureViewDesc()).Value;
        }

        public NullRhiBed Rhi { get; }

        public GuiPassRenderer Renderer { get; }

        public TextureHandle Target { get; private set; }

        public TextureViewHandle View { get; private set; }

        public GUIContext Context { get; } = new GUIContext();

        public SceneRoot MakeRoot()
        {
            SceneRoot root = new SceneRoot(Context)
            {
                ViewportSize = new Float2(320.0f, 180.0f),
            };

            Panel box = new Panel
            {
                Size = new Float2(40.0f, 20.0f),
            };

            NodeBox look = new NodeBox
            {
                BackgroundColor = new Color(1.0f, 0.0f, 0.0f, 1.0f),
            };

            box.SetBox(look);
            root.AddChild(box);
            return root;
        }

        /// The caller's pass on its target, as an engine's overlay pass is: already open, loading
        /// what the frame drew before.
        public void InPass(ICommandEncoder encoder, Action<IRenderPassEncoder> draw)
        {
            RenderPassDesc pass = new RenderPassDesc();
            pass.ColorAttachments.Add(new ColorAttachment
            {
                View = View,
                LoadOp = LoadOp.Load,
                StoreOp = StoreOp.Store,
            });

            IRenderPassEncoder? passEncoder = encoder.BeginRenderPass(pass);
            Assert.NotNull(passEncoder);
            draw(passEncoder);
            passEncoder.End();
        }

        public void Dispose()
        {
            Renderer.Dispose();
            TextureViewHandle view = View;
            Rhi.Device.DestroyTextureView(ref view);
            View = view;
            TextureHandle target = Target;
            Rhi.Device.DestroyTexture(ref target);
            Target = target;
            Context.Dispose();
            Rhi.Dispose();
        }
    }
}
