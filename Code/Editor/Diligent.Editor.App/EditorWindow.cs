using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.Fonts;
using Diligent.Fonts.Bidi;
using Diligent.Fonts.HarfBuzz;
using Diligent.Fonts.TrueType;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Profiling;
using Diligent.Profiling.GUI;
using Diligent.RHI;
using Diligent.Runtime.Client;
using Diligent.VFS;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.App;

// EditorWindow: the editor's GUI on its main window. It owns the GUI host (the window's input,
// frames, renderer and picture baker), the fonts the editor's sheet names, the editor's own files
// (EditorResources) and the frame read from Data/Editor/Shell.xml, with its status bar
// (EditorStatusBar) and the toast host over its dock. Its look is the editor's sheet
// (Editor/editor.css over its tokens), the chosen density's sheet after it and a `:root` block of
// the user's inputs (the accent), then the user's theme overrides (a file in their data folder, so
// any token or rule is theirs to set), the scheme and less motion through the GUI's media; a change
// to those files on disk (the editor's development loop, or the user's overrides) applies at once.

/// An accent Preferences offers: its name and its fill.
public readonly struct EditorAccent
{
    public EditorAccent(string name, string fill)
    {
        Name = name;
        Fill = fill;
    }

    public string Name { get; }

    public string Fill { get; }
}

/// The user's appearance inputs (Preferences): the scheme, the accent, the density, less motion,
/// the UI scale and how the windows present. The defaults are the editor's. A class: Set copies
/// another.
public sealed class EditorLook
{
    /// The densities the editor's sheets give (Editor/density-&lt;name&gt;.css), in their order.
    public static readonly string[] Densities = ["compact", "default", "comfortable"];

    /// The accents Preferences offers, each a fill white text reads on (azure is the editor's).
    /// Any other #rrggbb is taken too.
    public static readonly EditorAccent[] Accents =
    [
        new EditorAccent("Azure", "#2f6fdf"),
        new EditorAccent("Violet", "#6d5bd8"),
        new EditorAccent("Teal", "#0f8a7e"),
        new EditorAccent("Magenta", "#b03d93"),
    ];

    public bool Dark = true;

    /// Azure.
    public string Accent = "#2f6fdf";

    /// compact, default or comfortable: Editor/density-&lt;name&gt;.css.
    public string Density = "compact";

    public bool ReduceMotion;

    public float UiScale = 1.0f;

    /// Vsync.
    public PresentMode PresentMode = PresentMode.Fifo;

    /// Whether `text` is a colour as #rrggbb.
    public static bool IsHexColor(string text)
    {
        if ((text == null) || (text.Length != 7) || (text[0] != '#'))
        {
            return false;
        }

        for (int i = 1; i < 7; i++)
        {
            char c = text[i];
            if (!(((c >= '0') && (c <= '9')) || ((c >= 'a') && (c <= 'f'))
                || ((c >= 'A') && (c <= 'F'))))
            {
                return false;
            }
        }

        return true;
    }

    public void Set(EditorLook other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (ReferenceEquals(other, this))
        {
            return;
        }

        Dark = other.Dark;
        Accent = other.Accent;
        Density = other.Density;
        ReduceMotion = other.ReduceMotion;
        UiScale = other.UiScale;
        PresentMode = other.PresentMode;
    }

    /// The look the user's settings ask for (null: none, the defaults); what they leave unset or
    /// name wrongly (a density with no sheet, an accent that is no colour) is the editor's default.
    public void ReadFrom(EditorUiSettings? ui)
    {
        // The defaults, then what the settings say over them.
        Set(new EditorLook());
        if (ui == null)
        {
            return;
        }

        Dark = ui.Scheme != "light";
        if (IsHexColor(ui.Accent))
        {
            Accent = ui.Accent;
        }

        foreach (string density in Densities)
        {
            if (density == ui.Density)
            {
                Density = density;
            }
        }

        ReduceMotion = ui.ReduceMotion;
        UiScale = System.Math.Clamp(ui.UiScale, EditorUiSettings.MinUiScale,
            EditorUiSettings.MaxUiScale);
        if (PresentModes.Find(ui.PresentMode, out PresentMode named))
        {
            PresentMode = named;
        }
    }

    /// The look into the user's settings, the section's other fields kept.
    public void StoreInto(EditorUiSettings ui)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ui.Scheme = Dark ? "dark" : "light";
        ui.Accent = Accent;
        ui.Density = Density;
        ui.ReduceMotion = ReduceMotion;
        ui.UiScale = UiScale;
        ui.PresentMode = PresentModes.Name(PresentMode);
    }
}

public sealed class EditorWindow : IDisposable
{
    /// The frame's markup and the editor's sheet, under the data root.
    public const string FramePath = "Editor/Shell.xml";

