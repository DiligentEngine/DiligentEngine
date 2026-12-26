using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Fonts;
using Diligent.Fonts.Bidi;
using Diligent.Fonts.HarfBuzz;
using Diligent.Fonts.TrueType;
using Diligent.Graphics;
using Diligent.RHI;
using Diligent.GUI;
using Diligent.Profiling;
using Diligent.Runtime.Client;
using Diligent.VFS;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Look;

/// The GUI on a window, looking as the editor does: the GUI host (the window's input, frames,
/// renderer and picture baker), the fonts the sheet names, the editor's own files under the data
/// root (EditorResources) and the sheet. The sheet is the editor's (Editor/editor.css over its
/// tokens), the chosen density's after it and a `:root` block of the user's inputs (the accent),
/// then the user's theme overrides (a file in their data folder, so any token or rule is theirs to
/// set); the scheme and less motion go through the GUI's media. A change to those files on disk
/// (the editor's development loop, or the user's overrides) applies at once.
///
/// The editor's window and the launcher's both stand on one, so the two look the same and follow
/// the same appearance preferences. What goes in the window is the caller's: it fills Root, then
/// attaches the window.
public sealed class EditorLookHost : IDisposable
{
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

    /// Whether Root is on the window.
    private bool m_attached;

    /// The sheet again when the editor's files or the overrides change.
    private Effect? m_reload;

    private float m_sinceSweep;

    /// The look in effect. The host's.
    public EditorLook Look => m_look;

    public bool IsOpen => m_host != null;

    /// The host's, as are the rest; null while closed.
    public GuiHost? Host => m_host;

    /// Empty when opened: the caller's to fill.
    public SceneRoot? Root => m_root;

    public EditorResources? Resources => m_resources;

    public TrueTypeFontService? Fonts => m_fonts;

    /// How every editor window presents: in `mode` (Preferences' choice; vsync until the user's
    /// settings are read) with two swap chain images. A third image would hide a compositor late
    /// returning one, at a frame more of latency.
    public static RenderWindowDesc WindowDesc(PresentMode mode = PresentMode.Fifo)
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

    /// Opens the GUI for the host's main window over the data root: the shaders, the fonts, the
    /// sheet with `look` (copied) and the user's theme overrides from `themeFolder` (made if it is
    /// not there; empty: none), and an empty Root. `satelliteSheets` is CSS under the editor's sheet,
    /// after the widgets' theme: the sheets of the GUI libraries the caller's elements come from,
    /// whose elements the caller registers before. False (logged, and nothing kept) when the
    /// window, the device or the shaders are missing. `data` is the data mount, BORROWED: the caller
    /// keeps it while the host is open; `dataRoot` is the folder, for the fonts the sheets name.
    public bool Open(IApplicationHost host, IFileSystem data, string dataRoot, EditorLook look,
        string satelliteSheets, string themeFolder = "")
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(satelliteSheets);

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
            Open = settings => host.OpenWindow(settings, WindowDesc(m_look.PresentMode)),
            Close = host.CloseWindow,
        };
        m_host.SetWindowOpener(opener);
        StyleManager styles = m_host.Styles;
        styles.ResourceProvider = m_resources;
        m_host.Context.ResourceProvider = m_resources;
        styles.SetFontFaceLoader(LoadFontFace);

        // The satellites' sheets over the widgets'.
        StyleSheet userAgent = new StyleSheet();
        CSSParser.Parse(string.Create(CultureInfo.InvariantCulture,
            $"{Theme.DefaultThemeCSS}\n{satelliteSheets}"), "theme", userAgent);

        // Copied.
        styles.UserAgentSheet = userAgent;

        m_root = new SceneRoot(m_host.Context);
        SetLook(look);

        // The editor's own files or the user's overrides changed on disk: the sheet applies again.
        m_reload = new Effect(() =>
        {
            m_resources.TrackChanges();
            m_theme?.TrackChanges();
            if (m_root != null)
            {
                ApplySheet();
            }
        });
        return true;
    }

    /// Puts Root on the main window, for the host to draw and feed input to.
    public void Attach()
    {
        if ((m_host == null) || (m_window == null) || (m_root == null) || m_attached)
        {
            return;
        }

        m_host.AttachWindow(m_window, m_root);
        m_attached = true;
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

    /// Lays out what the caller changed after Update, before the draw (see GuiHost.LayOutChanges).
    public void LayOutChanges() => m_host?.LayOutChanges();

    /// This frame's pointer to the hosted contents, before anything reads it (see
    /// GuiHost.RouteContentInput).
    public void RouteContentInput() => m_host?.RouteContentInput();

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
        if ((m_host != null) && (m_window != null) && m_attached)
        {
            m_host.DetachWindow(m_window);
        }

        m_attached = false;
        m_root = null;
        if (m_host != null)
        {
            // The GUI lets go of what it borrows from the host before it goes.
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

    /// Presents every window in the look's mode: the main one and each floating panel's. New
    /// panels' windows are made in it by the opener.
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

/// Registers the look's serializable types (the UI preferences), so a settings store can rebuild
/// them from a file. The editor reaches it through EditorSerializables.
[Diligent.Core.Serialization.SerializableRegistry]
public static partial class EditorLookSerializables
{
}
