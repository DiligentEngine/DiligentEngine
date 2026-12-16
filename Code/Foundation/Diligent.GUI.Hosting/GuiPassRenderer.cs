using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.Imaging;
using Diligent.RHI;
using Diligent.VG;
using Diligent.VG.Renderer;

namespace Diligent.GUI;

// GuiPassRenderer: a root drawn into a render pass its caller owns.
//
// The window host owns its windows' backbuffers and opens its own passes; an engine owns its frame
// and hands its overlays a pass that is already open, on a target of its own format, maybe with a
// depth-stencil attachment, maybe a region of it (a split screen's view). This draws a root there:
// on a device the caller gives (no window, no shell), with the VG shaders and a picture baker of
// its own. A renderer per kind of pass it is asked to draw into (format, depth-stencil, samples,
// blend space), each rewound once a frame however many roots draw through it, so a frame's
// overlays never overwrite each other's slices.
//
// A frame: BeginFrame; RecordBakes on the frame's encoder before any pass that samples them; then
// per root, Prepare (its offscreen layers recorded on the encoder when one is given, else drawn in
// place) before the pass opens, and Draw inside it; or DrawInPass where only the pass is at hand.
// The root is styled and laid out at the view's size by its owner first: this only draws.
//
// The bakes hold colour in one blend space (the constructor's), as a window host's do: a pass in
// the other space shows them a little off at their soft edges.

/// The pass a root draws into, and where in it.
public struct GuiPassView
{
    /// The region's corner in the pass's target, in pixels.
    public int X = 0;
    public int Y = 0;

    /// The region's size: the root's content maps to it.
    public uint Width = 0;
    public uint Height = 0;

    public TextureFormat Format = TextureFormat.BGRA8Unorm;

    /// The pass's depth-stencil attachment (Undefined: colour only); with one, fills that need it
    /// use the stencil.
    public TextureFormat DepthStencilFormat = TextureFormat.Undefined;

    public uint SampleCount = 1;

    /// The pass draws through a UNORM view of an sRGB target, colours kept encoded (VG's Encoded
    /// blend space); false: linear light.
    public bool Encoded = false;

    public uint FrameIndex = 0;

    /// The root's pixels onto the region's: identity, or a quarter turn when the content is
    /// presented turned (a landscape game on a portrait target).
    public Float4x4 Transform = Float4x4.Identity();

    /// Declared so the field initializers run: a defaulted view would say the zero format, no
    /// samples and a zeroed transform, which draws nothing anywhere.
    public GuiPassView()
    {
    }
}

public sealed class GuiPassRenderer : IDisposable
{
    private readonly List<Entry> m_renderers = [];
    private readonly List<Texture> m_textures = [];

    /// Borrowed.
    private readonly IDevice m_device;

    private readonly uint m_framesInFlight;

    /// Borrowed modules.
    private readonly VgShaderSet m_shaders;

    private readonly VGContext m_canvas;

    private ulong m_frame;
    private bool m_bakesRecorded;
    private bool m_disposed;

    /// Draws on `device` with `framesInFlight` frame slots, `fonts` the GUI's text and an SVG's,
    /// `shaders` (borrowed, outliving this); bakes in `bakeFormat` and `bakeSpace`. The device and
    /// fonts are borrowed.
    public GuiPassRenderer(IDevice device, uint framesInFlight, IFontService? fonts,
        VgShaderSet shaders, TextureFormat bakeFormat = TextureFormat.RGBA8UnormSrgb,
        VGBlendSpace bakeSpace = VGBlendSpace.Linear)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_framesInFlight = (framesInFlight == 0) ? 1 : framesInFlight;
        m_shaders = shaders;
        m_canvas = new VGContext(fonts);
        if (!m_shaders.IsUsable)
        {
            return;
        }

        m_canvas.SetPerPixelGradients(
            m_shaders.GradientRadial.IsValid && m_shaders.GradientConic.IsValid);
        m_canvas.SetAnalyticBoxes(m_shaders.BoxVertex.IsValid && m_shaders.BoxFragment.IsValid);

        GpuPictureBaker baker = new GpuPictureBaker(device, fonts);
        PictureBakerSetup setup = new PictureBakerSetup
        {
            VertexShader = m_shaders.Vertex,
            FragmentShader = m_shaders.Fragment,
            GradientRadialShader = m_shaders.GradientRadial,
            GradientConicShader = m_shaders.GradientConic,
            DistanceFieldShader = m_shaders.DistanceField,
            Format = bakeFormat,
            BlendSpace = bakeSpace,
            FrameCount = (int)m_framesInFlight,
        };