    /// The editor's own folder under the data root, the one its resources watch for changes: the
    /// data root also holds the sample projects, whose files a sweep of the whole would walk.
    public const string EditorFolder = "Editor";

    public const string SheetPath = "Editor/editor.css";

    /// The user's theme overrides: the folder under their data folder, and the file in it.
    public const string ThemeFolder = "theme";

    public const string ThemeOverridesPath = "overrides.css";

    /// About once a second: a sweep is a walk of the editor's folder.
    private const float SweepSeconds = 1.0f;

    private readonly EditorLook m_look = new EditorLook();

    private string m_dataRoot = string.Empty;

    /// Borrowed (the runtime host's).
    private GraphicsDevice? m_device;

    /// Borrowed (the runtime host's).
    private RenderWindow? m_window;

    private VgShaderLibrary? m_shaders;

    private TrueTypeFontService? m_fonts;

    private EditorResources? m_resources;

    /// The user's overrides' folder; null: none.
    private EditorResources? m_theme;

    private GuiHost? m_host;

    private SceneRoot? m_root;

    private Node? m_frame;

    private ToastHost? m_toasts;

    /// Over the window in place of the frame while shown (the project manager).
    private Node? m_screen;

    /// Over the frame's items.
    private EditorStatusBar? m_status;

    /// The sheet again when the editor's files or the overrides change.
    private Effect? m_reload;

    private float m_sinceSweep;

    /// The look in effect. The window's.
    public EditorLook Look => m_look;

    public bool IsOpen => m_host != null;

    /// The window's, as are the rest; null while closed.
    public GuiHost? Host => m_host;

    public SceneRoot? Root => m_root;

    public EditorResources? Resources => m_resources;

    public TrueTypeFontService? Fonts => m_fonts;

    /// The status bar: its message, the job running, the agent; null with no interface. The
    /// window's.
    public EditorStatusBar? StatusBar => m_status;

    /// A screen shows in place of the frame.
    public bool ShowsScreen => m_screen != null;

    /// The keys the satellite libraries' widgets need, which a host binds once for its GUI (as it
    /// adds their sheets): the code editor's Return, Backspace, arrows and the rest are bound in
    /// its own key context, so without these a script page took typing and nothing else.
    public static void BindEditorWidgetKeys(Keymap keymap) => Coding.BindCodeEditorKeys(keymap);

    /// How every editor window presents: in `mode` (Preferences' choice; vsync until the user's
    /// settings are read) with two swap chain images. A third image would hide a compositor late
    /// returning one, at a frame more of latency.
    public static RenderWindowDesc EditorRenderWindowDesc(PresentMode mode = PresentMode.Fifo)
    {
        RenderWindowDesc desc = RenderWindowDesc.Create();
        desc.PresentMode = mode;
        desc.BufferCount = 2;
        return desc;
    }

    /// Presents each of `windows` in `mode`, their swap chains made again at once. Returns how many
    /// refused it (a surface without the mode, a driver without tearing); those go on as they were.
    public static int PresentWindowsIn(ReadOnlySpan<RenderWindow?> windows, PresentMode mode)
    {
        int refused = 0;
        foreach (RenderWindow? window in windows)
        {
            if ((window != null) && !window.SetPresentMode(mode))
            {
                refused++;
            }
        }

        return refused;
    }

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

    /// The sheet `look` makes from the editor's files, appended to `outSheet`: the editor's sheet,
    /// the density's after it (its sizes win), then a `:root` block of the inputs (the accent).
    public static void SheetFor(ResourceProvider resources, EditorLook look,
        StringBuilder outSheet) => SheetFor(resources, look, null, outSheet);

    /// The same, then the user's overrides from `theme` (null: none), last so what they set wins.
    public static void SheetFor(ResourceProvider resources, EditorLook look,
        ResourceProvider? theme, StringBuilder outSheet)
    {
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(look);
        ArgumentNullException.ThrowIfNull(outSheet);
        _ = resources.LoadText(SheetPath, outSheet);
        StringBuilder density = new StringBuilder();
        if (resources.LoadText(string.Create(CultureInfo.InvariantCulture,
            $"Editor/density-{look.Density}.css"), density))
        {
            _ = outSheet.Append('\n');
            _ = outSheet.Append(density);
        }

        _ = outSheet.Append(CultureInfo.InvariantCulture,
            $"\n:root {{ --accent-input: {look.Accent}; }}\n");
        StringBuilder overrides = new StringBuilder();
        if ((theme != null) && theme.LoadText(ThemeOverridesPath, overrides))
        {
            _ = outSheet.Append(overrides);
            _ = outSheet.Append('\n');
        }
    }

