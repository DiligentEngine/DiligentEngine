using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Graphics;
using Diligent.RHI;
using Diligent.VG;
using Diligent.VG.Renderer;

namespace Diligent.GUI;

// The windows a host serves: attaching one with its root, the panes over regions of it, the
// windows it opens itself through the application's opener, who is told what happens to them, and
// where each root is on the screen.
public sealed partial class GuiHost
{
    public int WindowCount => m_attached.Count;

    /// It opens windows of its own: it has an opener, and the shell opens windows beside the main
    /// one (not the web's one canvas).
    public bool CanOpenWindows => (m_opener != null) && (m_opener.Open != null)
        && (m_opener.Close != null) && Capabilities.MultipleWindows;

    /// Whether its windows hold the places it gives them and the pointer is read across them, as
    /// the shell says (not Wayland, where a client does neither, nor the web's one canvas).
    public bool PlacesWindows => Capabilities.PlacesWindows;

    /// The screens there are, as the shell last read them (the shell's, valid until it reads them
    /// again).
    public ReadOnlySpan<Diligent.Shell.Screen> Screens
    {
        get
        {
            Diligent.Shell.IWindowManager? windows = m_shell.WindowManager;
            return (windows != null) ? windows.Screens : default;
        }
    }

    private Diligent.Shell.WindowCapabilities Capabilities =>
        m_shell.WindowManager?.Capabilities
            ?? new Diligent.Shell.WindowCapabilities(false, false);

    /// Calls `visit` with each window the host draws in, in the order they were attached (the main
    /// window first, then each floating panel's own).
    public void ForEachWindow(Action<RenderWindow> visit)
    {
        ArgumentNullException.ThrowIfNull(visit);

        foreach (Attached attached in m_attached)
        {
            visit(attached.Window);
        }
    }

