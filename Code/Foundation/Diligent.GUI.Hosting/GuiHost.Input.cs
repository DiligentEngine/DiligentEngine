namespace Diligent.GUI;

using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Graphics;

// Where the frame's input goes: the window events told by root, the pointer to the window under it
// (or the one a press began in), keys and the gamepad to the focused window's pane, the files the
// OS dropped to the window they landed on, and the hosted contents bound and placed over their
// nodes.
public sealed partial class GuiHost
{
    /// Gives the hosted contents this frame's pointer, over the places they were given last.
    /// Update and LayOutChanges route again after they place the contents; an application whose
    /// hosted content reads its input before them (the editor's runs, ticked before its GUI)
    /// calls this first, or that content reads the pointer a frame late while the frame's steps
    /// are current.
    public void RouteContentInput() => m_contentRouter.Update();

    // Each content bound to the window its node is in (again when that changes), and placed over
    // its node; then their router, so the application reads what it gates this frame. A content
    // whose node is not shown (a page behind another tab) leaves the router until it is: it keeps
    // the place it had, the shown one's, and the router's last match would give it the pointer
    // meant for what is in front.
    private void PlaceContents()
    {
        for (int i = 0; i < m_contents.Count; i++)
        {
            Hosted hosted = m_contents[i];
            Node? node = hosted.Content.HostedNode;
            SceneRoot? root = node?.SceneRoot;
            RenderWindow? window = (root != null) ? WindowFor(root) : null;
            if (!ReferenceEquals(window, hosted.Window))
            {
                Unbind(ref hosted);
                if (window != null)
                {
                    hosted.Content.Bind(
                        m_device.Raw, RendererFor(window), m_shell.Input, window.Window.Id);
                    hosted.Window = window;
                }
            }

            if (window == null)
            {
                m_contents[i] = hosted;
                continue;
            }

            bool shown = node!.IsTreeVisible;
            Route(ref hosted, shown);
            m_contents[i] = hosted;
            if (!shown)
            {
                // Its targets kept for when it shows again.
                continue;
            }

            Rectangle pane = PaneArea(root!);

            // The root's device pixels.
            Rect bounds = node.ScreenBounds;
            Rectangle pixels = new Rectangle(
                pane.X + bounds.X, pane.Y + bounds.Y, bounds.Width, bounds.Height);
            hosted.Content.Place(
                pixels,
                InWindowUnits(window, pixels),
                new Float2(window.Window.Width, window.Window.Height));
        }

        m_contentRouter.Update();
    }

    // Its surface in the content router (`on`) or out of it.
    private void Route(ref Hosted hosted, bool on)
    {
        Diligent.Shell.InputSurface? surface = hosted.Content.HostedSurface;
        if ((surface == null) || (hosted.Routed == on))
        {
            return;
        }

        if (on)
        {
            m_contentRouter.AddSurface(surface);
        }
        else
        {
            m_contentRouter.RemoveSurface(surface);
        }

        hosted.Routed = on;
    }

    private void Unbind(ref Hosted hosted)
    {
        if (hosted.Window == null)
        {
            return;
        }

        Route(ref hosted, false);
        hosted.Content.Bind(m_device.Raw, null, m_shell.Input, 0);
        hosted.Window = null;
    }

    // What happened to the windows it serves since the last pump: the focus order kept (where
    // windows overlap, the one focused last is on top), and each told by its root.
    private void ReportWindowEvents()
    {
        Diligent.Shell.IWindowManager? windows = m_shell.WindowManager;
        if (windows == null)
        {
            return;
        }

        // A copy: a listener may open or close windows, and the manager's list with them.
        List<Diligent.Shell.WindowEvent> events = [..windows.Events];
        foreach (Diligent.Shell.WindowEvent happened in events)
        {
            Attached? attached = FindById(happened.WindowId);
            if (!attached.HasValue || (attached.Value.Data.Panes.Count == 0))
            {
                continue;
            }

            if (happened.Type == Diligent.Shell.WindowEventType.FocusGained)
            {
                for (int f = 0; f < m_focusOrder.Count; f++)
                {
                    if (m_focusOrder[f] == happened.WindowId)
                    {
                        m_focusOrder.RemoveAt(f);
                        break;
                    }
                }

                m_focusOrder.Insert(0, happened.WindowId);
            }

            // WHERE THE BEEF HELD THE ROOT over the call, because a listener may close its window,
            // the local holds it here.
            SceneRoot root = attached.Value.Data.Panes[0].Root!;
            bool wasTelling = m_tellingListeners;
            m_tellingListeners = true;

            // By place: one added meanwhile is told too.
            for (int l = 0; l < m_windowListeners.Count; l++)
            {
                if (!m_windowListeners[l].Removed)
                {
                    m_windowListeners[l].Listener(root, happened);
                }
            }

            m_tellingListeners = wasTelling;
            if (!m_tellingListeners)
            {
                for (int l = 0; l < m_windowListeners.Count;)
                {
                    if (m_windowListeners[l].Removed)
                    {
                        m_windowListeners.RemoveAt(l);
                    }
                    else
                    {
                        l++;
                    }
                }
            }
        }
    }

