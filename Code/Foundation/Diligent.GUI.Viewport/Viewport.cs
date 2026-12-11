using System;
using Diligent.Core;
using Diligent.Imaging;
using Diligent.RHI;
using Diligent.VG;
using Diligent.VG.Renderer;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// GUI.Viewport: Viewport, a widget that shows content drawn into a colour target (and depth) of
// its own: a 3D scene, a game in an editor's panel.
//
// The application fills OnRender, which records into the targets on the frame's encoder (the
// barriers around it are the widget's). The widget is hosted content (GUI.Hosting's
// IHostedContent): handed to the host once (HostIn), it is bound to the renderer of the window its
// node is in and bound again when the node moves to another window, its targets follow the node's
// size in that window's device pixels (or a fixed resolution), its drawing is recorded on that
// window's frame before the GUI samples the colour target, and its input surface is placed over
// the node, so the content's keyboard and mouse (Mouse, Keyboard, Touch) are gated to it: a camera
// reads them while the node is hovered or focused (IsActive), and a drag begun in it keeps them
// past its edge.
//
// Content can also be drawn outside OnRender, by a renderer with a frame of its own that runs
// before the GUI's (an editor's scene renderer, one bracket for every page): it imports the colour
// target in ColorState, leaves it ready to sample and says so by setting ColorState to ShaderRead;
// the widget then keeps what it drew.
//
// Its fit (ContentFit, for the picture and the pointer alike), its formats (RGBA16Float and
// Depth32Float by default), a fixed resolution, a clear while there is nothing defined to show,
// the colour target's state for a renderer that owns its transitions. For a game in a panel (the
// editor's Game tab) it also carries: the colour target's sRGB or UNORM twin view (the game's
// screen UI blends encoded values through it), the resolution the content draws at inside the
// targets (the pointer maps into that), hosted text input (the game's own text field asks for the
// window's text input through the focused node), and a clear once content drawn outside stops. A
// game in a panel takes every key while focused through the node's CapturesAllKeys (its release
// chord, Shift+F1 by default, frees it).
//
// WHAT THE PORT CHANGED: the handlers are not owned, a C# delegate replaced being simply dropped
// where the Beef deleted the last; and the Beef's destructor is an override of the NODE'S OWN
// DISPOSAL, which leaves the host and releases the device targets, so a viewport disposed by hand
// or by the tree it hangs in does both. Its targets are the one thing here the collector cannot
// take back.
public sealed class Viewport : UIWidget, IHostedContent
{
    /// What shows where the content draws nothing, as authored (sRGB).
    public Color ClearColor = new Color(0.347f, 0.347f, 0.377f, 1.0f);

    /// Borrowed: it outlives this, or this leaves it first.
    private GuiHost? m_host;

    /// Borrowed.
    private IDevice? m_device;

    /// Its window's, borrowed.
    private VGRenderer? m_renderer;

    /// What the renderer knows the colour target by: an image only in name, its pixels on the GPU.
    private ImageDataRef? m_key;

    private TextureHandle m_colorTexture = TextureHandle.Invalid;
    private TextureViewHandle m_colorView = TextureViewHandle.Invalid;

    /// In its sRGB or UNORM twin, if it has one.
    private TextureViewHandle m_colorAlternateView = TextureViewHandle.Invalid;

    private TextureHandle m_depthTexture = TextureHandle.Invalid;
    private TextureViewHandle m_depthView = TextureViewHandle.Invalid;
    private ResourceState m_colorState = ResourceState.Undefined;
    private ResourceState m_depthState = ResourceState.Undefined;
    private TextureFormat m_colorFormat = TextureFormat.RGBA16Float;
    private TextureFormat m_depthFormat = TextureFormat.Depth32Float;
    private Diligent.Shell.InputSurface? m_surface;
    private FitMode m_fit = FitMode.Stretch;
    private uint m_width;
    private uint m_height;
    private uint m_fixedWidth;
    private uint m_fixedHeight;

    /// The content's own resolution inside the targets (0: theirs).
    private uint m_contentWidth;
    private uint m_contentHeight;