    /// Opens the GUI on the host's main window over the data root: the shaders, the fonts, the
    /// frame and the sheet, with the user's theme overrides from `themeFolder` (made if it is not
    /// there; empty: none). `look` is copied. False (logged, and nothing kept) when the window, the
    /// device, the shaders or the frame are missing; the editor then runs with no interface.
    /// `data` is the data mount (the plugins' Data/ laid over the data root), BORROWED: the caller
    /// keeps it while the window is open; `dataRoot` is the folder, for the fonts the sheets name.
    public bool Open(IApplicationHost host, IFileSystem data, string dataRoot, EditorLook look,
        string themeFolder = "")
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(data);

        // Opened again: the last GUI goes first.
        Close();
        RenderWindow? window = host.MainRenderWindow;
        if ((window == null) || (host.Graphics?.Raw == null) || (host.Shell == null))
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: no window or device: the editor runs without its interface");
            return false;
        }

        m_window = window;
        m_device = host.Graphics;
        m_dataRoot = dataRoot;
        m_shaders = new VgShaderLibrary();
        if (!m_shaders.Load(m_device.Raw!, data))
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: the GUI's shaders did not load from '{dataRoot}'");
            Close();
            return false;
        }

        ElementTypes.RegisterGuiElements();
        Toolkit.RegisterToolkitElements();
        Coding.RegisterCodeElements();
        ProfilerViews.RegisterProfilerElements();

        // Shaped by HarfBuzz and reordered by the bidirectional algorithm, installed before a font
        // loads so its atlas takes what shaping reaches.
        HarfBuzzShaping.Install();
        BidiAlgorithm.Install();
        m_fonts = new TrueTypeFontService();
        m_resources = new EditorResources(data, EditorFolder);
        if (!string.IsNullOrEmpty(themeFolder))
        {
            // A place for the file the user writes (the data folder first, should it be new).
            _ = FileSystem.CreateDirectory(new string(CorePath.Parent(themeFolder)));
            _ = FileSystem.CreateDirectory(themeFolder);
            m_theme = new EditorResources(themeFolder);
        }

        m_host = new GuiHost(m_device, host.Shell, m_fonts, m_shaders.Set);

        // A float in an OS window of its own: the runtime host's.
        GuiHost.WindowOpener opener = new GuiHost.WindowOpener
        {
            Open = settings =>
                host.OpenWindow(settings, EditorRenderWindowDesc(m_look.PresentMode)),
            Close = host.CloseWindow,
        };
        m_host.SetWindowOpener(opener);
        StyleManager styles = m_host.Styles;
        styles.ResourceProvider = m_resources;
        m_host.Context.ResourceProvider = m_resources;
        BindEditorWidgetKeys(m_host.Context.Keymap);
        styles.SetFontFaceLoader(LoadFontFace);

        // The satellites' sheets over the widgets'.
        string theme = string.Create(CultureInfo.InvariantCulture,
            $"{Theme.DefaultThemeCSS}\n{Docking.DockingSheetCSS()}\n{Toolkit.ToolkitSheetCSS()}\n{Coding.CodeSheetCSS()}\n{ProfilerViews.ProfilerSheetCSS()}");
        StyleSheet userAgent = new StyleSheet();
        CSSParser.Parse(theme, "theme", userAgent);

        // Copied.
        styles.UserAgentSheet = userAgent;

        m_root = new SceneRoot(m_host.Context);
        m_frame = LoadMarkup(FramePath);
        if (m_frame == null)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: the editor's frame ({FramePath}) did not load");
            Close();
            return false;
        }

        m_root.AddChild(m_frame);
        m_status = new EditorStatusBar(m_frame);
        m_toasts = new ToastHost();
        ToastsInto(m_frame).AddChild(m_toasts);
        SetLook(look);

        // The editor's own files or the user's overrides changed on disk: the sheet applies again.
        m_reload = new Effect(() =>
        {
            m_resources.TrackChanges();
            m_theme?.TrackChanges();
            if (m_frame != null)
            {
                ApplySheet();
            }
        });
        m_host.AttachWindow(m_window, m_root);
        return true;
    }

    /// The look (copied): the sheets for the density, the accent as an input, the scheme and motion
    /// through the media, the UI scale through the host, and the present mode to every window, at
    /// once.
    public void SetLook(EditorLook look)
    {
        m_look.Set(look);
        if (m_host == null)
        {
            return;
        }

        m_host.UiScale = m_look.UiScale;
        m_host.Context.DarkScheme = m_look.Dark;
        m_host.Context.ReducedMotion = m_look.ReduceMotion;
        ApplySheet();
        ApplyPresentMode();
    }

    /// A file's text by its path under the data root (a code language's), appended; false when it
    /// is not there.
    public bool LoadText(string path, StringBuilder outText) =>
        (m_resources != null) && m_resources.LoadText(path, outText);

    /// A page's or a panel's markup by its path under the data root (Editor/...), or null (logged)
    /// when it does not load.
    public Node? LoadMarkup(string path)
    {
        StringBuilder text = new StringBuilder();
        if ((m_host == null) || !m_resources!.LoadText(path, text))
        {
            GlobalLogger.Log(LogLevel.Error, $"Editor: markup '{path}' is not there");
            return null;
        }

        MarkupLoader loader = new MarkupLoader(m_host.Context.ElementSet, null, m_fonts);
        loader.SetDataModel(m_host.Context.Data);
        return loader.LoadFromString(text.ToString());
    }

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
        if ((m_root == null) || (m_frame == null))
        {
            return;
        }

        m_screen?.RemoveFromParent();
        m_screen = screen;
        m_frame.Displayed = m_screen == null;
        if (m_screen != null)
        {
            m_root.AddChild(m_screen);
        }
    }

    /// A frame's node by its id (the dock's host, the status bar's items); null when none is. The
    /// tree's.
    public Node? FindById(string id) => m_frame?.FindElement(id);

    /// One frame: the editor's files swept for changes (about once a second), then the GUI.
    public void Update(float deltaTime)
    {
        if (m_host == null)
        {
            return;
        }

        m_sinceSweep += deltaTime;
        if (m_sinceSweep >= SweepSeconds)
        {
            using (GlobalProfiler.ProfileScope("Editor.Sweep"))
            {
                m_sinceSweep = 0.0f;
                _ = m_resources!.Poll();
                if ((m_theme != null) && m_theme.Poll())
                {
                    GlobalLogger.Log(LogLevel.Information,
                        $"Editor: the theme overrides applied again ({ThemeOverridesPath})");
                }
            }
        }

        m_host.Update(deltaTime);
    }

    /// Lays out what the pages changed after Update, before the draw (see GuiHost.LayOutChanges).
    public void LayOutChanges() => m_host?.LayOutChanges();

    /// Draws the GUI into `frame`'s window (the main window and any float's).
    public void Render(ref FrameContext frame) => m_host?.RenderWindow(ref frame);

    /// Takes the GUI down, before the device goes: the frames in flight finish first, since the
    /// host's renderer and the shaders it draws with go.
    public void Close()
    {
        if ((m_host != null) && (m_device?.Raw != null))
        {
            m_device.Raw.WaitIdle();
        }

        m_reload?.Dispose();
        m_reload = null;
        if ((m_host != null) && (m_window != null))
        {
            m_host.DetachWindow(m_window);
        }

        m_screen = null;
        m_toasts = null;
        m_status = null;
        m_frame = null;
        m_root = null;
        if (m_host != null)
        {
            // The GUI lets go of what it borrows from the window before it goes.
            m_host.Context.ResourceProvider = null;
            m_host.Styles.ResourceProvider = null;
        }

        m_host?.Dispose();
        m_host = null;
        m_theme = null;
        m_resources = null;
        m_fonts?.Dispose();
        m_fonts = null;
        m_shaders?.Dispose();
        m_shaders = null;
        m_window = null;
        m_device = null;
        m_sinceSweep = 0.0f;
    }

    public void Dispose() => Close();

    /// Presents every window in the look's mode: the main one (attached to the GUI only once the
    /// frame is built, after the first look) and each floating panel's. New panels' windows are
    /// made in it by the opener.
    private void ApplyPresentMode()
    {
        List<RenderWindow?> windows = [m_window];
        RenderWindow? main = m_window;
        m_host!.ForEachWindow(window =>
        {
            if (!ReferenceEquals(window, main))
            {
                windows.Add(window);
            }
        });
        int refused = PresentWindowsIn(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(windows),
            m_look.PresentMode);
        if (refused > 0)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Editor: {refused} window(s) cannot present as '{PresentModes.Name(m_look.PresentMode)}' on this device; they keep the mode they had");
        }
    }

    private void ApplySheet()
    {
        StringBuilder text = new StringBuilder();
        SheetFor(m_resources!, m_look, m_theme, text);
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(text.ToString(), SheetPath, sheet);

        // Copied.
        m_host!.Styles.StyleSheet = sheet;
    }

    /// A face a sheet's @font-face names, from its file under the data root.
    private bool LoadFontFace(ReadOnlySpan<char> face, ReadOnlySpan<char> source)
    {
        FontLoadOptions options = FontLoadOptions.ExtendedLatin();
        options.PixelHeight = 16.0f;
        options.LastCodepoint = 0x17F;
        string name = new string(face);
        string file = new string(source);
        if (m_fonts!.LoadFont(name, CorePath.Join(m_dataRoot, file), options)
            == FontLoadResult.Success)
        {
            return true;
        }

        GlobalLogger.Log(LogLevel.Error, $"Editor: the @font-face {name} ({file}) did not load");
        return false;
    }
}
