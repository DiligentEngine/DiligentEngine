using System;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Graphics;
using Diligent.Profiling;
using Diligent.RHI;
using Diligent.VG;
using Diligent.VG.Renderer;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// The frame: the host's update (input, the GUI's clock, every pane styled and laid out), what an
// application changes afterwards laid out before the draw, and one window drawn.
public sealed partial class GuiHost
{
    /// Frames a window's panes were drawn in, and frames a window encoded its last batch again.
    public ulong FramesDrawn { get; private set; }

    public ulong FramesReused { get; private set; }

    /// Each pane's root takes its window's size and scale now (Update does it too): an
    /// application that sizes its own nodes from a root's size calls it first, so they follow a
    /// resized window in the same frame rather than the next.
    public void SizePanes()
    {
        foreach (Attached attached in m_attached)
        {
            if (SizePanes(
                attached.Data,
                attached.Window,
                attached.Window.Window.ContentScale * m_uiScale))
            {
                attached.Data.NeedsFrame = true;
            }
        }
    }

    /// Once per frame: each window's input to its panes, the GUI's clock, then every pane styled
    /// and laid out at its region's size and its window's scale, and asked whether it needs a
    /// frame (a pane of another GUI runs on that GUI's clock, which its owner advances).
    public void Update(float deltaTime)
    {
        // What the player uses now, from this frame's devices, before the panes' bridges pass it
        // on with their input.
        using (GlobalProfiler.ProfileScope("GUI.Input"))
        {
            using (GlobalProfiler.ProfileScope("GUI.Input.Kind"))
            {
                m_inputKind.Update(new Diligent.Input.ShellInputSource(m_shell.Input));
            }

            using (GlobalProfiler.ProfileScope("GUI.Input.Router"))
            {
                m_router.Update();
            }

            using (GlobalProfiler.ProfileScope("GUI.Input.WindowEvents"))
            {
                ReportWindowEvents();
            }

            using (GlobalProfiler.ProfileScope("GUI.Input.Route"))
            {
                // A handler may close, detach or attach a window: that waits for the context's
                // mutations, drained next, so nothing routing is freed under it.
                m_routing = true;
                RouteInput();
                m_routing = false;
            }
        }

        // By ticks: TimeSpan.FromSeconds would round to whole milliseconds.
        using (GlobalProfiler.ProfileScope("GUI.Context"))
        {
            // Actions, effects, mutations, accessibility.
            m_context.Update(new TimeSpan((long)(deltaTime * (double)TimeSpan.TicksPerSecond)));
        }

        // Each pane styled and laid out, then the hosted content placed.
        using (GlobalProfiler.ProfileScope("GUI.Panes"))
        {
            foreach (Attached attached in m_attached)
            {
                GuiWindowData data = attached.Data;
                RenderWindow window = attached.Window;
                float scale = window.Window.ContentScale * m_uiScale;
                bool needs = SizePanes(data, window, scale) || data.NeedsFrame;
                foreach (GuiWindowData.Pane pane in data.Panes)
                {
                    StyleAndLayOut(pane.Root!, pane.Styles);
                    needs = pane.Root!.NeedsFrame() || needs;
                }

                data.NeedsFrame = needs;
            }

            PlaceContents();

            // Placing can change what a node shows after the panes were asked (a viewport made
            // again at a new size frees the image the last batch drew): such a window draws again,
            // never reuses.
            foreach (Attached attached in m_attached)
            {
                foreach (GuiWindowData.Pane pane in attached.Data.Panes)
                {
                    if (pane.Root!.NeedsRedraw)
                    {
                        attached.Data.NeedsFrame = true;
                    }
                }
            }
        }

        m_bakesRecorded = false;
    }

    /// Styles and lays out again what changed since Update, and places the hosted contents, so
    /// what an application changes between Update and the draw (a page showing a badge, a label
    /// shown as a run starts) draws where it is laid out, not first where it was. Each pass visits
    /// only what changed, so a frame with nothing changed costs a walk of nothing.
    public void LayOutChanges()
    {
        using (GlobalProfiler.ProfileScope("GUI.Panes.Changes"))
        {
            foreach (Attached attached in m_attached)
            {
                foreach (GuiWindowData.Pane pane in attached.Data.Panes)
                {
                    StyleAndLayOut(pane.Root!, pane.Styles);
                    if (pane.Root!.NeedsRedraw)
                    {
                        attached.Data.NeedsFrame = true;
                    }
                }
            }

            PlaceContents();
        }
    }