    private FitMode m_contentFit = FitMode.Stretch;
    private ContentRotation m_contentRotation = ContentRotation.None;
    private bool m_registered;
    private bool m_hostedTextInput;
    private bool m_clearPending;

    public Viewport()
    {
        Tag = "viewport";

        // A click focuses it: the content then has the keyboard.
        TabFocusable = true;
    }

    /// Records the content into the targets (a pass on ColorView and DepthView, cleared to
    /// LinearClearColor); the targets are in their render states while it runs.
    public delegate void RenderHandler(Viewport viewport, ICommandEncoder encoder, int frameIndex);

    public delegate void ResizeHandler(uint width, uint height);

    /// Replaces the last handler (null: none).
    public RenderHandler? OnRender { get; set; }

    /// The targets were made again, at this size (a camera's aspect follows it). Replaces the last
    /// handler (null: none).
    public ResizeHandler? OnResized { get; set; }

    public ClearColor LinearClearColor => new ClearColor(
        CoreMath.SrgbToLinear(ClearColor.R),
        CoreMath.SrgbToLinear(ClearColor.G),
        CoreMath.SrgbToLinear(ClearColor.B),
        ClearColor.A);

    /// How the targets' picture fits the node (and the pointer maps back into it).
    public FitMode FitMode
    {
        get => m_fit;

        set
        {
            m_fit = value;
            Invalidate();
        }
    }

    /// The targets' formats, which the content's pipelines are built for.
    public TextureFormat ColorFormat => m_colorFormat;

    public TextureFormat DepthFormat => m_depthFormat;

    public override bool WantsTextInput => m_hostedTextInput;

    public bool IsReady => m_colorView.IsValid && m_depthView.IsValid;

    /// The colour target in its sRGB or UNORM twin format (invalid: its format has none): what
    /// draws encoded values into an sRGB target without the hardware encoding them again.
    public TextureViewHandle ColorAlternateView => m_colorAlternateView;

    /// The targets, this one's: invalid until it is bound and placed.
    public TextureViewHandle ColorView => m_colorView;

    public TextureViewHandle DepthView => m_depthView;

    public TextureHandle ColorTexture => m_colorTexture;

    /// The colour target's state: what a renderer drawing it outside OnRender imports it from
    /// (Undefined once it is made again), and tells the widget it left it in.
    public ResourceState ColorState
    {
        get => m_colorState;
        set => m_colorState = value;
    }

    /// How many frames it cleared for want of anything to show.
    public uint ClearCount { get; private set; }

    public uint RenderWidth => m_width;

    public uint RenderHeight => m_height;

    /// The window it is bound to (0: none).
    public uint WindowId { get; private set; }

    /// The content's input, gated to the node: read it while IsActive. Null until it is first
    /// bound.
    public Diligent.Shell.IMouse? Mouse => m_surface?.Mouse;

    public Diligent.Shell.IKeyboard? Keyboard => m_surface?.Keyboard;

    public Diligent.Shell.ITouch? Touch => m_surface?.Touch;

    /// Whether the content should take input now: the node is hovered or focused.
    public bool IsActive => Hovered || IsFocused;

    public Node HostedNode => this;

    /// This one's: null until it is first bound with an input manager.
    public Diligent.Shell.InputSurface? HostedSurface => m_surface;

    /// Hosted by `host` from now on: bound, placed and drawn each frame while it is in a window.
    /// The host is borrowed: it outlives this, or this leaves it (HostIn another) first.
    public void HostIn(GuiHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        if (ReferenceEquals(m_host, host))
        {
            return;
        }

        m_host?.RemoveContent(this);
        m_host = host;
        host.AddContent(this);
    }

    public void SetFormats(TextureFormat color, TextureFormat depth)
    {
        if ((color == m_colorFormat) && (depth == m_depthFormat))
        {
            return;
        }

        m_colorFormat = color;
        m_depthFormat = depth;
        if ((m_width > 0) && (m_height > 0))
        {
            Resize(m_width, m_height);
        }
    }

