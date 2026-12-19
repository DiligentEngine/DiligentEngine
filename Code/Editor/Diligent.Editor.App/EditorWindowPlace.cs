using System;
using Diligent.Editor.Core;
using Diligent.Shell;

using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.App;

/// The editor's main window between runs: put where the user left it, or on a first run most of
/// the primary screen, centred and maximized; watched while the editor runs, and remembered when
/// it closes.
public sealed class EditorWindowPlace
{
    /// The window's size where no screen is known.
    public const uint FallbackWidth = 1600;

    public const uint FallbackHeight = 900;

    private WindowPlacement m_place;
    private bool m_applied;

    /// Where the window goes this run: the remembered place brought onto the screens there are, or
    /// a first run's.
    public static WindowPlacement Initial(SettingsStore store, ReadOnlySpan<Screen> screens)
    {
        ArgumentNullException.ThrowIfNull(store);
        EditorWindowSettings? saved = store.Find<EditorWindowSettings>();
        if ((saved == null) || (saved.Width == 0) || (saved.Height == 0))
        {
            return WindowPlacement.FirstRun(screens, FallbackWidth, FallbackHeight);
        }

        WindowPlacement place = new WindowPlacement
        {
            X = saved.X,
            Y = saved.Y,
            Width = saved.Width,
            Height = saved.Height,
            Positioned = saved.Positioned,
            Maximized = saved.Maximized,
        };
        if (!saved.Positioned)
        {
            // No place to bring back: the size, the maximize, and the system's choice of where.
            return place;
        }

        return WindowPlacement.OntoScreens(place, screens);
    }

    /// Puts `window` at `place` (still hidden, so it shows there): its size, its position where
    /// the application places windows (`placesWindows`), and maximized when it was.
    public void Apply(IWindow window, WindowPlacement place, bool placesWindows)
    {
        ArgumentNullException.ThrowIfNull(window);
        window.SetSize(place.Width, place.Height);
        if (place.Positioned && placesWindows)
        {
            window.SetPosition(place.X, place.Y);
        }

        if (place.Maximized)
        {
            window.Maximize();
        }

        m_place = place;
        m_place.Positioned = place.Positioned && placesWindows;
        m_applied = true;
    }

    /// Once a frame: the window's size and place while it is neither maximized nor minimized
    /// (what it returns to), and whether it is maximized while it is not minimized. Nothing before
    /// Apply: a window the editor did not place is not its to remember.
    public void Observe(IWindow? window, bool placesWindows)
    {
        if (!m_applied || (window == null) || window.IsMinimized)
        {
            return;
        }

        m_place.Maximized = window.IsMaximized;
        if (m_place.Maximized)
        {
            return;
        }

        m_place.Width = window.Width;
        m_place.Height = window.Height;
        m_place.Positioned = placesWindows;
        if (placesWindows)
        {
            m_place.X = window.X;
            m_place.Y = window.Y;
        }
    }

    /// Writes what Observe saw into `store`; false when there was nothing to write or the store
    /// already holds it.
    public bool Remember(SettingsStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (!m_applied || (m_place.Width == 0) || (m_place.Height == 0))
        {
            return false;
        }

        EditorWindowSettings section = store.Section<EditorWindowSettings>();
        if ((section.X == m_place.X) && (section.Y == m_place.Y) && (section.Width == m_place.Width)
            && (section.Height == m_place.Height) && (section.Positioned == m_place.Positioned)
            && (section.Maximized == m_place.Maximized))
        {
            return false;
        }

        section.X = m_place.X;
        section.Y = m_place.Y;
        section.Width = m_place.Width;
        section.Height = m_place.Height;
        section.Positioned = m_place.Positioned;
        section.Maximized = m_place.Maximized;
        return true;
    }
}