    /// Gives `window` the root `root` (made with Context) over all of it: its canvas, renderer,
    /// targets and input. Attaching again replaces the window's panes.
    public void AttachWindow(RenderWindow window, SceneRoot root)
    {
        ArgumentNullException.ThrowIfNull(window);

        if ((root == null) || (m_device.Raw == null) || !m_shaders.IsUsable)
        {
            return;
        }

        if (Find(window) != null)
        {
            if (m_routing)
            {
                // Its panes may be the ones routing: replaced once that is done. WHERE THE BEEF
                // HELD THE ROOT while the mutation waited, because the caller might let its own
                // reference go, the closure holds it here.
                m_context.MutationQueue.Enqueue(() => AttachWindow(window, root));
                return;
            }

            DetachWindow(window);
        }

        GuiWindowData data = new GuiWindowData
        {
            Canvas = new VGContext(m_fonts),
        };

        ISwapChain? swap = window.Swap;
        data.Encoded = (m_blendSpace == VGBlendSpace.Encoded) && (swap != null)
            && (swap.AlternateViewFormat != TextureFormat.Undefined);
        data.DrawFormat = (swap == null)
            ? TextureFormat.RGBA8UnormSrgb
            : (data.Encoded ? swap.AlternateViewFormat : swap.Format);
        data.Targets = MakeTargets(
            data.DrawFormat, window.Window.PixelWidth, window.Window.PixelHeight);

        bool targets = data.Targets != null;
        data.Multisampled = targets;
        VGBlendSpace space = data.Encoded ? VGBlendSpace.Encoded : VGBlendSpace.Linear;
        VGTargetConfig config = targets ? data.Targets!.ConfigFor(space) : new VGTargetConfig();
        config.BlendSpace = space;
        if (data.Renderer.Initialize(
            m_device.Raw,
            m_shaders.Vertex,
            m_shaders.Fragment,
            data.DrawFormat,
            (int)m_device.FramesInFlight,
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
            data.Dispose();
            return;
        }

        data.Canvas!.SetPerPixelGradients(
            m_shaders.GradientRadial.IsValid && m_shaders.GradientConic.IsValid);
        data.Canvas.SetAnalyticBoxes(
            m_shaders.BoxVertex.IsValid && m_shaders.BoxFragment.IsValid);
        data.Canvas.SetLayers(m_shaders.Layer.IsValid);
        data.Canvas.SetStencilFills(data.Renderer.StencilFillsSupported);

        // The bakes: the first window gives the baker its format, every window samples them.
        if (EnsureBaker(data.DrawFormat, config.BlendSpace))
        {
            Baker!.AddTarget(data.Renderer);
        }

        // A payload replaced while frames in flight use it: the device keeps its GPU objects until
        // they are done.
        window.Data = data;
        m_attached.Add(new Attached(window, data));
        AddPane(window, root, new Rectangle(0.0f, 0.0f, 0.0f, 0.0f));
    }

    /// Another root in `window` (attached first), over `region` of it in its pixels (empty: all of
    /// it), with its own input; `styles` styles it when it belongs to another GUI (a tool's), else
    /// the host's do. Drawn after the window's root and the panes added before it. `styles` is
    /// borrowed.
    public void AddPane(RenderWindow window, SceneRoot root, Rectangle region,
        StyleManager? styles = null)
    {
        ArgumentNullException.ThrowIfNull(window);

        GuiWindowData? data = Find(window);
        if ((data == null) || (root == null))
        {
            return;
        }

        Rectangle area = AreaOf(window, region);
        GuiWindowData.Pane pane = new GuiWindowData.Pane
        {
            Root = root,
            Region = region,
            Styles = styles,
            Surface = new Diligent.Shell.InputSurface(
                m_shell.Input!,
                window.Window.Id,
                new ContentFit(
                    InWindowUnits(window, area),
                    new Float2(area.Width, area.Height),
                    FitMode.Stretch)),
        };

        m_router.AddSurface(pane.Surface);
        pane.Bridge = new GuiInputBridge(root.EventDispatcher);
        pane.Bridge.SetTextInputTarget(window.Window);
        if (m_shell.Input != null)
        {
            pane.Bridge.SetCursorTarget(m_shell.Input.Mouse);
        }

        // The pointer, the keys or a pad.
        pane.Bridge.SetInputKindTracker(m_inputKind);
        root.EventDispatcher.Clipboard = m_clipboard;
        root.DisplayScale = window.Window.ContentScale * m_uiScale;
        root.ViewportSize = new Float2(area.Width, area.Height);
        data.PaneList.Add(pane);
        data.NeedsFrame = true;
    }

    /// Moves a pane (the window's root too) to `region` of its window (empty: all of it).
    public void SetPaneRegion(SceneRoot root, Rectangle region)
    {
        GuiWindowData.Pane? pane = FindPane(root);
        if ((pane == null)
            || ((pane.Region.X == region.X) && (pane.Region.Y == region.Y)
                && (pane.Region.Width == region.Width)
                && (pane.Region.Height == region.Height)))
        {
            // The same again changes nothing.
            return;
        }

        pane.Region = region;
        GuiWindowData? data = FindData(root);
        if (data != null)
        {
            data.NeedsFrame = true;
        }
    }

    /// Takes a pane added with AddPane out of its window.
    public void RemovePane(SceneRoot root)
    {
        foreach (Attached attached in m_attached)
        {
            for (int i = 1; i < attached.Data.Panes.Count; i++)
            {
                GuiWindowData.Pane pane = attached.Data.Panes[i];
                if (!ReferenceEquals(pane.Root, root))
                {
                    continue;
                }

                Forget(pane);
                attached.Data.PaneList.RemoveAt(i);
                attached.Data.NeedsFrame = true;
                return;
            }
        }
    }

    /// How the host opens a window for a root; without one it opens none. Replaces the last.
    public void SetWindowOpener(WindowOpener? opener) => m_opener = opener;

    /// Opens an OS window as `settings` say and gives it `root` (made with Context); the window
    /// (its opener's), or null when it opens none.
    public RenderWindow? OpenWindow(SceneRoot root, Diligent.Shell.WindowSettings settings)
    {
        if (!CanOpenWindows || (root == null))
        {
            return null;
        }

        RenderWindow? window = m_opener!.Open!(settings);
        if (window == null)
        {
            return null;
        }

        AttachWindow(window, root);
        if (Find(window) == null)
        {
            // Attaching failed: no window without its GUI.
            m_opener.Close!(window);
            return null;
        }

        return window;
    }

    /// Closes the window OpenWindow opened for `root`: detached, then closed by its opener. Asked
    /// from input the host is routing (a close button inside the window), it happens once the
    /// routing is done, in the same frame.
    public void CloseWindow(SceneRoot root)
    {
        RenderWindow? window = WindowFor(root);
        if ((window == null) || (m_opener == null) || (m_opener.Close == null))
        {
            return;
        }

        if (m_routing)
        {
            m_context.MutationQueue.Enqueue(() =>
            {
                // Closed meanwhile: nothing.
                if ((Find(window) != null) && (m_opener != null) && (m_opener.Close != null))
                {
                    DetachWindow(window);
                    m_opener.Close(window);
                }
            });

            return;
        }

        DetachWindow(window);
        m_opener.Close(window);
    }

    /// Adds a listener to the windows' events (the application's, docking's), each told in the
    /// order added; the token removes it.
    public uint AddWindowEventListener(WindowEventListener listener)
    {
        ArgumentNullException.ThrowIfNull(listener);

        m_windowListeners.Add(new WindowListener
        {
            Token = m_nextWindowListener,
            Listener = listener,
            Removed = false,
        });

        return m_nextWindowListener++;
    }

    /// One removed while the listeners are told (by itself) is told no more, and goes once they
    /// return.
    public void RemoveWindowEventListener(uint token)
    {
        for (int i = 0; i < m_windowListeners.Count; i++)
        {
            if ((m_windowListeners[i].Token != token) || m_windowListeners[i].Removed)
            {
                continue;
            }

            if (m_tellingListeners)
            {
                WindowListener listener = m_windowListeners[i];
                listener.Removed = true;
                m_windowListeners[i] = listener;
            }
            else
            {
                m_windowListeners.RemoveAt(i);
            }

            return;
        }
    }

    /// Stops drawing and feeding the window's panes, and lets their roots go; its renderer forgets
    /// the bakes. The rest of the payload stays on the RenderWindow, which disposes it when it
    /// goes (after the GPU is idle). Asked from input the host is routing, it happens once the
    /// routing is done, in the same frame: the panes it lets go may be the ones routing.
    public void DetachWindow(RenderWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);

        if (m_routing)
        {
            m_context.MutationQueue.Enqueue(() => DetachWindow(window));
            return;
        }

        for (int i = 0; i < m_attached.Count; i++)
        {
            if (!ReferenceEquals(m_attached[i].Window, window))
            {
                continue;
            }

            Forget(m_attached[i]);
            m_attached.RemoveAt(i);
            uint id = window.Window.Id;
            if (m_pressWindow == id)
            {
                m_pressWindow = 0;
            }

            for (int f = 0; f < m_focusOrder.Count; f++)
            {
                if (m_focusOrder[f] == id)
                {
                    m_focusOrder.RemoveAt(f);
                    break;
                }
            }

            return;
        }
    }

