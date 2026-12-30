using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.GUI;
using Diligent.Render;
using Diligent.RHI;
using Diligent.Scenes;

using Math = Diligent.Core.Math;

namespace Diligent.Engine.GUI;

/// The two overlay roles through GUI.Hosting's GuiPassRenderer, the GPU bring-up, and an editor's
/// preview.
///
/// The scene tier draws each scene's root inside the compose, wherever that scene renders, laid out
/// at the view's viewport (a split screen's half lays out its own). The screen tier draws once per
/// window target after everything else: recorded before the host's pass (PrepareOverlay, its
/// offscreen layers on the host's encoder), then drawn in it.
public sealed partial class GuiSubsystem : ISceneOverlay, IScreenOverlay
{
    /// Above the engine's own overlays (0).
    public int OverlayOrder => 10;

    /// Whether the overlays draw: the renderer is up and its shaders resolved.
    public bool IsRenderReady =>
        (m_renderState != null) && (m_renderState.Renderer != null)
        && m_renderState.Renderer.IsUsable;

    /// The GPU side, by whoever owns graphics (the application's startup): the VG shaders from the
    /// data mount, the renderer. IDEMPOTENT; without it the overlays draw nothing. The device is
    /// BORROWED and outlives the subsystem's shutdown, which waits for it. A texture that is
    /// removed or remade is destroyed through the device, which keeps it while a frame in flight
    /// still samples it.
    public void EnsureRenderReady(IDevice device, int frameCount)
    {
        if ((m_renderState != null) && (m_renderState.Device != null))
        {
            return;
        }

        m_renderState?.Dispose();
        m_renderState = new GuiRenderState
        {
            Device = device,
        };
        if ((m_dataFileSystem == null) || !m_renderState.Shaders.Load(device, m_dataFileSystem))
        {
            GlobalLogger.Log(LogLevel.Error,
                $"GUI: no shader compiler and no shader pack: the GUI will not draw");
            return;
        }

        m_renderState.Renderer = new GuiPassRenderer(device,
            (uint)System.Math.Max(frameCount, 1), Fonts, m_renderState.Shaders.Set);
        m_context.PictureBaker = m_renderState.Renderer.Baker;
        GuiPassRenderer renderer = m_renderState.Renderer;

        // The provider's from here; told at once of every key a texture backs now.
        m_resources.SetTextureSink((key, view) =>
        {
            if (view.IsValid)
            {
                renderer.RegisterTexture(key, view);
            }
            else
            {
                renderer.UnregisterTexture(key);
            }
        });
    }

    /// The scene tier, before the view's pass: the view's scene root laid out at its viewport and
    /// recorded, its offscreen layers on the frame's encoder.
    public void PrepareOverlay(ICommandEncoder encoder, SceneOverlayView view)
    {
        if (!IsRenderReady)
        {
            return;
        }

        // A view prepared in an earlier frame and never drawn is dropped, as is this view's own.
        List<(SceneOverlayView View, GuiPassRenderer.Prepared Prepared)> scenes = m_renderState!.Scenes;
        _ = scenes.RemoveAll(entry => (entry.View.FrameIndex != view.FrameIndex) || SameView(entry.View, view));
        if ((view.ViewportWidth == 0) || (view.ViewportHeight == 0))
        {
            return;
        }

        // The bakes before any pass samples them, once a frame.
        _ = m_renderState.Renderer!.RecordBakes(encoder, view.FrameIndex);
        SceneRoot? root = LayOutSceneTier(view);
        if (root != null)
        {
            scenes.Add((view, m_renderState.Renderer.Prepare(root, ScenePass(view), encoder)));
        }
    }