    /// A resolution of its own, whatever the node's size (0 by 0: the node's device pixels).
    public void SetFixedResolution(uint width, uint height)
    {
        m_fixedWidth = width;
        m_fixedHeight = height;
        if ((width > 0) && (height > 0))
        {
            Resize(width, height);
        }
    }

    /// The resolution the content draws at INSIDE the targets, fitted by `fit` (and turned by
    /// `rotation`), when it draws its own fitted picture (a game at its render resolution,
    /// letterboxed in a target the node's size): the pointer then maps into that resolution.
    /// 0 by 0: the targets' own.
    public void SetContentResolution(uint width, uint height, FitMode fit,
        ContentRotation rotation = ContentRotation.None)
    {
        m_contentWidth = width;
        m_contentHeight = height;
        m_contentFit = fit;
        m_contentRotation = rotation;
    }

    /// Whether the content it hosts has a text field taking text (a game's UI): the window's text
    /// input then follows, this node being the GUI's focused one. Set each frame by the content's
    /// owner.
    public void SetHostedTextInputWanted(bool wanted) => m_hostedTextInput = wanted;

    /// Content drawn outside stopped (a game ended): the picture is cleared to ClearColor on the
    /// next frame rather than keeping its last one.
    public void ClearPicture() => m_clearPending = true;

    public void Bind(IDevice? device, VGRenderer? renderer, Diligent.Shell.IInputManager? input,
        uint windowId)
    {
        m_device = device;
        if (!ReferenceEquals(renderer, m_renderer))
        {
            if (m_registered && (m_renderer != null))
            {
                // Frames in flight may sample it through the old renderer's registration: the
                // device keeps what that held until they are done.
                m_renderer.UnregisterExternalTexture(m_key);
                m_registered = false;
            }

            m_renderer = renderer;
            if ((m_renderer != null) && m_colorView.IsValid)
            {
                m_renderer.RegisterExternalTexture(m_key, m_colorView);
                m_registered = true;
            }
        }

        WindowId = windowId;
        if ((input != null) && (m_surface == null))
        {
            m_surface = new Diligent.Shell.InputSurface(
                input,
                windowId,
                new ContentFit(
                    new Rectangle(0.0f, 0.0f, 1.0f, 1.0f), new Float2(1.0f, 1.0f), m_fit));
        }
        else
        {
            m_surface?.SetWindow(windowId);
        }

        Invalidate();
    }

    public void Place(Rectangle windowPixels, Rectangle windowUnits, Float2 windowSize)
    {
        // The targets follow the node in device pixels, unless the content has a size of its own.
        uint width = (m_fixedWidth > 0)
            ? m_fixedWidth
            : (uint)CoreMath.Max(1.0f, windowPixels.Width + 0.5f);
        uint height = (m_fixedHeight > 0)
            ? m_fixedHeight
            : (uint)CoreMath.Max(1.0f, windowPixels.Height + 0.5f);

        if ((width != m_width) || (height != m_height) || (!IsReady && (m_device != null)))
        {
            Resize(width, height);
        }

        if (m_surface == null)
        {
            return;
        }

        m_surface.SetWindowSize(windowSize);

        // The pointer arrives in window units.
        PlaceSurface(windowUnits);
    }

    public void Record(ICommandEncoder encoder, int frameIndex)
    {
        ArgumentNullException.ThrowIfNull(encoder);

        if (!IsReady)
        {
            return;
        }

        // No content of its own: drawn outside (or cleared before), it is ready to sample, unless
        // that content stopped and asked for a clear.
        if ((OnRender == null) && (m_colorState == ResourceState.ShaderRead) && !m_clearPending)
        {
            return;
        }

        m_clearPending = false;
        encoder.TransitionTexture(m_colorTexture, m_colorState, ResourceState.RenderTarget);
        if (OnRender == null)
        {
            // Nothing to draw: the colour target still holds something defined to sample.
            ClearCount++;
            RenderPassDesc pass = new RenderPassDesc();
            pass.ColorAttachments.Add(new ColorAttachment
            {
                View = m_colorView,
                LoadOp = LoadOp.Clear,
                StoreOp = StoreOp.Store,
                ClearValue = LinearClearColor,
            });

            IRenderPassEncoder? passEncoder = encoder.BeginRenderPass(pass);
            passEncoder?.End();
        }
        else
        {
            if (m_depthState != ResourceState.DepthStencilWrite)
            {
                encoder.TransitionTexture(
                    m_depthTexture, m_depthState, ResourceState.DepthStencilWrite);
                m_depthState = ResourceState.DepthStencilWrite;
            }

            OnRender(this, encoder, frameIndex);
        }

        encoder.TransitionTexture(
            m_colorTexture, ResourceState.RenderTarget, ResourceState.ShaderRead);
        m_colorState = ResourceState.ShaderRead;
    }

