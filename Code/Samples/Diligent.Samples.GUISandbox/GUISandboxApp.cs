namespace Diligent.Samples.GUISandbox;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Fonts;
using Diligent.Fonts.Bidi;
using Diligent.Fonts.DistanceField.Baker;
using Diligent.Fonts.HarfBuzz;
using Diligent.Fonts.TrueType;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.GUI.VFS;
using Diligent.I18N;
using Diligent.RHI;
using Diligent.RHI.Capture;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Samples.Common;
using Diligent.Shaders;
using Diligent.Shell;
using Diligent.VFS;
using Diligent.VG;
using Diligent.Xml;
using Diligent.Xml.Serialization;
using CoreIO = Diligent.Core.IO;
using CoreMath = Diligent.Core.Math;

// The GUI's demo, built from the GUI itself. A shell (Data/Samples/UI/sandbox/shell.xml: a header,
// a sidebar of pages, the page on show) whose sidebar buttons run page.<id> commands; each page is
// pages/<id>.xml with an optional pages/<id>.css, so a new page is a button and its files. This
// host only sizes the shell, fills the few hosts that need native models or widgets (the data
// views, the menu bar, the context menu, the floating window, the message box, an image, the
// toolkit's sources, the dock space, the viewport's cube), and switches the theme.
//
// It runs on the runtime host through GUI.Hosting's GuiHost, which takes the window's input, draws
// through VG with everything it has (analytic boxes, layers and blurs, the MSAA and stencil pass)
// on frames that need it, and bakes the SVG skins. The image tests and the bench draw offscreen
// instead (SandboxChecks.cs), as do the sweep, the soak and the mirror audit's checks.
//
// The file is split: this one builds and runs the sandbox; the native hosts and the dock space are
// SandboxHosts.cs, the Toolkit page SandboxToolkit.cs, the checks (--keys, --sweep, --soak,
// --mirror-audit, --image-tests, --bench) SandboxChecks.cs.
//
// WHAT THE PORT LEFT OUT, AND WHY.
//   - THE PAGES' SCRIPTS. Each page could carry a pages/<id>.as run through AngelScript, and the
//     sandbox bound the GUI's script surface for them. The scripting satellites are out of this
//     port's scope, so no script runs; what each page's script did is C# instead, in
//     PageScripts.cs, and the .as files stay in the data beside the markup, unread.
//   - THE GAME MENU'S SCRIPT (Data/Samples/UI/showcase/menu.as). The menu itself is here, over
//     the shell as a modal layer, with its screens, its sheet, its prompts and its stand-in game:
//     what the Beef ran as a script this host runs as C#, in ShowcaseMenu.cs, so --showcase and
//     --menu-call work and the sweep still ends by opening it. The menu.as file stays in the data
//     beside the markup, unread, for the Beef and for a scripting satellite later.
//   - THE EDITOR MOCK, which the user has said is not wanted: --editor-mock and its --mock-* flags
//     are not here.
// Everything else the Beef's spine did is here, including the checks the sandbox is measured with.

/// The sandbox: one GUI, one root, on the runtime host.
public sealed partial class GUISandboxApp : IApplication, IDisposable
{
    public const string Roboto = "Engine/Fonts/roboto/Roboto-Regular.ttf";
    public const string Lilita = "Samples/Fonts/lilita-one/LilitaOne-Regular.ttf";

    /// Arabic, which Roboto has not.
    public const string DejaVu = "Samples/Fonts/dejavu/DejaVuSansMono.ttf";
    public const string Strings = "Samples/UI/sandbox/i18n/sandbox.strings.xml";
    public const string SandboxDir = "Samples/UI/sandbox/";
    public const string PageCommand = "page.";

    public const float HeaderHeight = 60.0f;
    public const float SidebarWidth = 210.0f;

    // The texts the Language and direction page shows, the GUI's localization.
    private readonly StringTable m_strings = new StringTable();
    private readonly Localization m_localization = new Localization();

    // The shell's pages.
    private readonly List<Page> m_pages = [];

    // F12 and --screenshot: the window as presented, written once the GPU has run the frame.
    private readonly ScreenshotCapture m_screenshot = new ScreenshotCapture();
    private readonly SpinningCube m_cube = new SpinningCube();

    // === Options (Program sets them from the command line) ===

    private string m_startPage = "controls";
    private string m_startLanguage = "en";
    private bool m_narrate;

    /// --light: the light colour scheme from the start.
    private bool m_lightAtStart;

    /// Keystrokes to type into the root, one every 15 frames.
    private string m_keys = string.Empty;

    /// F9: the debug overlay's layout half.
    private bool m_layoutOverlay;

    /// F8: its input half (focus path, tab order, navigation, pointer, redraws).
    private bool m_inputOverlay;

    /// The page scrolled down this far once it is up (a screenshot further down).
    private float m_scroll;
    private bool m_alwaysRedraw;
    private bool m_frameStats;
    private int m_stressLoad = 1;
    private float m_nextStressStatsTime;

    // --inspector, --inspect <selector>.
    private bool m_openInspector;
    private string m_inspectSelector = string.Empty;
    private ScreenshotOptions m_screenshotOptions = new ScreenshotOptions();

    // === On the runtime host ===

    private IApplicationHost? m_host;
    private IShell? m_shell;
    private IWindow? m_window;
    private RenderWindow? m_mainWindow;
    private IDevice? m_device;

    /// The window's pixels.
    private uint m_width = 960;
    private uint m_height = 820;
    private float m_deltaTime;
    private float m_totalTime;

    /// Frames the loop ran.
    private ulong m_frames;
    private float m_nextStatsTime = 1.0f;
    private string m_dataRoot = string.Empty;

    /// The data folder with the official plugins' data laid over it (their packages beside it in
    /// the checkout), as the editor reads it: the plugins' icons and language definitions.
    private LayeredFileSystem? m_dataFileSystem;
    private VgShaderLibrary? m_shaders;

    /// The window's GUI: its context and styles, input, frames, the picture baker.
    private GuiHost? m_guiHost;

    /// What the image tests and the bench draw into.
    private GuiOffscreen? m_offscreen;
    private TrueTypeFontService? m_fontService;

    /// Roboto 16, for what native code builds. The font service's.
    private CachedFont? m_font;
    private uint m_screenshotsTaken;
    private uint m_screenshotSerial;
    private ulong m_presentedFrames;
    private bool m_screenshotExitPending;

    // === The GUI: one context, one root ===

    private GUIContext? m_gui;
    private StyleManager? m_styles;

