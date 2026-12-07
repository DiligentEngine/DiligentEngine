using System;
using System.Collections.Generic;

namespace Diligent.Shell.Null;

/// A shell with no operating system behind it, for tests, tools and headless servers.
///
/// Also the reference for what a real backend must provide: everything here behaves, it simply has
/// nothing underneath. Where a backend would pump the OS, this does nothing and leaves the run
/// state to RequestExit and to the main window closing.
public sealed class NullShell : IShell
{
    private readonly NullWindowManager m_windows;
    private readonly NullInputManager m_input = new NullInputManager();
    private readonly NullDialogService m_dialogs = new NullDialogService();
    private bool m_running = true;
    private string m_clipboard = string.Empty;
    private Func<bool>? m_closeHandler;
    private bool m_inBackground;
    private Action? m_onEnterBackground;
    private Action? m_onEnterForeground;

    /// Null settings means the shell's own defaults, which is what the Beef's `.()` default
    /// argument gave. `default` would NOT: a C# struct runs its field initialisers only for `new`,
    /// so a defaulted WindowSettings is zeroed, with no title and no size. WindowSettings.Create
    /// is where those defaults live.
    public NullShell(WindowSettings? settings = null) =>
        m_windows = new NullWindowManager(settings ?? WindowSettings.Create());

    public IWindowManager WindowManager => m_windows;

    public IWindow? MainWindow => m_windows.MainWindow;

    public IInputManager Input => m_input;

    public IDialogService Dialogs => m_dialogs;

    /// Running until an exit is requested or the main window goes.
    ///
    /// The main window closing ends the run even though no OS said so, because that is what a real
    /// backend does and a headless test of the shutdown path has to see the same thing.
    public bool IsRunning
    {
        get
        {
            IWindow? main = m_windows.MainWindow;
            return m_running && (main != null) && main.IsOpen;
        }
    }

    public bool InBackground => m_inBackground;

    public bool HasClipboardText => m_clipboard.Length != 0;

    /// Nothing to pump.
    public void ProcessEvents()
    {
    }

    public void RequestExit() => m_running = false;

    public void SetBackgroundHandlers(Action? onEnterBackground, Action? onEnterForeground)
    {
        m_onEnterBackground = onEnterBackground;
        m_onEnterForeground = onEnterForeground;
    }

    /// A test takes the app out of view, as a phone's platform does.
    public void EnterBackground()
    {
        m_inBackground = true;
        m_onEnterBackground?.Invoke();
    }

    /// And gives it back.
    public void EnterForeground()
    {
        m_inBackground = false;
        m_onEnterForeground?.Invoke();
    }

    /// Replaces any previous handler. The Beef TOOK OWNERSHIP and deleted the old one; the
    /// collector does that here.
    public void SetMainWindowCloseHandler(Func<bool>? handler) => m_closeHandler = handler;

    /// Asks the installed handler whether the main window may close. No handler means yes, which
    /// is the behaviour of a host with nothing to ask about.
    public bool RequestMainWindowClose() => (m_closeHandler == null) || m_closeHandler();

    /// Nothing is ever dropped on a window that does not exist.
    public void DrainDroppedFiles(List<DroppedFile> outFiles)
    {
    }

    /// An in memory clipboard with no OS behind it.
    ///
    /// It still round trips, so a headless test of a cut, copy and paste path works. A clipboard
    /// that silently dropped everything would make those tests pass while testing nothing.
    public void SetClipboardText(string text) => m_clipboard = text ?? string.Empty;

    public string GetClipboardText() => m_clipboard;
}
