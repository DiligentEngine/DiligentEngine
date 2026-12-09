using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Shell.Web;

/// One canvas, one window.
///
/// The main window exists from construction and CreateWindow REFUSES: a page has a single WebGPU
/// canvas here, and multi canvas is a later concern. Refusing is better than handing back a
/// second window that nothing can draw into.
///
/// Pump re-polls the canvas size each frame and emits Resized when it moved, because the browser
/// has no OS resize queue for the runner to drain.
internal sealed class WebWindowManager : IWindowManager, IDisposable
{
    private const uint MainWindowId = 1;

    /// Borrowed, so Windows can hand back a span of the interface type.
    private readonly List<IWindow> m_live = [];

    private readonly List<WindowEvent> m_events = [];

    private readonly WebWindow m_window;

    public WebWindowManager(string selector, WindowSettings settings)
    {
        m_window = new WebWindow(MainWindowId, selector, settings);
        m_live.Add(m_window);
    }

    public ReadOnlySpan<IWindow> Windows => System.Runtime.InteropServices.
        CollectionsMarshal.AsSpan(m_live);

    public IWindow? MainWindow => m_window.IsOpen ? m_window : null;

    public ReadOnlySpan<WindowEvent> Events => System.Runtime.InteropServices.
        CollectionsMarshal.AsSpan(m_events);

    /// One canvas, which opens no other window: no screens to place one on.
    public ReadOnlySpan<Screen> Screens => default;

    /// The page's one canvas, which it neither places nor gets a second of.
    public WindowCapabilities Capabilities => new WindowCapabilities(false, false);

    /// The canvas itself, for the shell and the input manager.
    public WebWindow Canvas => m_window;

    public Result<IWindow> CreateWindow(WindowSettings settings) =>
        Result<IWindow>.Fail(ErrorCode.NotSupported);

    public void DestroyWindow(IWindow window)
    {
        if (ReferenceEquals(window, m_window))
        {
            m_window.Close();
        }
    }

    public IWindow? GetWindow(uint id) => (id == MainWindowId) ? m_window : null;

    /// Nothing is deferred: the one window lives as long as the manager.
    public void FlushDestroyed()
    {
    }

    /// Rebuilds this frame's events from a size poll. Called by the shell's ProcessEvents.
    public void Pump()
    {
        m_events.Clear();
        if (!m_window.QuerySize())
        {
            return;
        }

        m_events.Add(new WindowEvent
        {
            Type = WindowEventType.Resized,
            WindowId = MainWindowId,
            Width = m_window.Width,
            Height = m_window.Height,
        });
    }

    public void Dispose() => m_window.Dispose();
}