    /// The scene tier: what PrepareOverlay recorded for this view, else the view's scene root laid
    /// out at the view's viewport and drawn there now, its layers in place.
    public void Render(IRenderPassEncoder encoder, SceneOverlayView view)
    {
        if (!IsRenderReady || (view.ViewportWidth == 0) || (view.ViewportHeight == 0))
        {
            return;
        }

        List<(SceneOverlayView View, GuiPassRenderer.Prepared Prepared)> scenes = m_renderState!.Scenes;
        for (int i = 0; i < scenes.Count; i++)
        {
            if (SameView(scenes[i].View, view))
            {
                m_renderState.Renderer!.Draw(encoder, scenes[i].Prepared);
                scenes.RemoveAt(i);
                return;
            }
        }

        SceneRoot? root = LayOutSceneTier(view);
        if (root != null)
        {
            m_renderState.Renderer!.DrawInPass(root, encoder, ScenePass(view));
        }
    }

    /// The view's scene root with its billboards placed through the view's camera and laid out at
    /// its viewport, or null when the view's scene shows nothing of the GUI's.
    private SceneRoot? LayOutSceneTier(SceneOverlayView view)
    {
        GuiSceneTier? tier = null;
        foreach (GuiSceneTier known in m_sceneTiers)
        {
            if ((known.Scene != null) && (known.Scene.Key == view.SceneKey))
            {
                tier = known;
            }
        }

        // A scene's GUI draws while it shows a canvas or a billboard; its billboards placed
        // through this view's camera before the layout.
        if ((tier == null) || (tier.Root == null) || !HasContent(tier))
        {
            return null;
        }

        PlaceBillboards(tier, view);

        // Laid out at the viewport's size (a split screen's half lays out its own) and drawn there.
        StyleAndLayOut(tier.Root, new Float2(view.ViewportWidth, view.ViewportHeight));
        return tier.Root;
    }

    private static GuiPassView ScenePass(SceneOverlayView view) => new GuiPassView
    {
        X = view.ViewportX,
        Y = view.ViewportY,
        Width = view.ViewportWidth,
        Height = view.ViewportHeight,
        Format = view.TargetFormat,
        DepthStencilFormat = view.DepthStencilFormat,
        Encoded = view.EncodedTarget,
        FrameIndex = view.FrameIndex,
    };

    private static bool SameView(SceneOverlayView a, SceneOverlayView b) =>
        (a.SceneKey == b.SceneKey) && (a.ViewportX == b.ViewportX) && (a.ViewportY == b.ViewportY)
        && (a.ViewportWidth == b.ViewportWidth) && (a.ViewportHeight == b.ViewportHeight)
        && (a.TargetFormat == b.TargetFormat) && (a.DepthStencilFormat == b.DepthStencilFormat)
        && (a.EncodedTarget == b.EncodedTarget) && (a.FrameIndex == b.FrameIndex);

    /// The screen tier, before the pass: the frame's bakes, then the drawn run's tier and the
    /// shared one recorded, their offscreen layers on the host's encoder.
    public void PrepareOverlay(ICommandEncoder encoder, ScreenOverlayView view)
    {
        if (!IsRenderReady)
        {
            return;
        }

        m_renderState!.ScreenPrepared = false;

        // The bakes before any pass samples them, once a frame.
        _ = m_renderState.Renderer!.RecordBakes(encoder, view.FrameIndex);
        if ((m_screen.Root == null) || (view.Width == 0) || (view.Height == 0))
        {
            return;
        }

        // The drawn run's own screens (its Game tab), then the shared tier above them.
        GuiScreenTier? run = m_runScreens ? FindRunTier(m_renderRun) : null;
        m_renderState.HasRunScreen = run != null;
        if (run != null)
        {
            m_renderState.RunScreen = PrepareScreenTier(run, view, encoder);
        }

        m_renderState.Screen = PrepareScreenTier(m_screen, view, encoder);
        m_renderState.ScreenView = view;
        m_renderState.ScreenPrepared = true;
    }