    private void RouteInput()
    {
        Diligent.Shell.IInputManager? input = m_shell.Input;
        if ((input == null) || (m_attached.Count == 0))
        {
            return;
        }

        // The pointer: the window a press began in while any button is held, and on the frame they
        // are let go (wherever the pointer is then: outside every window, over another), else the
        // one under it.
        bool held = false;
        Diligent.Shell.IMouse? mouse = input.Mouse;
        if (mouse != null)
        {
            held = mouse.IsButtonDown(Diligent.Shell.MouseButton.Left)
                || mouse.IsButtonDown(Diligent.Shell.MouseButton.Middle)
                || mouse.IsButtonDown(Diligent.Shell.MouseButton.Right);

            // Its events keep coming past the window's edge.
            mouse.SetGlobalCapture(held);
        }

        Attached? pointer = FindById(m_pressWindow);
        pointer ??= FindById(input.HoverWindow);
        if (!pointer.HasValue && (m_attached.Count == 1))
        {
            pointer = m_attached[0];
        }

        if (pointer.HasValue)
        {
            RenderWindow window = pointer.Value.Window;
            Float2 size = new Float2(window.Window.Width, window.Window.Height);
            foreach (GuiWindowData.Pane pane in pointer.Value.Data.Panes)
            {
                // The pointer arrives in window units; the pane lays out in pixels, so the surface
                // maps the one to the other.
                Rectangle area = AreaOf(window, pane.Region);
                pane.Surface!.SetRegion(InWindowUnits(window, area));

                // Places fingers.
                pane.Surface.SetWindowSize(size);
                pane.Surface.SetContentSize(new Float2(area.Width, area.Height));
                if ((m_pointerFilter == null) || !m_pointerFilter(pane.Root!, pane.Surface))
                {
                    pane.Bridge!.PumpFromSurface(pane.Surface);
                }
            }

            if (held && (m_pressWindow == 0))
            {
                m_pressWindow = window.Window.Id;
            }
        }

        if (!held)
        {
            // Its release was routed above.
            m_pressWindow = 0;
        }

        // Keys, text and the gamepad: the focused window's pane clicked last, else its first.
        Attached? focused = FindById(input.FocusedWindow);
        focused ??= m_attached[0];
        IReadOnlyList<GuiWindowData.Pane> panes = focused.Value.Data.Panes;
        GuiWindowData.Pane? keys = (panes.Count == 0) ? null : panes[0];
        for (int i = 1; i < panes.Count; i++)
        {
            if (panes[i].Surface!.Focused)
            {
                keys = panes[i];
            }
        }

        if (keys != null)
        {
            foreach (Diligent.Shell.InputEvent happened in input.Events)
            {
                switch (happened.Kind)
                {
                    case Diligent.Shell.InputEventKind.KeyDown:
                    case Diligent.Shell.InputEventKind.KeyUp:
                    case Diligent.Shell.InputEventKind.TextInput:
                    case Diligent.Shell.InputEventKind.GamepadButtonDown:
                    case Diligent.Shell.InputEventKind.GamepadButtonUp:
                    case Diligent.Shell.InputEventKind.GamepadAxis:
                        _ = keys.Bridge!.Dispatch(happened);
                        break;

                    default:
                        break;
                }
            }
        }

        // Files the OS dropped: the window they landed on (its root). Drained, they are the
        // host's.
        List<Diligent.Shell.DroppedFile> drops = [];
        m_shell.DrainDroppedFiles(drops);
        if (m_dropObserver != null)
        {
            foreach (Diligent.Shell.DroppedFile drop in drops)
            {
                m_dropObserver(drop);
            }
        }

        if (drops.Count != 0)
        {
            foreach (Attached attached in m_attached)
            {
                if (attached.Data.Panes.Count != 0)
                {
                    _ = attached.Data.Panes[0].Bridge!.DispatchFileDrops(
                        drops, attached.Window.Window.Id);
                }
            }
        }
    }
}