    /// The root under `screen` (screen units), the pane on top in the window focused last where
    /// windows overlap, and the point in it (`local`, the root's pointer units); null over none.
    /// Where the host cannot place windows, every window's place is unknown: null.
    public SceneRoot? RootAt(Float2 screen, out Float2 local)
    {
        local = new Float2(0.0f, 0.0f);
        if (!PlacesWindows)
        {
            return null;
        }

        // The window focused last first.
        foreach (uint id in m_focusOrder)
        {
            Attached? attached = FindById(id);
            if (attached.HasValue)
            {
                SceneRoot? root = UnderPoint(attached.Value, screen, out local);
                if (root != null)
                {
                    return root;
                }
            }
        }

        foreach (Attached attached in m_attached)
        {
            SceneRoot? root = UnderPoint(attached, screen, out local);
            if (root != null)
            {
                return root;
            }
        }

        return null;
    }

    public SceneRoot? RootAt(Float2 screen) => RootAt(screen, out _);

    /// Where `local` (a point in `root`, its pointer units) is on the screen; false when the root
    /// is in no window or the host cannot place windows. (What its GUI's drags ask, as
    /// IRootPlaces.)
    public bool ToScreen(SceneRoot root, Float2 local, out Float2 screen)
    {
        screen = new Float2(0.0f, 0.0f);
        if (!PlacesWindows)
        {
            return false;
        }

        foreach (Attached attached in m_attached)
        {
            foreach (GuiWindowData.Pane pane in attached.Data.Panes)
            {
                if (!ReferenceEquals(pane.Root, root))
                {
                    continue;
                }

                Diligent.Shell.IWindow window = attached.Window.Window;
                Rectangle area = AreaOf(attached.Window, pane.Region);

                // The pane's pixels back to window units.
                Float2 ratio = PixelsPerUnit(window);
                screen = new Float2(
                    window.X + ((area.X + local.X) / ratio.X),
                    window.Y + ((area.Y + local.Y) / ratio.Y));
                return true;
            }
        }

        return false;
    }