    /// The screen tier: what PrepareOverlay recorded for this view, else recorded now, its layers
    /// drawn in place.
    public void Render(IRenderPassEncoder encoder, ScreenOverlayView view)
    {
        if (!IsRenderReady || (m_screen.Root == null) || (view.Width == 0) || (view.Height == 0))
        {
            return;
        }

        bool prepared = m_renderState!.ScreenPrepared && SameView(m_renderState.ScreenView, view);
        m_renderState.ScreenPrepared = false;
        GuiPassRenderer renderer = m_renderState.Renderer!;
        if (prepared)
        {
            if (m_renderState.HasRunScreen)
            {
                renderer.Draw(encoder, m_renderState.RunScreen);
            }

            renderer.Draw(encoder, m_renderState.Screen);
            return;
        }

        GuiScreenTier? run = m_runScreens ? FindRunTier(m_renderRun) : null;
        if (run != null)
        {
            renderer.Draw(encoder, PrepareScreenTier(run, view, null));
        }

        renderer.Draw(encoder, PrepareScreenTier(m_screen, view, null));
    }

    // ==================== an editor's preview ====================

    /// `markup` built for an editor's page in the GUI's own context (the game's fonts, theme and
    /// sheets), in a root of its own that is never in a tier and takes no input; `css`, when given,
    /// a sheet over it alone (a sheet's page). What the loader dropped goes to `diagnostics`. Null
    /// when the markup does not build.
    public SceneRoot? CreatePreview(string markup, string css = "",
        List<GuiDiagnostic>? diagnostics = null)
    {
        if (string.IsNullOrEmpty(markup))
        {
            return null;
        }

        MarkupLoader loader = new MarkupLoader(m_context.ElementSet, m_resources, Fonts);
        loader.SetDataModel(m_context.Data);
        loader.SetDiagnostics(diagnostics);
        Node? tree = loader.LoadFromString(markup);
        if (tree == null)
        {
            return null;
        }

        SceneRoot root = new SceneRoot(m_context);
        using (new Node.StyleWriteScope(root))
        {
            // The document fills it.
            root.EditLayoutStyle(s => s.Kind = Display.Stack);
        }

        _ = root.AddChild(tree);
        if (!string.IsNullOrEmpty(css))
        {
            // In a GUI by now (the root's): the sheet holds it weakly through its element table.
            StyleSheet sheet = new StyleSheet();
            CSSParser.Parse(css, "preview", sheet);
            _ = m_styles.SetSubtreeSheet(tree, sheet);
        }

        return root;
    }

    /// `root` laid out at `width` x `height` and drawn into `target` (in RenderTarget state, and
    /// left so) in a pass of its own on `encoder`, over what is there.
    public void RenderPreview(SceneRoot? root, ICommandEncoder encoder, TextureViewHandle target,
        TextureFormat format, uint width, uint height, uint frameIndex)
    {
        ArgumentNullException.ThrowIfNull(encoder);

        if (!IsRenderReady || (root == null) || !target.IsValid || (width == 0) || (height == 0))
        {
            return;
        }

        GuiPassRenderer renderer = m_renderState!.Renderer!;

        // Before the pass samples them, once a frame.
        _ = renderer.RecordBakes(encoder, frameIndex);
        StyleAndLayOut(root, new Float2(width, height));

        // A stencil attachment as the game's screen overlay has, so the preview clips and fills as
        // the game does.
        GuiRenderState.PreviewStencil? stencil = m_renderState.EnsurePreviewStencil(width, height);
        GuiPassView view = new GuiPassView
        {
            Width = width,
            Height = height,
            Format = format,
            DepthStencilFormat = (stencil != null)
                ? m_renderState.PreviewStencilFormat
                : TextureFormat.Undefined,
            FrameIndex = frameIndex,
        };
        GuiPassRenderer.Prepared prepared = renderer.Prepare(root, view, encoder);
        ColorAttachment color = new ColorAttachment
        {
            View = target,
            LoadOp = LoadOp.Load,
            StoreOp = StoreOp.Store,
        };
        RenderPassDesc pass = new RenderPassDesc();
        pass.ColorAttachments.Add(color);
        if (stencil != null)
        {
            // Cleared every time, as stencil-then-cover expects, so its old contents can go.
            encoder.TransitionTexture(stencil.Texture, ResourceState.Undefined,
                ResourceState.DepthStencilWrite);
            DepthStencilAttachment ds = new DepthStencilAttachment
            {
                View = stencil.View,
                DepthLoadOp = LoadOp.Clear,
                DepthStoreOp = StoreOp.DontCare,
                StencilLoadOp = LoadOp.Clear,
                StencilStoreOp = StoreOp.DontCare,
                StencilClearValue = 0,
            };
            pass.DepthStencilAttachment = ds;
        }

        IRenderPassEncoder? passEncoder = encoder.BeginRenderPass(pass);
        if (passEncoder != null)
        {
            renderer.Draw(passEncoder, prepared);
            passEncoder.End();
        }
    }

