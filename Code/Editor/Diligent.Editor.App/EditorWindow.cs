using System;
using System.Globalization;
using System.Text;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.Editor.Look;
using Diligent.Fonts.TrueType;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Profiling.GUI;
using Diligent.RHI;
using Diligent.Runtime.Client;
using Diligent.VFS;

namespace Diligent.Editor.App;

// EditorWindow: the editor's GUI on its main window, standing on an EditorLookHost (the GUI host,
// the fonts, the editor's own files and its sheet with the user's look and theme overrides): the
// frame read from Data/Editor/Shell.xml, with its status bar (EditorStatusBar) and the toast host
// over its dock, and a screen shown in place of the frame.

public sealed class EditorWindow : IDisposable
{
    /// The frame's markup, under the data root.
    public const string FramePath = "Editor/Shell.xml";

    /// The look host's (EditorLookHost), named here for the window's callers.
    public const string EditorFolder = EditorLookHost.EditorFolder;

    public const string SheetPath = EditorLookHost.SheetPath;

    public const string ThemeFolder = EditorLookHost.ThemeFolder;

    public const string ThemeOverridesPath = EditorLookHost.ThemeOverridesPath;

    private readonly EditorLookHost m_look = new EditorLookHost();

    private Node? m_frame;

    private ToastHost? m_toasts;

    /// Over the window in place of the frame while shown (the project manager).
    private Node? m_screen;

    /// Over the frame's items.
    private EditorStatusBar? m_status;

    /// The look in effect. The window's.
    public EditorLook Look => m_look.Look;

    public bool IsOpen => m_frame != null;

    /// The window's, as are the rest; null while closed.
    public GuiHost? Host => IsOpen ? m_look.Host : null;

    public SceneRoot? Root => IsOpen ? m_look.Root : null;

    public EditorResources? Resources => IsOpen ? m_look.Resources : null;

    public TrueTypeFontService? Fonts => IsOpen ? m_look.Fonts : null;

    /// The status bar: its message, the job running, the agent; null with no interface. The
    /// window's.
    public EditorStatusBar? StatusBar => m_status;

    /// A screen shows in place of the frame.
    public bool ShowsScreen => m_screen != null;

    /// The keys the satellite libraries' widgets need, which a host binds once for its GUI (as it
    /// adds their sheets): the code editor's Return, Backspace, arrows and the rest are bound in
    /// its own key context, so without these a script page took typing and nothing else.
    public static void BindEditorWidgetKeys(Keymap keymap) => Coding.BindCodeEditorKeys(keymap);

    /// How every editor window presents (EditorLookHost.WindowDesc).
    public static RenderWindowDesc EditorRenderWindowDesc(PresentMode mode = PresentMode.Fifo) =>
        EditorLookHost.WindowDesc(mode);

    public static int PresentWindowsIn(ReadOnlySpan<RenderWindow?> windows, PresentMode mode) =>
        EditorLookHost.PresentWindowsIn(windows, mode);

    /// Posts a notice on `toasts` as ShowToast does: keyed by its message, so a repeat counts on
    /// the one shown rather than stacking another.
    public static ulong PostNotice(ToastHost toasts, NoticeKind kind, string message,
        string actionText = "", System.Action? action = null)
    {
        ArgumentNullException.ThrowIfNull(toasts);
        ToastRequest request = new ToastRequest();
        MakeToast(kind, message, actionText, request);
        return (action == null)
            ? toasts.Post(request)
            : toasts.Post(request, pressed => action());
    }

    /// The toast a notice shows, into `outRequest`: its severity, the message as its title and its
    /// key; an error until closed, the rest five seconds; with an action's text, a button and no
    /// time out.
    public static void MakeToast(NoticeKind kind, string message, string actionText,
        ToastRequest outRequest)
    {
        ArgumentNullException.ThrowIfNull(outRequest);
        outRequest.Severity = kind switch
        {
            NoticeKind.Success => ToastSeverity.Success,
            NoticeKind.Warning => ToastSeverity.Warning,
            NoticeKind.Error => ToastSeverity.Error,
            _ => ToastSeverity.Info,
        };
        outRequest.Title = message;
        outRequest.Key = message;
        outRequest.Duration = (kind == NoticeKind.Error) ? 0.0f : 5.0f;
        if (!string.IsNullOrEmpty(actionText))
        {
            outRequest.AddAction("action", actionText, string.Empty);

            // Until closed: its button is there to be used.
            outRequest.Duration = 0.0f;
        }
    }

    /// Where the toasts stack in `frame`: over its dock (`frame-dock`), at its bottom right, so
    /// they sit above the status bar; the frame itself when it has no dock.
    public static Node ToastsInto(Node frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        Node? dock = frame.FindElement("frame-dock");
        return dock ?? frame;
    }