    /// The multisampled targets `window`'s GUI draws into, sized to its backbuffer as each frame
    /// draws; null when it has none (a plain single-sampled pass). The window's.
    public VGPassTargets? PassTargetsFor(RenderWindow window)
    {
        GuiWindowData? data = Find(window);
        return ((data != null) && data.Multisampled) ? data.Targets : null;
    }

    /// How many replaced targets `window` still keeps for the frames in flight.
    public int RetiredTargetsFor(RenderWindow window) => Find(window)?.Retired.Count ?? 0;

    /// The renderer drawing `window`'s GUI (where a viewport registers its target); null when it
    /// has none. The window's.
    public VGRenderer? RendererFor(RenderWindow window) => Find(window)?.Renderer;

    /// The window `root` is a pane of (its root or another); null when it is in none.
    public RenderWindow? WindowFor(SceneRoot root)
    {
        foreach (Attached attached in m_attached)
        {
            foreach (GuiWindowData.Pane pane in attached.Data.Panes)
            {
                if (ReferenceEquals(pane.Root, root))
                {
                    return attached.Window;
                }
            }
        }

        return null;
    }

    /// Where `root` draws in its window's pixels; empty when it is in none.
    public Rectangle PaneArea(SceneRoot root)
    {
        foreach (Attached attached in m_attached)
        {
            foreach (GuiWindowData.Pane pane in attached.Data.Panes)
            {
                if (ReferenceEquals(pane.Root, root))
                {
                    return AreaOf(attached.Window, pane.Region);
                }
            }
        }

        return new Rectangle(0.0f, 0.0f, 0.0f, 0.0f);
    }

    // A pane's area in its window's pixels (a region is given in them too): all of the window by
    // default. The GUI lays out to it and draws into the swapchain at the same size, so a scaled
    // display (more pixels than window units) is filled, not drawn into a corner.
    private static Rectangle AreaOf(RenderWindow window, Rectangle region)
    {
        if ((region.Width > 0.0f) && (region.Height > 0.0f))
        {
            return region;
        }

        return new Rectangle(
            0.0f, 0.0f, window.Window.PixelWidth, window.Window.PixelHeight);
    }

    // How many of the window's pixels a window unit holds, across and down (1 on an unscaled
    // display).
    private static Float2 PixelsPerUnit(Diligent.Shell.IWindow window)
    {
        float w = window.Width;
        float h = window.Height;
        return new Float2(
            (w > 0.0f) ? (window.PixelWidth / w) : 1.0f,
            (h > 0.0f) ? (window.PixelHeight / h) : 1.0f);
    }

    // A pane's area in window units, where the pointer arrives.
    private static Rectangle InWindowUnits(RenderWindow window, Rectangle area)
    {
        Float2 ratio = PixelsPerUnit(window.Window);
        return new Rectangle(
            area.X / ratio.X, area.Y / ratio.Y, area.Width / ratio.X, area.Height / ratio.Y);
    }