    private static GuiPassView ScreenPass(ScreenOverlayView view) => new GuiPassView
    {
        Width = view.Width,
        Height = view.Height,
        Format = view.TargetFormat,
        DepthStencilFormat = view.DepthStencilFormat,
        Encoded = view.EncodedTarget,
        FrameIndex = view.FrameIndex,
    };

    private static bool SameView(ScreenOverlayView a, ScreenOverlayView b) =>
        (a.Width == b.Width) && (a.Height == b.Height) && (a.TargetFormat == b.TargetFormat)
        && (a.DepthStencilFormat == b.DepthStencilFormat) && (a.FrameIndex == b.FrameIndex)
        && (a.EncodedTarget == b.EncodedTarget)
        && (a.SafeArea.X == b.SafeArea.X) && (a.SafeArea.Y == b.SafeArea.Y)
        && (a.SafeArea.Width == b.SafeArea.Width) && (a.SafeArea.Height == b.SafeArea.Height)
        && (a.PreRotation == b.PreRotation);

    /// How many times the screen reference fits a frame of `size` target pixels at `scale` of them
    /// per unit: the smaller of the two axes, so the reference stays whole on both. One when no
    /// reference is set.
    private float ReferenceScale(Float2 size, float scale)
    {
        if ((m_screenReference.X <= 0.0f) || (m_screenReference.Y <= 0.0f) || (scale <= 0.0f)
            || (size.X <= 0.0f) || (size.Y <= 0.0f))
        {
            return 1.0f;
        }

        return Math.Min(size.X / scale / m_screenReference.X, size.Y / scale / m_screenReference.Y);
    }

    /// A screen tier placed on `view`'s target and recorded (its layers on `encoder` when given,
    /// else drawn in place): laid out at the game's resolution over its scale and drawn into the
    /// fitted rectangle, turned with the game's image, or at the target's own size over all of it.
    /// It is placed in the window's space, where the pointer is, then drawn onto the target turned
    /// with it when the window draws pre-rotated.
    private GuiPassRenderer.Prepared PrepareScreenTier(GuiScreenTier tier, ScreenOverlayView view,
        ICommandEncoder? encoder)
    {
        Float2 window = view.WindowSize;
        tier.TargetSize = window;
        tier.Area = view.SafeArea;
        GuiScreenPlacement inWindow = PlaceScreen(tier.Resolution, tier.Fit, tier.Orientation,
            window, view.SafeArea);
        tier.Turn = inWindow.Turn;
        GuiScreenPlacement place = PlaceOnTarget(inWindow, window, view.PreRotation);
        GuiPassView pass = ScreenPass(view);
        Float2 size = window;
        float scale = 1.0f;
        if (place.Fitted)
        {
            pass.X = (int)place.Rect.X;
            pass.Y = (int)place.Rect.Y;
            pass.Width = (uint)Math.Max(place.Rect.Width, 1.0f);
            pass.Height = (uint)Math.Max(place.Rect.Height, 1.0f);
            pass.Transform = place.Transform;
            size = place.DrawSize;
            scale = place.DpiScale;
        }

        scale *= ReferenceScale(size, scale);
        if (tier.Root!.DisplayScale != scale)
        {
            tier.Root.DisplayScale = scale;
        }

        StyleAndLayOut(tier.Root, size);
        return m_renderState!.Renderer!.Prepare(tier.Root, pass, encoder);
    }
}