    /// Draws `frame`'s window: its panes when any needs a frame (else the batch drawn last) and
    /// the overlay, the baker's queue (once a frame, before any pass samples it), the layers, then
    /// the pass.
    public void RenderWindow(ref FrameContext frame)
    {
        if (!frame.Valid || (frame.Encoder == null) || (frame.Window == null))
        {
            return;
        }

        GuiWindowData? data = Find(frame.Window);
        if (data == null)
        {
            return;
        }

        // The frame's encoder in a local: `frame` is passed by reference and written to below, so
        // the check above does not travel with it.
        ICommandEncoder commands = frame.Encoder;

        if (data.NeedsFrame)
        {
            data.Canvas!.Clear();
            DrawContext context = new DrawContext(data.Canvas);
            foreach (GuiWindowData.Pane pane in data.Panes)
            {
                Rectangle area = AreaOf(frame.Window, pane.Region);
                data.Canvas.PushState();
                data.Canvas.Translate(area.X, area.Y);
                pane.Root!.DrawFrame(new DrawContext(data.Canvas));
                data.Canvas.PopState();
            }

            m_overlay?.Invoke(frame.Window, context);
            data.NeedsFrame = false;
            FramesDrawn++;
        }
        else
        {
            FramesReused++;
        }

        if ((Baker != null) && m_bakerReady && !m_bakesRecorded)
        {
            _ = Baker.Record(commands, (int)frame.FrameIndex);
            m_bakesRecorded = true;
        }

        // What the window's nodes show from outside the GUI, drawn before the GUI samples it.
        using (GlobalProfiler.ProfileScope("GUI.Hosted"))
        {
            foreach (Hosted hosted in m_contents)
            {
                Node? node = hosted.Content.HostedNode;
                if (ReferenceEquals(hosted.Window, frame.Window) && (node != null)
                    && node.IsTreeVisible)
                {
                    hosted.Content.Record(commands, (int)frame.FrameIndex);
                }
            }
        }

        LogSizes(ref frame, data);

        // The UI's GPU work from here (its layers, then its pass) is `gui.window` in the profiler;
        // what the window's nodes recorded above (a hosted view) is their own.
        if (m_device.Raw != null)
        {
            data.GpuTimer.Begin(m_device.Raw, commands, frame.FrameIndex, m_device.FramesInFlight);
        }

        EncodeWindow(ref frame, commands, data);
        data.GpuTimer.End(commands);
    }

    // The window's batch on the GPU: its upload, its layers and its pass.
    private void EncodeWindow(ref FrameContext frame, ICommandEncoder commands, GuiWindowData data)
    {
        VGBatch batch = data.Canvas!.GetBatch();
        int slot = (int)frame.FrameIndex;
        data.Renderer.BeginFrame(slot);
        VGRenderSlice slice;

        // The batch's vertices, textures and bind groups for the GPU.
        using (GlobalProfiler.ProfileScope("GUI.Prepare"))
        {
            slice = data.Renderer.Prepare(batch, slot, frame.Width, frame.Height);
        }

        // Offscreen layers, each a pass of its own.
        using (GlobalProfiler.ProfileScope("GUI.Layers"))
        {
            data.Renderer.RenderLayers(commands, slot, slice);
        }

        // The window's pass: every draw command.
        using (GlobalProfiler.ProfileScope("GUI.Encode"))
        {
            ClearColor clear = ClearFor(data.Encoded);
            TextureViewHandle view =
                data.Encoded ? frame.BackbufferAlternateView : frame.BackbufferView;

            // The targets follow the backbuffer this frame draws into, not the window: while a
            // window is resized its swapchain need not match it, and a pass resolves only into its
            // own size. New ones are made at once and the old retired, freed once the frames in
            // flight that drew into them are done: no wait for the GPU, which on the web would
            // yield to the browser with the canvas's texture taken.
            RetireTargets(data);
            if (data.Multisampled
                && ((data.Targets == null) || !data.Targets.Matches(frame.Width, frame.Height)))
            {
                if (data.Targets != null)
                {
                    data.Retired.Add(new GuiWindowData.RetiredTargets(
                        data.Targets, m_device.FramesInFlight));
                }

                data.Targets = MakeTargets(data.DrawFormat, frame.Width, frame.Height);
            }

            if ((data.Targets != null) && data.Targets.Matches(frame.Width, frame.Height))
            {
                RenderPassDesc pass =
                    data.Targets.BeginPass(commands, view, clear, "GUI");
                IRenderPassEncoder? encoder = commands.BeginRenderPass(pass);
                if (encoder != null)
                {
                    data.Renderer.Render(encoder, frame.Width, frame.Height, slot, slice);
                    encoder.End();
                }

                return;
            }

            // A renderer made for the multisampled pass cannot draw the plain one (its pipelines'
            // sample count is the targets'): with no targets at this size the frame is only
            // cleared, and the next draws again.
            IRenderPassEncoder? backbufferPass = frame.BeginBackbufferPass(clear, view);
            if (backbufferPass != null)
            {
                if (!data.Multisampled)
                {
                    data.Renderer.Render(
                        backbufferPass, frame.Width, frame.Height, slot, slice);
                }
                else
                {
                    data.NeedsFrame = true;
                }
            }

            frame.EndBackbufferPass();
        }
    }

