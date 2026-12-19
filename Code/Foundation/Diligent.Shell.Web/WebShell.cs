using System;
using System.Collections.Generic;

namespace Diligent.Shell.Web;

/// An IShell backed by a single HTML canvas, the browser counterpart of the SDL3 backend.
///
/// The FRAME CADENCE is not here. A browser cannot be blocked, so the loop lives in
/// Diligent.Runtime.Web, which hands it to requestAnimationFrame; this only pumps when asked,
/// exactly as the desktop shell does.
///
/// IDisposable where the Beef had a destructor: the window owns unmanaged memory for its selector
/// and the input manager owns a GCHandle, and neither belongs to a finalizer running on a thread
/// nobody chose.
public sealed class WebShell : IShell, IDisposable
{
    private readonly WebWindowManager m_windows;
    private readonly WebInputManager m_input = new WebInputManager();
    private readonly WebDialogService m_dialogs = new WebDialogService();

    private bool m_running = true;
    private string m_clipboard = string.Empty;
    private Func<bool>? m_closeHandler;

    /// The selector defaults to Emscripten's canonical canvas. An app that puts its canvas
    /// somewhere else constructs with its own.
    public WebShell(string selector = "#canvas", WindowSettings settings = default)
    {
        m_windows = new WebWindowManager(selector, settings);

        if (m_windows.MainWindow != null)
        {
            unsafe
            {
                m_input.RegisterCallbacks(m_windows.Canvas.SelectorUtf8,
                    m_windows.Canvas.Id);
            }

            m_input.SetTextWindow(m_windows.MainWindow);
        }
    }

    public IWindowManager WindowManager => m_windows;

    public IWindow? MainWindow => m_windows.MainWindow;

    public IInputManager Input => m_input;

    public IDialogService Dialogs => m_dialogs;

    public bool IsRunning
    {
        get
        {
            IWindow? main = m_windows.MainWindow;
            return m_running && (main != null) && main.IsOpen;
        }
    }

    /// A browser tab never puts the app in the background: a hidden tab stops its frames itself.
    public bool InBackground => false;

    public bool HasClipboardText => m_clipboard.Length != 0;

    /// Rolls the input frame and drains the browser's queue, then polls the canvas size. The
    /// order matters: input first, so a frame's edges are computed before anything reads them.
    public void ProcessEvents()
    {
        m_input.Update();
        m_windows.Pump();
    }

    public void RequestExit() => m_running = false;

    /// Never kept: nothing calls them, and the collector owns them here where the Beef took
    /// ownership and deleted them.
    public void SetBackgroundHandlers(Action? onEnterBackground, Action? onEnterForeground)
    {
    }

    /// Replaces any previous one. The collector owns it, so nothing is deleted.
    public void SetMainWindowCloseHandler(Func<bool>? handler) => m_closeHandler = handler;

    /// Asked before the main window closes. Nothing in a browser requests that close today,
    /// since a tab closing gives no chance to refuse, but the handler is kept so an app can drive
    /// its own exit through RequestExit on the same path the desktop uses.
    public bool RequestMainWindowClose() => m_closeHandler?.Invoke() ?? true;

    /// Drag and drop onto a canvas is a DOM listener this shell does not register yet.
    public void DrainDroppedFiles(List<DroppedFile> outFiles)
    {
    }

    /// An in memory clipboard.
    ///
    /// The real one is navigator.clipboard, which is asynchronous and permission gated, so it
    /// cannot answer a synchronous Get at all. This round trips within the page, which is what a
    /// cut, copy and paste inside the app needs; crossing into another tab does not work.
    public void SetClipboardText(string text) => m_clipboard = text ?? string.Empty;

    public string GetClipboardText() => m_clipboard;

    public void Dispose()
    {
        m_input.Dispose();
        m_windows.Dispose();
    }
}