        if (setup.FrameCount == 0)
        {
            setup.FrameCount = 1;
        }

        if (baker.Initialize(setup).IsError)
        {
            baker.Dispose();
            return;
        }

        Baker = baker;
    }

    /// Whether anything can be drawn: the shaders every draw needs are there.
    public bool IsUsable => m_shaders.IsUsable;

    /// The baker its roots' SVG skins draw from (the GUI's, GUIContext.PictureBaker); null without
    /// shaders. The pass renderer's.
    public GpuPictureBaker? Baker { get; }

    /// The renderers made so far, one per kind of pass drawn into.
    public int RendererCount => m_renderers.Count;

    /// The fonts its roots' text and an SVG's draw with from now on (the GUI's changed: a
    /// project's own): what made a text's glyphs is what draws them. Borrowed.
    public void SetFontService(IFontService? fonts)
    {
        m_canvas.SetFontService(fonts);
        Baker?.SetFontService(fonts);
    }

    /// A frame begins: each renderer rewinds at its first use in it, and the bakes may record.
    public void BeginFrame()
    {
        m_frame++;
        m_bakesRecorded = false;
    }

    /// The bakes queued since the last frame, recorded on `encoder` before any pass that samples
    /// them; once a frame (false after the first, or with nothing recorded).
    public bool RecordBakes(ICommandEncoder encoder, uint frameIndex)
    {
        if ((Baker == null) || m_bakesRecorded)
        {
            return false;
        }

        m_bakesRecorded = true;
        return Baker.Record(encoder, (int)frameIndex);
    }

    /// `root` drawn for `view` and uploaded, before the pass opens: its offscreen layers recorded
    /// on `layers` when given (passes do not nest), else drawn in place.
    public Prepared Prepare(SceneRoot root, GuiPassView view, ICommandEncoder? layers = null)
    {
        ArgumentNullException.ThrowIfNull(root);

        Prepared prepared = new Prepared
        {
            View = view,
        };

        if (!m_shaders.IsUsable || (view.Width == 0) || (view.Height == 0))
        {
            return prepared;
        }

        VGRenderer? renderer = RendererFor(view);
        if (renderer == null)
        {
            return prepared;
        }

        bool stencil = (view.DepthStencilFormat != TextureFormat.Undefined)
            && renderer.StencilFillsSupported;
        bool layered = (layers != null) && m_shaders.Layer.IsValid;

        // What the batch emits matches the pass it draws into.
        m_canvas.SetStencilFills(stencil);
        m_canvas.SetLayers(layered);
        m_canvas.Clear();
        m_canvas.SetTransform(view.Transform);
        root.DrawFrame(new DrawContext(m_canvas));

        VGBatch batch = m_canvas.GetBatch();
        if (batch.Commands.Count == 0)
        {
            return prepared;
        }

        int slot = (int)(view.FrameIndex % m_framesInFlight);
        prepared.Slice = renderer.Prepare(batch, slot, view.Width, view.Height);
        prepared.Renderer = renderer;
        if (layered)
        {
            renderer.RenderLayers(layers!, slot, prepared.Slice);
        }

        return prepared;
    }

    /// What Prepare uploaded, drawn into the open pass at its view's region.
    public void Draw(IRenderPassEncoder pass, Prepared prepared)
    {
        if (prepared.Renderer == null)
        {
            return;
        }

        GuiPassView view = prepared.View;
        prepared.Renderer.Render(
            pass,
            view.X,
            view.Y,
            view.Width,
            view.Height,
            (int)(view.FrameIndex % m_framesInFlight),
            prepared.Slice);
    }

    /// Prepare and Draw where only the open pass is at hand: its layers drawn in place.
    public void DrawInPass(SceneRoot root, IRenderPassEncoder pass, GuiPassView view) =>
        Draw(pass, Prepare(root, view));

    /// An image the GUI draws by `key` (an image source the caller's resource provider answers)
    /// sampled from `view`: told to every renderer, those made later too. Both borrowed:
    /// UnregisterTexture before either goes.
    public void RegisterTexture(ImageData key, TextureViewHandle view)
    {
        if ((key == null) || !view.IsValid)
        {
            return;
        }

        UnregisterTexture(key);
        m_textures.Add(new Texture(key, view));
        foreach (Entry entry in m_renderers)
        {
            entry.Renderer.RegisterExternalTexture(key, view);
        }
    }

    public void UnregisterTexture(ImageData key)
    {
        for (int i = 0; i < m_textures.Count; i++)
        {
            if (!ReferenceEquals(m_textures[i].Key, key))
            {
                continue;
            }

            foreach (Entry entry in m_renderers)
            {
                entry.Renderer.UnregisterExternalTexture(key);
            }

            m_textures.RemoveAt(i);
            return;
        }
    }

    /// The renderer drawing into passes like `view`'s; null before one was drawn into. The pass
    /// renderer's.
    public VGRenderer? FindRenderer(GuiPassView view) => Find(view)?.Renderer;

    /// Frames in flight sample the bakes and read the renderers' rings, so the device is idled
    /// first, as the Beef's destructor did.
    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;
        if ((m_renderers.Count == 0) && (Baker == null))
        {
            return;
        }

        m_device.WaitIdle();
        foreach (Entry entry in m_renderers)
        {
            Baker?.RemoveTarget(entry.Renderer);
            entry.Renderer.Dispose();
        }

        m_renderers.Clear();
        Baker?.Dispose();
    }

    private Entry? Find(GuiPassView view)
    {
        foreach (Entry entry in m_renderers)
        {
            if ((entry.Format == view.Format)
                && (entry.DepthStencilFormat == view.DepthStencilFormat)
                && (entry.SampleCount == view.SampleCount) && (entry.Encoded == view.Encoded))
            {
                return entry;
            }
        }

        return null;
    }

    // The renderer for passes like `view`'s, made at its first use, rewound once a frame (a rewind
    // clears what the frame's earlier roots uploaded).
    private VGRenderer? RendererFor(GuiPassView view)
    {
        Entry? entry = Find(view);
        if (entry == null)
        {
            Entry made = new Entry();
            VGTargetConfig config = new VGTargetConfig
            {
                SampleCount = (view.SampleCount == 0) ? 1 : view.SampleCount,
                DepthStencilFormat = view.DepthStencilFormat,
                BlendSpace = view.Encoded ? VGBlendSpace.Encoded : VGBlendSpace.Linear,
            };

            if (made.Renderer.Initialize(
                m_device,
                m_shaders.Vertex,
                m_shaders.Fragment,
                view.Format,
                (int)m_framesInFlight,
                m_shaders.DistanceField,
                m_shaders.GradientRadial,
                m_shaders.GradientConic,
                config,
                m_shaders.BoxShadow,
                m_shaders.BoxVertex,
                m_shaders.BoxFragment,
                m_shaders.Layer,
                m_shaders.BlurVertex,
                m_shaders.BlurFragment,
                m_shaders.UnifiedVertex,
                m_shaders.UnifiedFragment).IsError)
            {
                made.Renderer.Dispose();
                return null;
            }

            made.Format = view.Format;
            made.DepthStencilFormat = view.DepthStencilFormat;
            made.SampleCount = view.SampleCount;
            made.Encoded = view.Encoded;
            Baker?.AddTarget(made.Renderer);
            foreach (Texture texture in m_textures)
            {
                made.Renderer.RegisterExternalTexture(texture.Key, texture.View);
            }

            entry = made;
            m_renderers.Add(made);
        }

        if (entry.BegunFrame != m_frame)
        {
            entry.Renderer.BeginFrame((int)(view.FrameIndex % m_framesInFlight));
            entry.BegunFrame = m_frame;
        }

        return entry.Renderer;
    }

    /// A root's batch uploaded for one pass, drawn into it by Draw (this frame only). The renderer
    /// is the pass renderer's.
    public struct Prepared
    {
        /// Null: nothing to draw.
        public VGRenderer? Renderer = null;
        public VGRenderSlice Slice = new VGRenderSlice();
        public GuiPassView View = new GuiPassView();

        /// Declared so the field initializers run: the view's own defaults say more than zero.
        public Prepared()
        {
        }
    }

    private sealed class Entry
    {
        public VGRenderer Renderer { get; } = new VGRenderer();

        public TextureFormat Format { get; set; } = TextureFormat.Undefined;

        public TextureFormat DepthStencilFormat { get; set; } = TextureFormat.Undefined;

        public uint SampleCount { get; set; } = 1;

        public bool Encoded { get; set; }

        /// The frame its ring last rewound in.
        public ulong BegunFrame { get; set; } = ulong.MaxValue;
    }

    private readonly struct Texture
    {
        public Texture(ImageData key, TextureViewHandle view)
        {
            Key = key;
            View = view;
        }

        public ImageData Key { get; }

        public TextureViewHandle View { get; }
    }
}
