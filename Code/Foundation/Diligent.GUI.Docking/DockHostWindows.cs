using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Graphics;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// DockHostWindows: a DockArea's floats as OS windows, on the GUI's host. Each floating surface's
// content goes in a root of the host's GUI, in a window the host opens for it (through the
// application's opener), with the platform's own frame (the user's ruling): the system moves,
// sizes and snaps it. Where the shell's windows hold the places given them, a window opens at its
// surface's bounds and is placed again when the layout moves it; where they do not (Wayland), it
// opens of its size where the system puts it. What the user does to a window comes back to the
// area: moved or resized, its bounds (on screen); its close button, its panels closed as their
// policies say.
public sealed class DockHostWindows : IDockWindows, IDisposable
{
    private readonly List<Shown> m_windows = [];

    // Both borrowed: they outlive it.
    private readonly GuiHost m_host;
    private readonly DockArea m_area;
    private readonly uint m_listener;

    private System.Action<SceneRoot>? m_onRootMade;
    private bool m_disposed;

    /// The floats of `area` in windows `host` opens; both outlive it. Give it to the area with
    /// DockArea.SetWindows, and take it back (SetWindows(null)) before it goes.
    public DockHostWindows(GuiHost host, DockArea area)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(area);

        m_host = host;
        m_area = area;
        m_listener = host.AddWindowEventListener(Heard);
    }

    /// Whether it opens windows at all (an opener, and a shell that opens more than one): an
    /// application gives the area its floats as windows only then.
    public bool CanOpen => m_host.CanOpenWindows;

    /// Told of each window's root as it is made, before its window opens: an application styles it
    /// as the page the area is on (a sheet scoped to that page reaches no other root).
    public void SetOnRootMade(System.Action<SceneRoot>? made) => m_onRootMade = made;

    /// The root a floating surface's window shows (its own); null when it shows none.
    public SceneRoot? RootOf(DockSurfaceId surface)
    {
        foreach (Shown shown in m_windows)
        {
            if (shown.Surface == surface)
            {
                return shown.Root;
            }
        }

        return null;
    }

    public bool Open(DockSurfaceId surface, Node content, Rectangle bounds, string title)
    {
        SceneRoot root = new SceneRoot(m_host.Context);
        root.AddChild(content);
        m_onRootMade?.Invoke(root);

        // WindowSettings.Create, not a new one: a defaulted struct is the zero here, where the
        // Beef's `.()` ran its field initializers.
        Diligent.Shell.WindowSettings settings = Diligent.Shell.WindowSettings.Create();
        settings.Title = title;
        settings.Width = (uint)CoreMath.Max(1.0f, bounds.Width);
        settings.Height = (uint)CoreMath.Max(1.0f, bounds.Height);
        settings.Positioned = m_host.PlacesWindows;
        settings.X = (int)bounds.X;
        settings.Y = (int)bounds.Y;
        settings.Resizable = true;
        if (m_host.OpenWindow(root, settings) == null)
        {
            // Its content goes back to the area.
            root.RemoveAllChildren();
            root.Dispose();
            return false;
        }

        m_windows.Add(new Shown
        {
            Surface = surface,
            Root = root,
        });

        return true;
    }

    public void Close(DockSurfaceId surface)
    {
        for (int i = 0; i < m_windows.Count; i++)
        {
            if (m_windows[i].Surface != surface)
            {
                continue;
            }

            Shown shown = m_windows[i];
            m_windows.RemoveAt(i);
            m_host.CloseWindow(shown.Root!);

            // The content may show again (in the area).
            shown.Root!.RemoveAllChildren();
            return;
        }
    }

    public void Place(DockSurfaceId surface, Rectangle bounds)
    {
        Diligent.Shell.IWindow? window = WindowOf(surface);
        if (window == null)
        {
            return;
        }

        if (m_host.PlacesWindows)
        {
            window.SetPosition((int)bounds.X, (int)bounds.Y);
        }

        window.SetSize(
            (uint)CoreMath.Max(1.0f, bounds.Width), (uint)CoreMath.Max(1.0f, bounds.Height));
    }

    public void SetTitle(DockSurfaceId surface, string title) =>
        WindowOf(surface)?.SetTitle(title);

    public void Raise(DockSurfaceId surface) => WindowOf(surface)?.Raise();

    public bool ToScreen(Node node, Float2 local, out Float2 screen)
    {
        ArgumentNullException.ThrowIfNull(node);

        screen = default;
        return (node.RootNode is SceneRoot root)
            && m_host.ToScreen(root, node.ConvertToWorldSpace(local), out screen);
    }

    /// Its windows close with it (what the Beef's destructor did).
    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;
        m_host.RemoveWindowEventListener(m_listener);
        while (m_windows.Count != 0)
        {
            Close(m_windows[^1].Surface);
        }
    }

    private Diligent.Shell.IWindow? WindowOf(DockSurfaceId surface)
    {
        SceneRoot? root = RootOf(surface);
        RenderWindow? window = (root != null) ? m_host.WindowFor(root) : null;
        return window?.Window;
    }

    // A window's event, by its root: a float's window moved or resized, or its close asked for.
    private void Heard(SceneRoot root, Diligent.Shell.WindowEvent windowEvent)
    {
        DockSurfaceId surface = Docking.NoDock;
        foreach (Shown shown in m_windows)
        {
            if (shown.Root == root)
            {
                surface = shown.Surface;
            }
        }

        if (surface == Docking.NoDock)
        {
            // Not a float's.
            return;
        }

        switch (windowEvent.Type)
        {
            case Diligent.Shell.WindowEventType.Moved:
            case Diligent.Shell.WindowEventType.Resized:
                {
                    Diligent.Shell.IWindow? window = WindowOf(surface);
                    if (window != null)
                    {
                        // Else its place is not known.
                        bool placed = m_host.PlacesWindows;
                        m_area.NoteWindowBounds(surface, new Rectangle(
                            placed ? window.X : 0.0f,
                            placed ? window.Y : 0.0f,
                            window.Width,
                            window.Height));
                    }

                    break;
                }

            case Diligent.Shell.WindowEventType.CloseRequested:

                // Its panels as their policies say; the window goes with the surface.
                m_area.CloseFloat(surface);
                break;

            default:
                break;
        }
    }

    // A float's window, by its root.
    private sealed class Shown
    {
        public DockSurfaceId Surface { get; set; } = Docking.NoDock;

        public SceneRoot? Root { get; set; }
    }
}