    /// The sheet `look` makes from the editor's files (EditorLookHost.SheetFor).
    public static void SheetFor(ResourceProvider resources, EditorLook look,
        StringBuilder outSheet) => EditorLookHost.SheetFor(resources, look, outSheet);

    public static void SheetFor(ResourceProvider resources, EditorLook look,
        ResourceProvider? theme, StringBuilder outSheet) =>
        EditorLookHost.SheetFor(resources, look, theme, outSheet);

    /// Opens the GUI on the host's main window over the data root: the look host with the editor's
    /// satellite libraries (the toolkit, the code editor, the profiler views and the dock), then the
    /// frame. `look` is copied. False (logged, and nothing kept) when the window, the device, the
    /// shaders or the frame are missing; the editor then runs with no interface. `data` is the data
    /// mount (the plugins' Data/ laid over the data root), BORROWED: the caller keeps it while the
    /// window is open; `dataRoot` is the folder, for the fonts the sheets name.
    public bool Open(IApplicationHost host, IFileSystem data, string dataRoot, EditorLook look,
        string themeFolder = "")
    {
        // Opened again: the last GUI goes first.
        Close();
        Toolkit.RegisterToolkitElements();
        Coding.RegisterCodeElements();
        ProfilerViews.RegisterProfilerElements();
        string satellites = string.Create(CultureInfo.InvariantCulture,
            $"{Docking.DockingSheetCSS()}\n{Toolkit.ToolkitSheetCSS()}\n{Coding.CodeSheetCSS()}\n{ProfilerViews.ProfilerSheetCSS()}");
        if (!m_look.Open(host, data, dataRoot, look, satellites, themeFolder))
        {
            return false;
        }

        BindEditorWidgetKeys(m_look.Host!.Context.Keymap);
        Node? frame = m_look.LoadMarkup(FramePath);
        if (frame == null)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: the editor's frame ({FramePath}) did not load");
            Close();
            return false;
        }

        m_frame = frame;
        m_look.Root!.AddChild(m_frame);
        m_status = new EditorStatusBar(m_frame);
        m_toasts = new ToastHost();
        ToastsInto(m_frame).AddChild(m_toasts);
        m_look.Attach();
        return true;
    }

    /// The look (copied), applied at once (EditorLookHost.SetLook).
    public void SetLook(EditorLook look) => m_look.SetLook(look);

    /// A file's text by its path under the data root (a code language's), appended; false when it
    /// is not there.
    public bool LoadText(string path, StringBuilder outText) => m_look.LoadText(path, outText);

    /// A page's or a panel's markup by its path under the data root (Editor/...), or null (logged)
    /// when it does not load.
    public Node? LoadMarkup(string path) => IsOpen ? m_look.LoadMarkup(path) : LogNoMarkup(path);

    /// A toast over the dock, its severity the notice's; the same message again counts on the one
    /// shown. An error stays until it is dismissed, and so does one with an action (Open Folder on
    /// an export), its button running `action`; the rest go after five seconds.
    public void ShowToast(NoticeKind kind, string message, string actionText = "",
        System.Action? action = null)
    {
        if (m_toasts == null)
        {
            return;
        }

        _ = PostNotice(m_toasts, kind, message, actionText, action);
    }

    /// The status bar's message.
    public void SetStatus(string message) => m_status?.SetMessage(message);

    /// A screen over the whole window in place of the frame (the project manager); null puts the
    /// frame back. Nothing with no interface.
    public void ShowScreen(Node? screen)
    {
        if ((m_look.Root == null) || (m_frame == null))
        {
            return;
        }

        m_screen?.RemoveFromParent();
        m_screen = screen;
        m_frame.Displayed = m_screen == null;
        if (m_screen != null)
        {
            m_look.Root.AddChild(m_screen);
        }
    }

    /// A frame's node by its id (the dock's host, the status bar's items); null when none is. The
    /// tree's.
    public Node? FindById(string id) => m_frame?.FindElement(id);

    /// One frame: the editor's files swept for changes (about once a second), then the GUI.
    public void Update(float deltaTime)
    {
        if (IsOpen)
        {
            m_look.Update(deltaTime);
        }
    }

    /// Lays out what the pages changed after Update, before the draw (see GuiHost.LayOutChanges).
    public void LayOutChanges() => m_look.LayOutChanges();

    /// Draws the GUI into `frame`'s window (the main window and any float's).
    public void Render(ref FrameContext frame) => m_look.Render(ref frame);

    /// Takes the GUI down, before the device goes (EditorLookHost.Close).
    public void Close()
    {
        m_screen = null;
        m_toasts = null;
        m_status = null;
        m_frame = null;
        m_look.Close();
    }

    public void Dispose() => Close();

    private static Node? LogNoMarkup(string path)
    {
        GlobalLogger.Log(LogLevel.Error, $"Editor: markup '{path}' is not there");
        return null;
    }
}