    // === The game menu ===
    // Over the shell, a modal layer of the same root: it shares the data, and its own sheet styles
    // it alone. ShowcaseMenu drives it; this host builds it, opens it, closes it and lays it out.
    private Node? m_menu;
    private ShowcaseMenu? m_showcase;
    private bool m_showingMenu;

    /// When the menu's fade-out is done and the sandbox comes back (-1: not leaving).
    private float m_menuLeaveAt = -1.0f;

    /// Whether the menu asked to be updated again next frame.
    private bool m_menuWantsUpdate;
    private bool m_openMenuAtStart;
    private string m_menuCall = string.Empty;

    /// The menu's actions, as a game's input map would give them, and the prompts that read them.
    private readonly Diligent.Input.ActionRuntime m_menuInput = new Diligent.Input.ActionRuntime();
    private readonly InputPrompts m_menuPrompts = new InputPrompts();
    private SceneRoot? m_root;

    /// The GUI's pictures (an Image's src, a sheet's url()) and @imports, from the data folder.
    private VfsResourceProvider? m_resources;

    /// The inspector: a pane of its own root on the right, Ctrl+Shift+I.
    private Diligent.GUI.Inspector.Inspector? m_inspector;
    private bool m_inspectorOpen;

    /// Logical units; the boundary drags it.
    private float m_inspectorWidth = 460.0f;

    /// The boundary is held.
    private bool m_resizingInspector;

    /// The pointer is on the boundary (or holds it).
    private bool m_overInspectorEdge;

    // The shell and its pages.
    private Node? m_shellNode;
    private Node? m_header;
    private Node? m_body;
    private Node? m_sidebar;
    private ScrollView? m_content;
    private Button? m_themeToggle;

    /// The toast host over the whole window (the Toolkit page posts to it).
    private ToastHost? m_toasts;
    private string m_current = string.Empty;
    private bool m_light;
    private NarrateBridge? m_narrator;

    // The Stress page's builder and the Code page's languages.
    private StressPage? m_stress;
    private CodePage? m_code;

    // === The Viewport page ===

    private Viewport? m_viewport;
    private FlyCamera m_camera = new FlyCamera();
    private ShaderCompiler? m_cubeCompiler;
    private float m_spin;

    // === Setters for the command line ===

    public void SetStartPage(string id) => m_startPage = id;

    /// --stress &lt;n&gt;: start on the Stress page, built at load n.
    public void SetStress(int load)
    {
        m_startPage = "stress";
        m_stressLoad = load;
    }

    public void SetLightAtStart(bool light) => m_lightAtStart = light;

    public void SetKeys(string keys) => m_keys = keys;

    public void SetAlwaysRedraw(bool always) => m_alwaysRedraw = always;

    public void SetFrameStats(bool stats) => m_frameStats = stats;

    public void SetScroll(float pixels) => m_scroll = pixels;

    public void SetLayoutOverlay(bool on) => m_layoutOverlay = on;

    public void SetInputOverlay(bool on) => m_inputOverlay = on;

    public void SetOpenInspector(bool on) => m_openInspector = on;

    public void SetInspectSelector(string selector)
    {
        m_openInspector = true;
        m_inspectSelector = selector;
    }

    /// --lang &lt;locale&gt;: the GUI's language at start ("pseudo": English pseudolocalized).
    public void SetStartLanguage(string locale) => m_startLanguage = locale;

    /// --narrate: a stand-in screen reader on the console.
    public void SetNarrate(bool on) => m_narrate = on;

    /// The --screenshot flags (and F12): a picture of the window as presented.
    public void SetScreenshots(ScreenshotOptions options) => m_screenshotOptions = options;

    /// --showcase: the game menu up as the sandbox starts.
    public void SetOpenMenu(bool open) => m_openMenuAtStart = open;

    /// --menu-call: one of the menu's own actions run once it is up, as a click would (a shot of a
    /// panel without a hand on the mouse). The Beef called the script function of that name.
    public void SetMenuCall(string name) => m_menuCall = name;

    // === Building ===