    private GuiWindowData? Find(RenderWindow window)
    {
        foreach (Attached attached in m_attached)
        {
            if (ReferenceEquals(attached.Window, window))
            {
                return attached.Data;
            }
        }

        return null;
    }

    private Attached? FindById(uint id)
    {
        if (id == 0)
        {
            return null;
        }

        foreach (Attached attached in m_attached)
        {
            if (attached.Window.Window.Id == id)
            {
                return attached;
            }
        }

        return null;
    }

    private GuiWindowData.Pane? FindPane(SceneRoot root)
    {
        foreach (Attached attached in m_attached)
        {
            foreach (GuiWindowData.Pane pane in attached.Data.Panes)
            {
                if (ReferenceEquals(pane.Root, root))
                {
                    return pane;
                }
            }
        }

        return null;
    }

    private GuiWindowData? FindData(SceneRoot root)
    {
        foreach (Attached attached in m_attached)
        {
            foreach (GuiWindowData.Pane pane in attached.Data.Panes)
            {
                if (ReferenceEquals(pane.Root, root))
                {
                    return attached.Data;
                }
            }
        }

        return null;
    }

    // The pane on top of `attached`'s window under `screen`, if the point is in the window and it
    // is not minimised.
    private static SceneRoot? UnderPoint(Attached attached, Float2 screen, out Float2 local)
    {
        local = new Float2(0.0f, 0.0f);
        Diligent.Shell.IWindow window = attached.Window.Window;

        // The screen is in window units; the panes are in the window's pixels.
        Float2 ratio = PixelsPerUnit(window);
        Float2 at = new Float2(
            (screen.X - window.X) * ratio.X, (screen.Y - window.Y) * ratio.Y);
        if ((at.X < 0.0f) || (at.Y < 0.0f) || (at.X >= window.PixelWidth)
            || (at.Y >= window.PixelHeight) || window.IsMinimized)
        {
            return null;
        }

        // The pane drawn last is on top.
        for (int i = attached.Data.Panes.Count; i > 0; i--)
        {
            GuiWindowData.Pane pane = attached.Data.Panes[i - 1];
            Rectangle area = AreaOf(attached.Window, pane.Region);
            if ((at.X >= area.X) && (at.Y >= area.Y) && (at.X < area.X + area.Width)
                && (at.Y < area.Y + area.Height))
            {
                local = new Float2(at.X - area.X, at.Y - area.Y);
                return pane.Root;
            }
        }

        return null;
    }

    // A window's multisampled targets at `width` x `height`, the caller's; null when the device
    // takes none.
    private VGPassTargets? MakeTargets(TextureFormat format, uint width, uint height)
    {
        VGPassTargets targets = new VGPassTargets();
        targets.Configure(m_device.Raw!);
        if (!targets.Create(format, width, height))
        {
            targets.Dispose();
            return null;
        }

        return targets;
    }

    private void Forget(GuiWindowData.Pane pane)
    {
        if (pane.Surface != null)
        {
            m_router.RemoveSurface(pane.Surface);
        }

        // The window may close after this.
        pane.Bridge?.SetTextInputTarget(null);
    }

    // A window leaves: its panes' roots are let go now (the trees may hold widgets showing models
    // their application frees next), its renderer forgets the bakes, and its hosted contents let
    // it go; the GPU half of the payload stays with the RenderWindow until the GPU is done with
    // it.
    private void Forget(Attached attached)
    {
        foreach (GuiWindowData.Pane pane in attached.Data.Panes)
        {
            Forget(pane);
        }

        attached.Data.PaneList.Clear();

        // Their window goes: they let its renderer go.
        for (int i = 0; i < m_contents.Count; i++)
        {
            if (ReferenceEquals(m_contents[i].Window, attached.Window))
            {
                Hosted hosted = m_contents[i];
                Unbind(ref hosted);
                m_contents[i] = hosted;
            }
        }

        Baker?.RemoveTarget(attached.Data.Renderer);
    }
}
