using System;
using Diligent.Engine.GUI;
using Diligent.Profiling;
using Diligent.Profiling.GUI;

namespace Diligent.Engine.DefaultApp;

/// An application's profiler overlay, on the GUI.
///
/// Whether an app has one, and what turns it on, is the app's to decide; the GUI only gives it a
/// place to draw, its overlay layer (GuiSubsystem.PushOverlay), above every screen and run, where a
/// tree that takes no pointer leaves the game playable under it. DefaultApplication owns one (F3,
/// --profile-overlay, the web page's ?profile-overlay); another app can own its own.
public sealed class ProfilerOverlayHost : IDisposable
{
    /// BORROWED: the store it shows and arms while shown (a test's own, or the process's).
    private readonly Profiler? m_profiler;

    /// BORROWED, while shown.
    private GuiSubsystem? m_gui;

    private LiveProfileSource? m_source;
    private ProfileFocus? m_focus;
    private ProfilerOverlay? m_overlay;

    public ProfilerOverlayHost(Profiler? profiler) => m_profiler = profiler;

    public bool Shown => m_gui != null;

    /// The overlay once it has been shown (tests, an app placing it in another corner).
    public ProfilerOverlay? Overlay => m_overlay;

    /// Shows it on `gui`'s overlay layer and arms the profiler (counted: a capture or the editor's
    /// profiler keeps its own arm). Nothing with no profiler.
    ///
    /// The Beef compiled this body out of a ShippingRelease build with `#if !SHIPPING`. Here the
    /// method stays and does nothing without a profiler, which is what a shipping build has.
    public void Show(GuiSubsystem? gui)
    {
        if ((m_gui != null) || (m_profiler == null) || (gui == null))
        {
            return;
        }

        if (m_overlay == null)
        {
            m_source = new LiveProfileSource(m_profiler);
            m_focus = new ProfileFocus();
            m_overlay = new ProfilerOverlay
            {
                Focus = m_focus,
            };
            m_focus.SetSource(m_source);
        }

        gui.PushOverlay(m_overlay);
        m_profiler.Arm();
        m_gui = gui;
        m_overlay.Refresh();
    }

    /// Takes it down and lets the profiler go. Before the GUI it shows on shuts down.
    public void Hide()
    {
        if (m_gui == null)
        {
            return;
        }

        m_gui.RemoveOverlay(m_overlay);
        m_profiler!.Disarm();
        m_gui = null;
    }

    public void Toggle(GuiSubsystem? gui)
    {
        if (Shown)
        {
            Hide();
        }
        else
        {
            Show(gui);
        }
    }

    /// Taken down and let go, which the app does with the GUI it drew on still alive: its widgets
    /// hold that GUI's element tables.
    ///
    /// The Beef's destructor did this, and hid the overlay first for the same reason.
    public void Dispose()
    {
        Hide();
        m_focus?.SetSource(null);
        m_overlay?.Dispose();
        m_overlay = null;
        m_focus = null;
        m_source = null;
    }

    /// Each frame, before the GUI draws: the overlay reads the frames that ended since.
    public void Refresh()
    {
        if (m_gui != null)
        {
            m_overlay!.Refresh();
        }
    }
}