    public void OnStartup(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        m_host = host;
        m_shell = host.Shell;
        m_mainWindow = host.MainRenderWindow;
        if ((m_shell == null) || (m_mainWindow == null) || (host.Graphics == null)
            || (host.Graphics.Raw == null))
        {
            Console.Error.WriteLine("GUISandbox: no window or device");
            host.RequestExit(1);
            return;
        }

        m_window = m_mainWindow.Window;
        m_device = host.Graphics.Raw;
        m_width = m_window!.Width;
        m_height = m_window.Height;

        // The data folder: fonts, pages, pictures, and the VG shaders (cooked, or compiled from
        // Shaders/).
        m_dataRoot = DataRoot.FindDataRoot();
        if (m_dataRoot.Length == 0)
        {
            Console.Error.WriteLine("GUISandbox: no data folder");
            host.RequestExit(1);
            return;
        }

        m_dataFileSystem = new LayeredFileSystem(new NativeFileSystem(m_dataRoot), "the data root");
        List<PluginDataFolder> plugins = [];
        PluginPackages.FindSourcePluginDataFolders(
            System.IO.Path.GetDirectoryName(m_dataRoot) ?? string.Empty, plugins);
        foreach (PluginDataFolder plugin in plugins)
        {
            _ = m_dataFileSystem.AddLayer(plugin.Id, new NativeFileSystem(plugin.Folder));
        }

        // The GUI's widgets, creatable by tag from markup, and the satellites'.
        ElementTypes.RegisterGuiElements();
        Toolkit.RegisterToolkitElements();
        Coding.RegisterCodeElements();

        // And the gamekit's: the game menu's screens and prompts.
        GamekitElements.Register();
        m_shaders = new VgShaderLibrary();
        if (!m_shaders.Load(m_device, m_dataFileSystem))
        {
            Console.Error.WriteLine("GUISandbox: the VG shaders did not load");
            host.RequestExit(1);
            return;
        }

        // Mixed-direction text reorders by the Unicode bidirectional algorithm. Shaped by
        // HarfBuzz: Arabic joins its letters. Installed before any font loads, so each one's atlas
        // takes the joined forms its shaping reaches.
        BidiAlgorithm.Install();
        HarfBuzzShaping.Install();
        m_fontService = new TrueTypeFontService();
        LoadFonts();

        // The window's GUI: its input, its frames, its renderer and the picture baker. The sandbox
        // blends in linear light, as its references were drawn.
        m_guiHost = new GuiHost(host.Graphics, m_shell, m_fontService, m_shaders.Set)
        {
            BlendSpace = VGBlendSpace.Linear,
        };

        m_styles = m_guiHost.Styles;

        // The windows the host opens for a root (the Docking page's floats in OS windows) are the
        // runtime host's.
        m_guiHost.SetWindowOpener(new GuiHost.WindowOpener
        {
            Open = settings => host.OpenWindow(settings, RenderWindowDesc.Create()),
            Close = window => host.CloseWindow(window),
        });

        m_gui = m_guiHost.Context;

        // The data the pages share.
        DataModel data = m_gui.Data;
        _ = data.Set("volume", 0.7f);
        _ = data.Set("music", true);
        _ = data.Set("name", "Ada");
        _ = data.Set("clicks", 0);
        _ = data.Set("cuts", 0);
        _ = data.Set("menu", "pick an item");
        _ = data.Set("status", "Loading...");
        _ = data.Set("progress", 0.0f);
        _ = data.Set("quit", false);

        // The Language page's count.
        _ = data.Set("files", 3);
        LoadStrings();
        if (m_narrate)
        {
            m_narrator = new NarrateBridge();
            m_gui.AccessibilityBridge = m_narrator;
        }

        BuildSandbox();

        // The Viewport page's cube, its pipeline built for the widget's formats.
        if (m_viewport != null)
        {
            m_cubeCompiler = new ShaderCompiler();
            if (m_cubeCompiler.Initialize().IsOk)
            {
                _ = m_cube.Init(
                    m_device,
                    m_cubeCompiler,
                    (int)host.Graphics.FramesInFlight,
                    m_viewport.ColorFormat,
                    m_viewport.DepthFormat);
            }
        }

        // What the sandbox does to the host's input and drawing: the inspector picks and draws
        // over the page, its boundary takes the pointer, a desk test hears of the OS's drops.
        m_guiHost.SetPointerFilter(FilterPointer);
        m_guiHost.SetOverlay((window, context) =>
        {
            if (!m_inspectorOpen)
            {
                return;
            }

            m_inspector!.RecordFrame(m_root!.LastFrameStats);
            m_inspector.DrawOverTarget(context);

            // The boundary, lit while the pointer is on it or drags it.
            if (m_overInspectorEdge)
            {
                context.VG.FillRect(
                    new Rectangle(m_width - InspectorPixels - 1.0f, 0.0f, 2.0f, m_height),
                    new Color(0.31f, 0.61f, 1.0f, 1.0f));
            }
        });

        // Said, for a desk test of a desktop's drops.
        m_guiHost.SetDropObserver(drop => Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"GUISandbox: OS drop on window {drop.Window} (this {m_window!.Id}) at {drop.X:F0}, {drop.Y:F0}: {drop.Path}")));

        // The image tests and the bench draw the root offscreen; otherwise it is the window's.
        if (DrawsOffscreen)
        {
            m_offscreen = new GuiOffscreen(
                m_guiHost,
                ImageWidth,
                ImageHeight,
                m_mainWindow.Swap!.Format,
                VGBlendSpace.Linear);
        }
        else
        {
            m_guiHost.AttachWindow(m_mainWindow, m_root!);
            if (m_inspectorOpen)
            {
                m_guiHost.AddPane(
                    m_mainWindow, m_inspector!.Root, default, m_inspector.Styles);
            }

            Layout();
        }
    }

    public void OnUpdate(IApplicationHost host, float deltaTime)
    {
        ArgumentNullException.ThrowIfNull(host);

        if (m_guiHost == null)
        {
            return;
        }

        m_deltaTime = deltaTime;
        m_totalTime += deltaTime;

        // Last frame's, now the GPU has run it.
        FinishScreenshot();
        m_width = m_window!.Width;
        m_height = m_window.Height;
        if (m_benchPage.Length != 0)
        {
            RunBench();
            return;
        }

        if (m_imageTests)
        {
            RunImageTests();
            return;
        }

        if (m_mirrorAudit && (m_frames >= 10) && !m_mirrorAuditDone)
        {
            MirrorAudit();
            return;
        }

        IInputManager? input = m_shell!.Input;
        if ((input != null) && (input.Keyboard != null)
            && input.Keyboard.IsKeyPressed(Diligent.Shell.KeyCode.F12))
        {
            RequestScreenshot();
        }

        RouteInput();
        TypeKeys(m_root!);

        // --scroll: once the GUI is up (held a few frames while the page settles).
        if ((m_scroll > 0.0f) && (m_frames >= 10) && (m_frames <= 20) && (m_content != null))
        {
            m_content.ScrollOffset = new Float2(0.0f, m_scroll);
        }

        if (m_sweep)
        {
            Sweep();
            if (m_soakSeconds > 0.0f)
            {
                SoakFrame();
            }
        }

        LayOutShell();
        if (m_showingMenu)
        {
            UpdateMenu();
        }

        if (m_inspectorOpen)
        {
            if (m_inspector!.Target != m_root)
            {
                m_inspector.Inspect(m_root, m_styles);
            }

            if ((m_inspectSelector.Length != 0) && (m_frames == 10))
            {
                _ = m_inspector.SelectQuery(m_inspectSelector);
            }

            m_inspector.Refresh();
        }

        // The host: each pane's input, the GUI's clock, styles and layout; whether a frame is
        // needed.
        m_guiHost.Update(deltaTime);

        // The Viewport page's camera reads the widget's gated input while it is hovered or focused.
        if ((m_viewport != null) && m_viewport.IsTreeVisible)
        {
            m_spin += deltaTime;
            if (m_viewport.IsActive)
            {
                m_camera.Update(m_viewport.Keyboard, m_viewport.Mouse, deltaTime);
            }
        }

        m_frames++;
        if (m_frameStats && (m_totalTime >= m_nextStatsTime))
        {
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"GUISandbox: drew {m_guiHost.FramesDrawn} of {m_frames} frames"));

            // The last drawn frame's costs and what asked for it.
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"GUISandbox: last frame: {DescribeStats(m_root!.LastFrameStats)}"));
            m_nextStatsTime = m_totalTime + 1.0f;
        }

        // The Code page counts down to its check.
        m_code?.Update(deltaTime);

        // The Stress page shows the last frame's costs, each second.
        if ((m_stress != null) && (m_current == "stress")
            && (m_totalTime >= m_nextStressStatsTime))
        {
            m_stress.ShowStats(m_root!.LastFrameStats);
            m_nextStressStatsTime = m_totalTime + 1.0f;
        }

        if (m_alwaysRedraw)
        {
            m_root!.Invalidate();
        }
    }

    public void OnRenderWindow(IApplicationHost host, ref FrameContext frame)
    {
        if ((m_guiHost == null) || !frame.Valid)
        {
            return;
        }

        m_guiHost.RenderWindow(ref frame);
        if ((frame.Window != m_mainWindow) || (frame.Encoder == null))
        {
            return;
        }

        // F12 or --screenshot: this frame, as presented.
        m_presentedFrames++;
        if (m_screenshotOptions.Requested
            && (m_screenshotsTaken < m_screenshotOptions.Count)
            && ((m_screenshotsTaken > 0)
                || m_screenshotOptions.Due(m_presentedFrames, m_totalTime)))
        {
            m_screenshot.Request(m_screenshotOptions.PathFor(m_screenshotsTaken));
            m_screenshotsTaken++;
            m_screenshotExitPending = m_screenshotOptions.ExitAfter
                && (m_screenshotsTaken == m_screenshotOptions.Count);
        }

        if (m_screenshot.Armed
            && !m_screenshot.Record(
                m_device!,
                frame.Encoder,
                frame.Backbuffer,
                m_mainWindow!.Swap!.Format,
                frame.Width,
                frame.Height)
            && m_screenshotExitPending)
        {
            Console.Error.WriteLine(
                "GUISandbox: the screenshot could not be taken (this surface cannot be copied)");
            Exit();
        }
    }

    /// What OnShutdown does, for a host that never started the application (a shell with no
    /// window): the fields that hold a device object are the ones that must go.
    public void Dispose()
    {
        m_cubeCompiler?.Dispose();
        m_cubeCompiler = null;
        m_offscreen?.Dispose();
        m_offscreen = null;
        m_inspector?.Dispose();
        m_inspector = null;
        m_guiHost?.Dispose();
        m_guiHost = null;
        m_fontService?.Dispose();
        m_fontService = null;
        m_shaders?.Dispose();
        m_shaders = null;
    }

    public void OnShutdown(IApplicationHost host)
    {
        // A sweep cut short gives the application its logger back.
        StopListeningForProblems();

        // The game menu's prompts are a service on the GUI: unhooked before the context goes.
        if (m_gui != null)
        {
            InputPrompts.Uninstall(m_gui);
        }
        if (m_guiHost == null)
        {
            // A start cut short: what it made goes while the device is here (the app outlives it).
            m_fontService?.Dispose();
            m_fontService = null;
            m_shaders?.Dispose();
            m_shaders = null;
            return;
        }

        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"GUISandbox: drew {m_guiHost.FramesDrawn} of {m_frames} frames"));
        m_device!.WaitIdle();

        // WHERE THE BEEF TOOK THE TREE DOWN BY HAND, the order that remains is the order that
        // touches the DEVICE: its readback buffer, the cube's pipeline, the offscreen target, the
        // float windows' roots and the window's panes, each of which must go while the device and
        // the host are alive. The trees, the models and the sources go with the collector.
        m_screenshot.Release(m_device);
        m_cube.Shutdown();
        m_cubeCompiler?.Dispose();
        m_cubeCompiler = null;
        m_offscreen?.Dispose();
        m_offscreen = null;

        // The Docking page's float windows close first (their roots on the GUI's context).
        SetDockWindows(false);

        // The window's panes leave the host (their renderer forgets the bakes) before the trees
        // go.
        if (m_guiHost.WindowFor(m_root!) != null)
        {
            m_guiHost.DetachWindow(m_mainWindow!);
        }

        m_inspector?.Dispose();
        m_inspector = null;

        // Its targets go with the tree, while the host and the device are here.
        m_viewport = null;

        // The GUI lets go of what it borrows from us before the host takes it away.
        m_gui!.Localization = null;
        m_gui.AccessibilityBridge = null;
        m_gui.FontService = null;
        m_gui.ResourceProvider = null;
        m_gui = null;
        m_styles = null;
        m_root = null;
        m_guiHost.Dispose();
        m_guiHost = null;
        m_fontService?.Dispose();
        m_fontService = null;

        // The shader modules are its, the host drew with them.
        m_shaders?.Dispose();
        m_shaders = null;
    }

    /// The first widget under `node` (itself included) whose id is `id`; null when none is.
    private static Node? FindById(Node? node, string id) => node?.FindElement(id);

    /// The widget with that id as a `T`, or null: the one place the cast lives, so a page's
    /// optional widget reads as one line without an `as` in front of every null check.
    private static T? ById<T>(Node? node, string id)
        where T : class => node?.FindElement(id) as T;

    /// A frame's costs as text, which the Beef appended to a String the caller owned.
    private static string DescribeStats(FrameStats stats)
    {
        StringBuilder text = new StringBuilder();
        stats.Describe(text);
        return text.ToString();
    }

    /// Every node under `node` (itself included) whose bound command starts with `prefix`.
    private static void CollectCommands(Node node, string prefix, List<Node> outNodes)
    {
        string command = node.Command;
        if ((command.Length > prefix.Length) && command.StartsWith(prefix, StringComparison.Ordinal))
        {
            outNodes.Add(node);
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? child = node.GetChildAt(i);
            if (child != null)
            {
                CollectCommands(child, prefix, outNodes);
            }
        }
    }

    /// The Language and direction page's table: the serialized StringTable in the data folder,
    /// read through the XML serializer, given to the GUI as its localization in the start language.
    private void LoadStrings()
    {
        // RE-STAMPED AS IT IS READ: the file is the Beef engine's own artefact, and a versioned
        // payload carries the FNV hash of its type's QUALIFIED NAME, so its envelope says
        // `Sedulous.I18N.StringTable` and this build refuses it. Open question 5 decided a clean
        // break (no rename table), with the content re-stamped by the migration; until that runs,
        // the readers do it, as GUI.Fuzz.Tests and Runtime.Tests already do.
        string text = ReadText(Strings).Replace(
            TypeId.Of("Sedulous.I18N.StringTable").ToString(CultureInfo.InvariantCulture),
            StringTable.TypeId.ToString(CultureInfo.InvariantCulture),
            StringComparison.Ordinal);
        XmlDocument document = new XmlDocument();
        if ((text.Length == 0) || (document.Parse(text) != XmlResult.Ok))
        {
            Console.Error.WriteLine("GUISandbox: the string table did not load");
            return;
        }

        XmlSerializer reader = new XmlSerializer(document);
        m_strings.Serialize(reader);
        if (!reader.IsPayloadOk)
        {
            Console.Error.WriteLine("GUISandbox: the string table did not read");
            return;
        }

        m_localization.AddTable(m_strings);
        m_gui!.Localization = m_localization;
        SetLanguage(m_startLanguage);
    }

    /// The GUI's language: a locale, or "pseudo" (English pseudolocalized).
    private void SetLanguage(string locale)
    {
        bool pseudo = locale == "pseudo";
        PseudoOptions options = new PseudoOptions
        {
            Enabled = pseudo,
        };

        // Rich-text tags and bindings stay as they are.
        options.Untouched.Add(new UntouchedSpan("[", "]"));
        options.Untouched.Add(new UntouchedSpan("{{", "}}"));
        m_localization.SetPseudolocalization(options);
        m_localization.SetLanguage(pseudo ? "en" : locale);
        m_gui!.Announce(m_localization.Text("lang.changed"));
    }

    private void SetPageDirection(Node.LayoutDirection direction)
    {
        foreach (Page page in m_pages)
        {
            if (page.Id == "language")
            {
                page.Node!.SetLayoutDirection(direction);
            }
        }
    }

    private void LoadFonts()
    {
        // Roboto in coverage atlases (a size baked on first use), Lilita as one distance-field
        // bake drawn crisp at any size, whose field text effects read (12 texels: effects reach 6
        // past the edge at the bake size).
        FontLoadOptions roboto = FontLoadOptions.ExtendedLatin();
        roboto.PixelHeight = 16.0f;

        // Latin Extended-A too: European languages, and pseudolocalized text.
        roboto.LastCodepoint = 0x17F;
        _ = m_fontService!.LoadFont("Roboto", DataFile(Roboto), roboto);
        m_font = m_fontService.GetFont("Roboto", 16.0f);
        DistanceFieldFonts.Initialize();
        FontLoadOptions lilita = FontLoadOptions.DistanceField();
        lilita.PixelHeight = 48.0f;
        lilita.DistanceFieldRange = 12.0f;
        if (m_fontService.LoadFont("Lilita", DataFile(Lilita), lilita) != FontLoadResult.Success)
        {
            Console.Error.WriteLine("GUISandbox: the Lilita face did not load");
        }

        // DejaVu Sans Mono for Arabic: Latin, Greek, Cyrillic, Hebrew and Arabic, and the joined
        // forms HarfBuzz reaches from them.
        FontLoadOptions dejavu = FontLoadOptions.ExtendedLatin();
        dejavu.PixelHeight = 16.0f;
        dejavu.LastCodepoint = 0x6FF;
        dejavu.AtlasWidth = 2048;
        dejavu.AtlasHeight = 2048;
        if (m_fontService.LoadFont("DejaVu", DataFile(DejaVu), dejavu) != FontLoadResult.Success)
        {
            Console.Error.WriteLine("GUISandbox: the DejaVu face did not load");
        }
    }

    /// A sheet's @font-face: the file under the data folder, into the font service under the
    /// face's name, in coverage atlases as Roboto's are.
    private bool LoadFontFace(ReadOnlySpan<char> face, ReadOnlySpan<char> source)
    {
        FontLoadOptions options = FontLoadOptions.ExtendedLatin();
        options.PixelHeight = 16.0f;
        options.LastCodepoint = 0x17F;
        string name = face.ToString();
        string path = source.ToString();
        if (m_fontService!.LoadFont(name, DataFile(path), options) == FontLoadResult.Success)
        {
            return true;
        }

        Console.Error.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"GUISandbox: the @font-face {name} ({path}) did not load"));
        return false;
    }

    /// The game menu's folder under the data root.
    private const string MenuDir = "Samples/UI/showcase/";

    /// A path under the data folder.
    private string DataFile(string relative) => DataRoot.DataPath(m_dataRoot, relative);

    /// The text of a file under the data folder or a plugin's data laid over it; empty when it
    /// does not read. The mount hands back bytes, which the data's own UTF-8 is.
    private string ReadText(string relative)
    {
        CoreIO.IStream? stream = m_dataFileSystem?.Open(relative, CoreIO.FileMode.Read);
        if (stream == null)
        {
            return string.Empty;
        }

        try
        {
            long length = System.Math.Max(stream.Size(), 0);
            byte[] bytes = new byte[length];
            int read = (length == 0) ? 0 : stream.Read(bytes);
            return Encoding.UTF8.GetString(bytes, 0, System.Math.Max(read, 0));
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }

    /// A tree from markup, its `{{name}}` values bound to the GUI's data; null when it does not
    /// load.
    private Node? LoadMarkup(string text)
    {
        MarkupLoader loader = new MarkupLoader(m_gui!.ElementSet, null, m_fontService);
        loader.SetDataModel(m_gui.Data);
        return loader.LoadFromString(text);
    }

    private void BuildSandbox()
    {
        m_root = new SceneRoot(m_gui!)
        {
            DisplayScale = (m_window != null) ? m_window.ContentScale : 1.0f,
            ViewportSize = new Float2(m_width, m_height),
        };

        m_shellNode = LoadMarkup(ReadText(SandboxDir + "shell.xml"));
        if (m_shellNode == null)
        {
            Console.Error.WriteLine("GUISandbox: the shell did not load");
            return;
        }

        _ = m_root.AddChild(m_shellNode);
        m_toasts = new ToastHost();
        _ = m_shellNode.AddChild(m_toasts);
        m_header = FindById(m_shellNode, "header");
        m_body = FindById(m_shellNode, "body");
        m_sidebar = FindById(m_shellNode, "sidebar");
        m_content = ById<ScrollView>(m_shellNode, "content");
        m_themeToggle = ById<Button>(m_shellNode, "theme-toggle");

        LoadPages();
        FillNativeHosts();
        WirePageScripts();
        foreach (Page page in m_pages)
        {
            if (page.Id != "stress")
            {
                continue;
            }

            m_stress = new StressPage(m_font);
            m_stress.SetLoad(m_stressLoad);
            m_stress.Attach(page.Node!);
        }

        // The shell's commands; the sidebar's buttons are bound to page.<id>, the header's to the
        // theme.
        m_root.OnCommand("theme.toggle", (ref CommandEvent e) => ToggleTheme());
        m_root.OnCommand("demo.window", (ref CommandEvent e) => OpenWindow());
        m_root.OnCommand("demo.message", (ref CommandEvent e) => ShowMessage());

        // The game-menu page's button.
        m_root.OnCommand("showcase.open", (ref CommandEvent e) => OpenMenu());
        m_root.OnCommand("debug.layout", (ref CommandEvent e) =>
        {
            m_layoutOverlay = !m_layoutOverlay;
            ApplyDebugOverlay();
        });

        m_root.OnCommand("debug.input", (ref CommandEvent e) =>
        {
            m_inputOverlay = !m_inputOverlay;
            ApplyDebugOverlay();
        });

        _ = m_gui!.Keymap.Bind("f9", "debug.layout");
        _ = m_gui.Keymap.Bind("f8", "debug.input");
        m_root.OnCommand("inspector.toggle", (ref CommandEvent e) => ToggleInspector());

        // The Language and direction page's.
        m_root.OnCommand("lang.en", (ref CommandEvent e) => SetLanguage("en"));
        m_root.OnCommand("lang.pseudo", (ref CommandEvent e) => SetLanguage("pseudo"));
        m_root.OnCommand("lang.ar", (ref CommandEvent e) => SetLanguage("ar"));
        m_root.OnCommand("dir.language", (ref CommandEvent e) => SetPageDirection(Node.LayoutDirection.Inherit));
        m_root.OnCommand("dir.ltr", (ref CommandEvent e) => SetPageDirection(Node.LayoutDirection.LeftToRight));
        m_root.OnCommand("dir.rtl", (ref CommandEvent e) => SetPageDirection(Node.LayoutDirection.RightToLeft));
        m_root.OnCommand("files.more", (ref CommandEvent e) => CountFiles(1));
        m_root.OnCommand("files.fewer", (ref CommandEvent e) => CountFiles(-1));
        _ = m_gui.Keymap.Bind("ctrl-shift-i", "inspector.toggle");

        // The Code page's editors: VS Code's keys.
        Coding.BindCodeEditorKeys(m_gui.Keymap);
        m_root.DebugFont = m_font;
        ApplyDebugOverlay();

        m_styles!.FontService = m_fontService;
        m_styles.SetFontFaceLoader(LoadFontFace);

        // A rich text's own faces.
        m_gui.FontService = m_fontService;
        m_resources = new VfsResourceProvider(m_dataFileSystem!);
        m_styles.ResourceProvider = m_resources;
        m_gui.ResourceProvider = m_resources;
        ApplySandboxSheet();
        if (m_lightAtStart)
        {
            ToggleTheme();
        }

        ShowPage(m_startPage);

        if (m_openInspector)
        {
            ToggleInspector();
        }

        BuildMenu();
        if (m_openMenuAtStart)
        {
            OpenMenu();
        }

        // Tooltips are the GUI's own.
        m_root.EventDispatcher!.TooltipDelay = 0.4f;
    }

    /// The Language page's count of files, moved by `by` (never below none).
    private void CountFiles(int by)
    {
        DataModel data = m_gui!.Data;
        _ = GuiValue.TryNumber(data.Peek("files"), out double files);
        _ = data.Set("files", System.Math.Max(0, (int)files + by));
    }

    private void LoadPages()
    {
        // The pages are what the sidebar names: each button bound to page.<id>.
        List<Node> buttons = [];
        if (m_sidebar != null)
        {
            CollectCommands(m_sidebar, PageCommand, buttons);
        }

        foreach (Node button in buttons)
        {
            Page page = new Page
            {
                Id = button.Command[PageCommand.Length..],
                NavButton = button,
            };

            string xml = string.Create(
                CultureInfo.InvariantCulture, $"{SandboxDir}pages/{page.Id}.xml");
            Node? node = LoadMarkup(ReadText(xml));
            if (node == null)
            {
                Console.Error.WriteLine(string.Create(
                    CultureInfo.InvariantCulture, $"GUISandbox: page {xml} did not load"));
                continue;
            }

            // Out of the layout until shown.
            node.Displayed = false;
            _ = m_content!.AddChild(node);
            page.Node = node;
            page.Sheet = ReadText(string.Create(
                CultureInfo.InvariantCulture, $"{SandboxDir}pages/{page.Id}.css"));
            if (page.Id == "stress")
            {
                // A large sheet's many rules.
                System.Text.StringBuilder rules = new System.Text.StringBuilder(page.Sheet);
                StressPage.Rules(1000, rules);
                page.Sheet = rules.ToString();
            }

            string command = string.Create(
                CultureInfo.InvariantCulture, $"{PageCommand}{page.Id}");
            string id = page.Id;
            m_root!.OnCommand(command, (ref CommandEvent e) => ShowPage(id));
            m_pages.Add(page);
        }
    }

    private void ApplySandboxSheet()
    {
        // The built-in theme for the widgets (the user agent's), the sandbox's look over it, and
        // each page's own sheet over that, styling its page alone.
        string theme = string.Create(
            CultureInfo.InvariantCulture,
            $"{Theme.DefaultThemeCSS}\n{Docking.DockingSheetCSS()}\n{Toolkit.ToolkitSheetCSS()}\n{Coding.CodeSheetCSS()}");
        StyleSheet userAgent = new StyleSheet();
        CSSParser.Parse(theme, "theme", userAgent);
        m_styles!.UserAgentSheet = userAgent;
        string path = SandboxDir + "sandbox.css";
        StyleSheet sandbox = new StyleSheet();
        CSSParser.Parse(ReadText(path), path, sandbox);
        m_styles.StyleSheet = sandbox;
        foreach (Page page in m_pages)
        {
            if (page.Node == null)
            {
                continue;
            }

            StyleSheet sheet = new StyleSheet();
            CSSParser.Parse(
                page.Sheet,
                string.Create(CultureInfo.InvariantCulture, $"pages/{page.Id}.css"),
                sheet);
            m_styles.SetSubtreeSheet(page.Node, sheet);
        }
    }

    /// The layout overlay (F9) and the input overlay (F8) on the root.
    private void ApplyDebugOverlay()
    {
        DebugOverlay overlay = m_layoutOverlay ? DebugOverlay.Layout : default;
        if (m_inputOverlay)
        {
            DebugOverlay input = DebugOverlay.Input;
            overlay.FocusPath = input.FocusPath;
            overlay.TabOrder = input.TabOrder;
            overlay.Navigation = input.Navigation;
            overlay.Pointer = input.Pointer;
            overlay.RedrawFlash = input.RedrawFlash;
        }

        if (m_root != null)
        {
            m_root.DebugOverlay = overlay;
        }
    }

    // === Running ===

    private void ShowPage(string id)
    {
        foreach (Page page in m_pages)
        {
            bool shown = page.Id == id;
            page.Node!.Displayed = shown;
            if (page.NavButton is UIWidget button)
            {
                if (shown)
                {
                    button.AddClass("current");
                }
                else
                {
                    button.RemoveClass("current");
                }
            }
        }

        m_current = id;
        if ((m_stress != null) && (id == "stress") && !m_stress.IsBuilt)
        {
            // Built when first shown: the other pages start fast.
            m_stress.Build(m_stressLoad);
        }

        if (m_content != null)
        {
            m_content.ScrollOffset = new Float2(0.0f, 0.0f);
        }
    }

    private void ToggleTheme()
    {
        m_light = !m_light;
        if (m_shellNode is UIWidget shellWidget)
        {
            if (m_light)
            {
                shellWidget.AddClass("light");
            }
            else
            {
                shellWidget.RemoveClass("light");
            }
        }

        if (m_themeToggle != null)
        {
            m_themeToggle.Text = m_light ? "Dark theme" : "Light theme";
        }

        // The theme's light tokens come from its own media query: the GUI says the user's scheme.
        m_gui!.DarkScheme = !m_light;
    }

    // === The game menu ===

    /// Loads the menu over the shell, hidden until it opens: its markup, its own sheet, the watch
    /// on `quit` that takes the player back, its input map and prompts, and ShowcaseMenu, which
    /// does what menu.as did.
    private void BuildMenu()
    {
        Node? menu = LoadMarkup(ReadText(MenuDir + "menu.xml"));
        if (menu == null)
        {
            Console.Error.WriteLine("GUISandbox: the game menu did not load");
            return;
        }

        // Over the shell, last of the root's children; not shown until it opens. Its sheet styles
        // it alone, as a page's does.
        menu.Displayed = false;
        _ = m_root!.AddChild(menu);
        m_menu = menu;
        string css = MenuDir + "menu.css";
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(ReadText(css), css, sheet);
        m_styles!.SetSubtreeSheet(menu, sheet);

        // Leave: the menu fades out, then the sandbox comes back.
        DataModel model = m_gui!.Data;
        _ = menu.Bind(() =>
        {
            if ((model.Get("quit") is bool quit) && quit && (m_menuLeaveAt < 0.0f))
            {
                m_menuLeaveAt = m_totalTime + 0.7f;
            }
        });

        // Its actions, as a game's input map would give them: its prompts show their controls for
        // the device in hand.
        Diligent.Input.InputMap actions = new Diligent.Input.InputMap();
        Diligent.Input.ActionSet game = new Diligent.Input.ActionSet { Name = "Game" };
        Diligent.Input.InputAction pause = new Diligent.Input.InputAction { Name = "pause" };

        // `new`, not `default`: a Binding's fields are initialised (Device is -1, any pad).
        Diligent.Input.Binding escape = new Diligent.Input.Binding
        {
            Source = Diligent.Input.BindingSource.Key,
            Code = (uint)Diligent.Shell.KeyCode.Escape,
        };
        pause.Bindings.Add(escape);
        Diligent.Input.Binding start = new Diligent.Input.Binding
        {
            Source = Diligent.Input.BindingSource.GamepadButton,
            Code = (uint)Diligent.Shell.GamepadButton.Start,
        };
        pause.Bindings.Add(start);
        game.Actions.Add(pause);
        actions.Sets.Add(game);
        m_menuInput.SetMap(actions);
        m_menuPrompts.SetRuntime(m_menuInput);
        m_menuPrompts.Install(m_gui);
        m_showcase = new ShowcaseMenu(m_gui, m_root, menu);
    }

    /// The menu opens over the shell: a modal layer, drawn over it, the shell inert below it, the
    /// focus inside it and given back on close; Escape is its own (a manual layer: nothing closes
    /// it but it).
    private void OpenMenu()
    {
        if ((m_menu == null) || m_showingMenu || (m_showcase == null))
        {
            return;
        }

        m_showingMenu = true;
        m_menuLeaveAt = -1.0f;
        _ = m_gui!.Data.Set("quit", false);
        m_menu.Displayed = true;
        PopupOptions options = new PopupOptions
        {
            Kind = PopupKind.Manual,
            Modal = true,
            TakesFocus = true,

            // Back in its place when it closes, to open again.
            ReturnHome = true,
        };
        m_root!.EventDispatcher!.OpenPopup(m_root, m_menu, options);
        if (!m_showcase.Begin())
        {
            // Nothing to drive: it closes again rather than sit there inert.
            CloseMenu();
            return;
        }

        m_menuWantsUpdate = true;
    }

    private void CloseMenu()
    {
        if (!m_showingMenu)
        {
            return;
        }

        m_showingMenu = false;
        m_menuLeaveAt = -1.0f;
        _ = m_gui!.Data.Set("quit", false);
        if (m_menu != null)
        {
            _ = m_root!.EventDispatcher!.ClosePopup(m_menu);
            m_menu.Displayed = false;
        }

        // Where the player left from.
        FindById(m_shellNode, "nav-game-menu")?.FocusElement();
    }

    /// The menu's frame: --menu-call once it has been up a few frames, then its own update while it
    /// asks for one or input arrived, and the leave when its fade is done.
    private void UpdateMenu()
    {
        if (m_showcase == null)
        {
            return;
        }

        // --menu-call: once the menu has been up a few frames, as a click would come.
        if ((m_menuCall.Length != 0) && (m_frames == 10))
        {
            if (!m_showcase.Call(m_menuCall))
            {
                Console.Error.WriteLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"GUISandbox: the game menu has no {m_menuCall}()"));
            }

            m_menuWantsUpdate = true;
        }

        // Its update runs while it asks, and on a frame with input; an idle menu does nothing. The
        // Beef skipped a script call here; this skips the same work.
        bool input = (m_shell?.Input != null) && !m_shell.Input.Events.IsEmpty;
        if (m_menuWantsUpdate || input)
        {
            m_menuWantsUpdate = m_showcase.Update(m_deltaTime);
        }

        if ((m_menuLeaveAt >= 0.0f) && (m_totalTime >= m_menuLeaveAt))
        {
            CloseMenu();
        }
    }

    private void LayOutShell()
    {
        // The shell fills the window: the header across the top, the sidebar down the left, the
        // page's scroller the rest.
        Float2 size = m_root!.Size;
        if (m_shellNode != null)
        {
            m_shellNode.Size = size;
        }

        if (m_header != null)
        {
            m_header.Size = new Float2(size.X, HeaderHeight);
        }

        Float2 body = new Float2(size.X, CoreMath.Max(0.0f, size.Y - HeaderHeight));
        if (m_body != null)
        {
            m_body.Size = body;
        }

        if (m_sidebar != null)
        {
            m_sidebar.Size = new Float2(SidebarWidth, body.Y);
        }

        if (m_content != null)
        {
            m_content.Size = new Float2(
                CoreMath.Max(0.0f, body.X - SidebarWidth), body.Y);
        }

        if (m_menu != null)
        {
            // The game menu's layers fill the window too.
            m_menu.Position = new Float2(0.0f, 0.0f);
            m_menu.Size = size;
            for (int i = 0; i < m_menu.ChildCount; i++)
            {
                m_menu.GetChildAt(i)!.Size = size;
            }
        }
    }

    /// The inspector's pane width in device pixels (0 while it is closed).
    private float InspectorPixels => m_inspectorOpen
        ? (m_inspectorWidth * ((m_window != null) ? m_window.ContentScale : 1.0f))
        : 0.0f;

    /// The panes' regions in the window: the root on show, and the inspector's pane at its right.
    private void Layout()
    {
        if ((m_guiHost == null) || (m_guiHost.WindowFor(m_root!) == null))
        {
            return;
        }

        float pane = InspectorPixels;
        m_guiHost.SetPaneRegion(
            m_root!, new Rectangle(0.0f, 0.0f, m_width - pane, m_height));
        if (m_inspectorOpen)
        {
            m_guiHost.SetPaneRegion(
                m_inspector!.Root, new Rectangle(m_width - pane, 0.0f, pane, m_height));
        }

        // The roots at this frame's size: the shell is laid out from it.
        m_guiHost.SizePanes();
    }

    /// Before the host routes the frame's input: the boundary between the root on show and the
    /// pane.
    private void RouteInput()
    {
        if ((m_shell == null) || (m_shell.Input == null))
        {
            return;
        }

        _ = ResizeInspector(m_shell.Input);
        Layout();
    }

    /// The boundary between the root on show and the pane: on it the cursor shows the resize
    /// arrows, pressed it drags the pane's width (neither root sees the pointer meanwhile). True
    /// while it has the pointer.
    private bool ResizeInspector(IInputManager input)
    {
        if (!m_inspectorOpen || (input.Mouse == null))
        {
            m_resizingInspector = false;
            m_overInspectorEdge = false;
            return false;
        }

        // The window's, in its pixels.
        IMouse mouse = input.Mouse;
        float scale = (m_window != null) ? m_window.ContentScale : 1.0f;
        float edge = m_width - InspectorPixels;
        bool near = (CoreMath.Abs(mouse.X - edge) <= (4.0f * scale)) && (mouse.Y >= 0.0f)
            && (mouse.Y < m_height);
        if (!m_resizingInspector && near
            && mouse.IsButtonPressed(Diligent.Shell.MouseButton.Left))
        {
            m_resizingInspector = true;
        }

        if (m_resizingInspector)
        {
            if (!mouse.IsButtonDown(Diligent.Shell.MouseButton.Left))
            {
                m_resizingInspector = false;
            }
            else
            {
                // The pane's width follows the pointer, leaving the root on show some room.
                float widest = CoreMath.Max(260.0f, (m_width / scale) - 240.0f);
                m_inspectorWidth = CoreMath.Clamp(
                    (m_width - mouse.X) / scale, 260.0f, widest);
            }
        }

        bool over = m_resizingInspector || near;
        if (over != m_overInspectorEdge)
        {
            m_overInspectorEdge = over;

            // The boundary's highlight.
            m_root!.Invalidate();
            if (!over)
            {
                // The GUI's cursors take the pointer back.
                m_guiHost!.ResetCursors();
            }
        }

        if (over)
        {
            mouse.SetCursor(CursorType.ResizeEW);
        }

        return m_resizingInspector;
    }

    /// The pointer as the host would give a pane: true when the sandbox takes it first (the
    /// inspector picking, the boundary held, a --keys script driving the pointer).
    private bool FilterPointer(SceneRoot pane, InputSurface surface)
    {
        // While the boundary has the pointer, neither root sees it.
        if (m_resizingInspector)
        {
            return true;
        }

        if (pane != m_root)
        {
            return false;
        }

        if (m_inspectorOpen && m_inspector!.Picking)
        {
            // Picking: the pointer over the root on show goes to the inspector, not to it.
            IMouse? mouse = surface.Mouse;
            if (surface.MouseActive && (mouse != null))
            {
                m_inspector.PickHover(new Float2(mouse.X, mouse.Y));
                if (mouse.ScrollY != 0.0f)
                {
                    m_inspector.PickWheel(mouse.ScrollY);
                }

                if (mouse.IsButtonPressed(Diligent.Shell.MouseButton.Left))
                {
                    m_inspector.PickClick();
                }
            }

            return true;
        }

        // A --keys script owns the pointer: the desk's mouse would move it back.
        return m_keys.Length != 0;
    }

    private void ToggleInspector()
    {
        m_inspector ??= new Diligent.GUI.Inspector.Inspector(m_gui!, m_fontService);
        m_inspectorOpen = !m_inspectorOpen;
        if (m_inspectorOpen)
        {
            m_inspector.Inspect(m_root, m_styles);
        }
        else
        {
            m_inspector.Picking = false;
        }

        // A pane of the window at the right (once the window has the root: at start, OnStartup
        // adds it).
        if ((m_guiHost != null) && (m_guiHost.WindowFor(m_root!) != null))
        {
            if (m_inspectorOpen)
            {
                m_guiHost.AddPane(
                    m_mainWindow!, m_inspector.Root, default, m_inspector.Styles);
            }
            else
            {
                m_guiHost.RemovePane(m_inspector.Root);
            }

            Layout();
        }

        m_root!.Invalidate();
    }

    private void Exit() => m_host?.RequestExit(0);

    /// F12: the next frame, to &lt;user data&gt;/screenshots.
    private void RequestScreenshot()
    {
        string directory = SystemPaths.GetUserDataDirectory() + "/screenshots";
        if (!CoreIO.FileSystem.CreateDirectory(directory))
        {
            Console.Error.WriteLine("GUISandbox: could not create the screenshots directory");
            return;
        }

        m_screenshotSerial++;
        m_screenshot.Request(string.Create(
            CultureInfo.InvariantCulture,
            $"{directory}/gui-sandbox-{DateTime.Now.Ticks}-{m_screenshotSerial}.png"));
    }

    /// A screenshot recorded last frame: once the GPU has run it (a one-off, so wait for all),
    /// map, write, and honour --screenshot-exit.
    private void FinishScreenshot()
    {
        if (!m_screenshot.Recorded)
        {
            return;
        }

        m_device!.WaitIdle();
        Diligent.Imaging.Image written = new Diligent.Imaging.Image();
        if (m_screenshot.Complete(m_device, written).IsOk)
        {
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"GUISandbox: screenshot written to {m_screenshot.Path}"));
        }

        if (m_screenshotExitPending)
        {
            Exit();
        }
    }

    /// A page of the sandbox: what the sidebar names.
    private sealed class Page
    {
        public string Id { get; set; } = string.Empty;

        /// In the content scroller.
        public Node? Node { get; set; }

        /// In the sidebar.
        public Node? NavButton { get; set; }

        /// Its .css, which styles it alone.
        public string Sheet { get; set; } = string.Empty;
    }
}