    /// Styles `root` through `styles` (null: the host's) and lays it out, as Update does each
    /// pane's: for a root drawn elsewhere (offscreen).
    public void StyleAndLayOut(SceneRoot root, StyleManager? styles = null)
    {
        ArgumentNullException.ThrowIfNull(root);

        StyleManager manager = styles ?? m_styles;
        manager.MediaContext = root.MediaContext;
        manager.ApplyTree(root);
        root.UpdateLayout();
    }

    // One of `data`'s frames begins: the retired targets age, those no frame in flight uses go.
    private static void RetireTargets(GuiWindowData data)
    {
        for (int i = data.Retired.Count; i > 0; i--)
        {
            GuiWindowData.RetiredTargets retired = data.Retired[i - 1];
            uint left = retired.FramesLeft;
            retired.FramesLeft = (left > 0) ? (left - 1) : 0;
            if (left <= 1)
            {
                data.Retired.RemoveAt(i - 1);
                retired.Targets.Dispose();
            }
        }
    }

    // The panes' roots at their regions' sizes and the window's scale; whether one changed.
    private static bool SizePanes(GuiWindowData data, RenderWindow window, float scale)
    {
        bool changed = false;
        foreach (GuiWindowData.Pane pane in data.Panes)
        {
            SceneRoot root = pane.Root!;
            Rectangle area = AreaOf(window, pane.Region);
            if (root.DisplayScale != scale)
            {
                root.DisplayScale = scale;
            }

            Float2 size = root.ViewportSize;
            if ((size.X != area.Width) || (size.Y != area.Height))
            {
                root.ViewportSize = new Float2(area.Width, area.Height);
                changed = true;
            }
        }

        return changed;
    }

    // Every size a window's drawing depends on, once per frame size: on a scaled display the
    // window's units, its pixels, the swapchain and the root's viewport must agree to fill it.
    private static void LogSizes(ref FrameContext frame, GuiWindowData data)
    {
        if ((frame.Width == data.LoggedWidth) && (frame.Height == data.LoggedHeight))
        {
            return;
        }

        data.LoggedWidth = frame.Width;
        data.LoggedHeight = frame.Height;
        Diligent.Shell.IWindow os = frame.Window!.Window;
        SceneRoot? root = data.Root;
        ISwapChain? swap = frame.Window.Swap;
        GlobalLogger.Log(
            LogLevel.Information,
            $"GUI: window {os.Id}: {os.Width}x{os.Height} units, {os.PixelWidth}x{os.PixelHeight} pixels, content scale {os.ContentScale}; frame {frame.Width}x{frame.Height}; swapchain {(swap != null ? swap.Width : 0)}x{(swap != null ? swap.Height : 0)}; root viewport {(root != null ? root.ViewportSize.X : 0.0f)}x{(root != null ? root.ViewportSize.Y : 0.0f)}, size {(root != null ? root.Size.X : 0.0f)}x{(root != null ? root.Size.Y : 0.0f)}, display scale {(root != null ? root.DisplayScale : 0.0f)}");
    }

    // The clear colour for a window: as authored when it blends encoded, else in linear light (an
    // sRGB target encodes what a pass clears to).
    private ClearColor ClearFor(bool encoded)
    {
        if (encoded)
        {
            return new ClearColor(m_clear.R, m_clear.G, m_clear.B, m_clear.A);
        }

        return new ClearColor(
            CoreMath.SrgbToLinear(m_clear.R),
            CoreMath.SrgbToLinear(m_clear.G),
            CoreMath.SrgbToLinear(m_clear.B),
            m_clear.A);
    }
}