    /// 256 by 256 when nothing sizes it.
    public override Float2 MeasureContent(Float2 available) => new Float2(256.0f, 256.0f);

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        Rect box = ContentBounds;
        if (!m_registered || (m_width == 0) || (m_height == 0))
        {
            // Not bound yet.
            ctx.VG.FillRect(box.ToRectangle(), new Color(0.098f, 0.098f, 0.118f, 1.0f));
            return;
        }

        // Live content changes outside the GUI's knowledge: a shown viewport asks for every frame.
        Invalidate();
        ContentFit fit = new ContentFit(
            box.ToRectangle(), new Float2(m_width, m_height), m_fit);
        Rectangle at = fit.DstRect();
        if ((at.Width < box.Width) || (at.Height < box.Height))
        {
            // A letterbox's bars.
            ctx.VG.FillRect(box.ToRectangle(), new Color(0.0f, 0.0f, 0.0f, 1.0f));
        }

        ctx.VG.DrawImage(m_key, at, fit.SrcRect(), Color.White);
    }

    /// Leaves its host and releases its targets, which is what the Beef's destructor did: a
    /// viewport that goes must leave the host, or the host's next frame reaches one that has.
    protected override void Dispose(bool disposing)
    {
        bool first = !IsDisposed;
        base.Dispose(disposing);
        if (disposing && first)
        {
            m_host?.RemoveContent(this);
            m_host = null;
            ReleaseTargets();
        }
    }

    // The surface over the node, the pointer mapped into the targets, or into the content's own
    // resolution through its fit; with a fixed resolution too (a phone's screen), in two steps:
    // the targets fitted into the node, the content into the targets.
    private void PlaceSurface(Rectangle region)
    {
        Diligent.Shell.InputSurface surface = m_surface!;
        surface.SetRegion(region);
        surface.SetRotation(ContentRotation.None);
        Float2 targets = new Float2(m_width, m_height);
        if ((m_contentWidth == 0) || (m_contentHeight == 0))
        {
            surface.SetContentSize(targets);
            surface.SetFitMode(m_fit);
            return;
        }

        Float2 content = new Float2(m_contentWidth, m_contentHeight);
        surface.SetContentSize(content);
        surface.SetFitMode(m_contentFit);
        surface.SetRotation(m_contentRotation);
        if ((m_fixedWidth == 0) || (m_fixedHeight == 0) || (targets.X <= 0.0f)
            || (targets.Y <= 0.0f))
        {
            return;
        }

        Rectangle drawn = new ContentFit(region, targets, m_fit).DstRect();
        if (m_contentFit == FitMode.Crop)
        {
            // No bars, a slice: the fit scales evenly.
            surface.SetRegion(drawn);
            return;
        }

        Rectangle inside = new ContentFit(
            new Rectangle(0.0f, 0.0f, targets.X, targets.Y),
            content,
            m_contentFit,
            m_contentRotation).DstRect();
        float sx = drawn.Width / targets.X;
        float sy = drawn.Height / targets.Y;
        surface.SetRegion(new Rectangle(
            drawn.X + (inside.X * sx),
            drawn.Y + (inside.Y * sy),
            inside.Width * sx,
            inside.Height * sy));

        // The region is the content's rectangle.
        surface.SetFitMode(FitMode.Stretch);
    }

    private void Resize(uint width, uint height)
    {
        if (m_device == null)
        {
            m_width = width;
            m_height = height;
            return;
        }

        if (m_registered && (m_renderer != null))
        {
            m_renderer.UnregisterExternalTexture(m_key);
            m_registered = false;
        }

        DestroyTargets();
        m_width = width;
        m_height = height;
        m_colorState = ResourceState.Undefined;
        m_depthState = ResourceState.Undefined;

        // What the renderer knows it by.
        m_key = new ImageDataRef(width, height);

        TextureDesc colorDesc =
            TextureDesc.RenderTarget(m_colorFormat, width, height, 1, "ViewportColor");

        // A capture copies it out.
        colorDesc.Usage |= TextureUsage.CopySrc;
        colorDesc.AlternateViewFormat = TextureFormats.SrgbTwin(m_colorFormat);
        Result<TextureHandle> colorTexture = m_device.CreateTexture(colorDesc);
        if (colorTexture.IsOk)
        {
            m_colorTexture = colorTexture.Value;
        }

        if (m_colorTexture.IsValid)
        {
            Result<TextureViewHandle> colorView =
                m_device.CreateTextureView(m_colorTexture, new TextureViewDesc());
            if (colorView.IsOk)
            {
                m_colorView = colorView.Value;
            }
        }

        if (!m_colorView.IsValid)
        {
            DestroyTargets();
            return;
        }

        if (colorDesc.AlternateViewFormat != TextureFormat.Undefined)
        {
            TextureViewDesc alternate = new TextureViewDesc
            {
                Format = colorDesc.AlternateViewFormat,
            };

            // A miss leaves it invalid: what draws through it draws linear light instead.
            Result<TextureViewHandle> alternateView =
                m_device.CreateTextureView(m_colorTexture, alternate);
            if (alternateView.IsOk)
            {
                m_colorAlternateView = alternateView.Value;
            }
        }

        TextureDesc depthDesc =
            TextureDesc.DepthBuffer(m_depthFormat, width, height, 1, "ViewportDepth");
        Result<TextureHandle> depthTexture = m_device.CreateTexture(depthDesc);
        if (depthTexture.IsOk)
        {
            m_depthTexture = depthTexture.Value;
        }

        if (m_depthTexture.IsValid)
        {
            Result<TextureViewHandle> depthView =
                m_device.CreateTextureView(m_depthTexture, new TextureViewDesc());
            if (depthView.IsOk)
            {
                m_depthView = depthView.Value;
            }
        }

        if (!m_depthView.IsValid)
        {
            DestroyTargets();
            return;
        }

        if (m_renderer != null)
        {
            m_renderer.RegisterExternalTexture(m_key, m_colorView);
            m_registered = true;
        }

        Invalidate();
        OnResized?.Invoke(width, height);
    }

    private void DestroyTargets()
    {
        if (m_device == null)
        {
            return;
        }

        // The device invalidates what it destroys.
        if (m_depthView.IsValid)
        {
            TextureViewHandle view = m_depthView;
            m_device.DestroyTextureView(ref view);
            m_depthView = view;
        }

        if (m_depthTexture.IsValid)
        {
            TextureHandle texture = m_depthTexture;
            m_device.DestroyTexture(ref texture);
            m_depthTexture = texture;
        }

        if (m_colorAlternateView.IsValid)
        {
            TextureViewHandle view = m_colorAlternateView;
            m_device.DestroyTextureView(ref view);
            m_colorAlternateView = view;
        }

        if (m_colorView.IsValid)
        {
            TextureViewHandle view = m_colorView;
            m_device.DestroyTextureView(ref view);
            m_colorView = view;
        }

        if (m_colorTexture.IsValid)
        {
            TextureHandle texture = m_colorTexture;
            m_device.DestroyTexture(ref texture);
            m_colorTexture = texture;
        }
    }

    private void ReleaseTargets()
    {
        if (m_registered && (m_renderer != null))
        {
            m_renderer.UnregisterExternalTexture(m_key);
        }

        m_registered = false;
        DestroyTargets();
    }
}
