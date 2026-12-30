using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Engine.Input;
using Diligent.Engine.Render;
using Diligent.Engine.Scenes;
using Diligent.Fonts;
using Diligent.Fonts.Bidi;
using Diligent.Fonts.HarfBuzz;
using Diligent.Fonts.Resource;
using Diligent.Fonts.TrueType;
using Diligent.GUI;
using Diligent.GUI.Resources;
using Diligent.Input;
using Diligent.Resource;
using Diligent.Run;
using Diligent.Runtime;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.VFS;

using static Diligent.Profiling.GlobalProfiler;

namespace Diligent.Engine.GUI;

/// The engine's GUI on Diligent.GUI: every game's interface.
///
/// One GUIContext and style manager for the application, the GUI's built-in theme under the game's
/// sheets (a list, in order, each an @import of its guid), and the fonts; a screen tier (a root
/// holding the gamekit's screen stack and an overlay layer above it, outside any scene, so it
/// survives a scene swap) and a scene tier (a root per scene, drawn wherever the scene renders);
/// both drawn into the engine's overlay passes through GUI.Hosting's GuiPassRenderer
/// (GuiSubsystem.Draw.cs). A sheet or document whose cooked product changes restyles the GUI (hot
/// reload). The GUI ticks on unscaled time (menus move while the game is paused), so its work is in
/// BeginFrame.
///
/// The game's screen: the screen tier lays out at the game's render resolution and draws, at the
/// target's own, into the rectangle that size is fitted into, turned when the game's orientation is
/// not the target's, as the game's image is. With run screens on (the editor), each run (a Game
/// tab's game) has a screen tier of its own, drawn for its tab (SetRenderRun); the overlay layer
/// stays on the shared tier above it.
///
/// The components live (GuiSubsystem.Components.cs, GuiSubsystem.Textures.cs): a canvas's document
/// in its scene's root or a texture of its own, a billboard over its entity, a world panel on its
/// entity's sprite, each in line with its component every frame.
///
/// The input (GuiSubsystem.Input.cs): the engine's active input source into one root a frame
/// through GUI.Shell's bridge, the action layer told what the GUI took.
///
/// THE SCRIPT FACADES ARE GONE. The Beef offered a `GuiFacade` on the application's services and
/// one per run, each resolving `Gui.Root()` to that run's screen tier, because a script could
/// reach the engine only through a service object; its components named their trees through a
/// `Root()` the surface could see. There is no script surface here, and native code asks the
/// subsystem for the root or the stack it wants (ScreenRootFor, ScreensFor, each taking the run),
/// which is the same binding without the object in between. The per-run TIERS stay, and so does
/// their lifecycle: a run's tier goes with its session.
public sealed partial class GuiSubsystem : Subsystem, ISceneObserver, IRunListener, IDisposable
{
    /// The built-in font, carried in this assembly: every host has it, an exported game's player
    /// included, whose data folder holds only the shader pack. A project that names no default
    /// font draws its text with it, as the editor always did.
    private const string BuiltInFont = "Diligent.Engine.GUI.Roboto-Regular.ttf";

    /// The project's earlier services, kept to the end: a label measured with one holds its
    /// CachedFont (borrowed) until it is styled again, so freeing the service at once left those
    /// labels pointing at freed fonts (a cook finishing mid-play sets the fonts again).
    private readonly List<ResourceFontService> m_retiredFonts = [];

    private readonly List<Font> m_otherFonts = [];
    private readonly List<Guid> m_sheets = [];

    /// A tier per run, with run screens on.
    private readonly List<GuiScreenTier> m_runTiers = [];

    private readonly List<RunId> m_runsEndedInPump = [];
    private readonly List<GuiSceneTier> m_sceneTiers = [];

    /// The roots of their own a render-texture canvas and a world panel draw in.
    private readonly List<GuiTextureRoot> m_textureRoots = [];

    /// The shared tier.
    private readonly GuiScreenTier m_screen = new GuiScreenTier();

    private readonly GUIContext m_context = new GUIContext();
    private readonly StyleManager m_styles = new StyleManager();
    private readonly GuiResourceProvider m_resources = new GuiResourceProvider();

    /// The game kit's prompts, installed on the GUI's context: they read m_promptRuntime (else the
    /// input subsystem's), told again when its bindings' version moves.
    private readonly InputPrompts m_prompts = new InputPrompts();

    /// BORROWED from the application: the VG shaders come from it.
    private readonly IFileSystem? m_dataFileSystem;

    /// The built-in font; the project's, when it names a default.
    private TrueTypeFontService? m_fonts;
    private ResourceFontService? m_projectFonts;

    /// BORROWED: the resource manager's cache keeps the products alive.
    private Font? m_defaultFont;

    private ulong m_sheetGeneration;

    /// Set while the input pump dispatches; runs a handler ended meanwhile, their screens removed
    /// when it returns.
    private bool m_pumpingInput;

    // The size screens are written for (SetScreenReference); zero: none.
    private Float2 m_screenReference = Float2.Zero;

    private bool m_runScreens;

    /// The run whose tier the next screen overlay draws under the shared one's, by id; nought for
    /// none.
    private RunId m_renderRun;

    /// BORROWED: the runs subscribed to, from OnReady to OnShutdown.
    /// The application's own GUI, for code outside every run; a run is given its own as it is
    /// created. Made here because the subsystem is what it reads through, and it never changes.
    private readonly RunGui m_serviceGui;

    private IRunManager? m_runManager;

    /// The shared tier's overlay layer.
    private UIWidget? m_overlay;

    /// The touch controls' guide, beneath the shared tier's screens.
    private GuiTouchGuide? m_touchGuide;

    /// A finger has touched the screen: the guide shows.
    private bool m_touchSeen;

    /// The last pump's back button, handled by nothing.
    private bool m_backUnhandled;

    /// The GUI input reaches is editing text, as of the last input pump.
    private bool m_textWanted;

    /// Counts BeginFrames; RenderTextures runs once a frame by it.
    private ulong m_frameSerial;

    /// The frame RenderTextures last ran in.
    private ulong m_texturesSerial = ulong.MaxValue;

    private GuiRenderState? m_renderState;

    /// BORROWED peers; null in a headless context.
    private RenderSubsystem? m_render;
    private InputSubsystem? m_input;

    /// BORROWED: the host's, outliving its use here (null: the input subsystem's own).
    private ActionRuntime? m_promptRuntime;

    /// The runtime the prompts read now, and its bindings' version they last saw.
    private ActionRuntime? m_promptsRead;
    private ulong m_promptsVersion;

    /// BORROWED: the window whose platform text input follows the GUI's focus; null leaves it
    /// alone.
    private Diligent.Shell.IWindow? m_textInputTarget;

    /// The root input went to last, and the root a held press began in: BORROWED, each forgotten as
    /// its root goes (ForgetInputRoot).
    private SceneRoot? m_activeRoot;
    private SceneRoot? m_pressRoot;

    /// That press began over GUI that takes the pointer.
    private bool m_pressTaken;

    /// The GUI took the pointer this frame.
    private bool m_pointerTaken;

    /// Where a held press on a panel last was, in its pixels.
    private Float2 m_panelPoint = new Float2(0.0f, 0.0f);

    /// The frame's mouse steps in a mapped target's pixels.
    private readonly List<Diligent.Shell.MouseStep> m_mappedSteps =
        new List<Diligent.Shell.MouseStep>();

    /// The data mount is BORROWED for the subsystem's life: the VG shaders come from it.
    public GuiSubsystem(IFileSystem? dataFileSystem)
    {
        // No run: its accessors answer the shared tier, which is what ScreenRootFor does with none.
        m_serviceGui = new RunGui(this, null);
        m_dataFileSystem = dataFileSystem;
        m_context.ResourceProvider = m_resources;

        // The sheets' @import, url() and fonts.
        m_styles.ResourceProvider = m_resources;
        m_styles.SetFontFaceLoader(LoadFontFace);

        // A popup is styled before it is measured as it opens.
        m_context.StylePass = new Styling(m_styles);
    }

    /// Early in the frame, so a game's GUI sees the same frame; all work in BeginFrame.
    public override int UpdateOrder => -640;

    /// The GUI: its data, keymap, commands and resources. Named apart from what the subsystem's
    /// manager was called when it came, Context. The subsystem's.
    public GUIContext GuiContext => m_context;

    /// The style manager every root is styled through: the built-in theme, the game's sheets.
    public StyleManager Styles => m_styles;

    public GuiResourceProvider Resources => m_resources;

    /// The fonts the GUI's text draws with: the project's, else the built-in font.
    public IFontService? Fonts => (m_projectFonts != null) ? m_projectFonts : m_fonts;

    public IReadOnlyList<Guid> StyleSheets => m_sheets;

    /// How many times the game's sheets were applied (set, or a cooked product changed).
    public ulong SheetGeneration => m_sheetGeneration;

    /// The screen tier, outside any scene: its root, the gamekit's screen stack in it, and the
    /// overlay layer above the stack (a loading screen, a system menu). The subsystem's.
    public SceneRoot? ScreenRoot => m_screen.Root;

    public ScreenStack? Screens => m_screen.Screens;

    public bool HasScreenResolution => m_screen.HasResolution;

    /// Whether the back button (KeyCode.Back) was pressed in the last input pump and not handled:
    /// the GUI did not use it (no popup or dialog closed, no screen's `back` handler took it) and
    /// no action of the sets in effect binds it. A host on a platform with a back of its own hands
    /// it to the platform then (IShell.PassBackToPlatform).
    public bool BackUnhandled => m_backUnhandled;

    /// On: each run its own screen tier (the editor sets it once). Off (the player's): one.
    public bool RunScreens
    {
        get => m_runScreens;
        set => m_runScreens = value;
    }

    public int RunScreenCount => m_runTiers.Count;

    /// The overlay layer above every screen. The subsystem's.
    public UIWidget? OverlayLayer => m_overlay;

    /// Whether the GUI input reaches is editing text (a field has the focus), as of the last input
    /// pump: a host that owns the window's text input (the editor's Game tab) starts it.
    public bool WantsTextInput => m_textWanted;

    /// The touch controls' guide, beneath the shared tier's screens (tests). The subsystem's.
    public GuiTouchGuide? TouchGuide => m_touchGuide;

    public ActionRuntime? PromptRuntime =>
        (m_promptRuntime != null) ? m_promptRuntime : m_input?.Runtime;

    public InputPrompts Prompts => m_prompts;

    public int OverlayCount => (m_overlay != null) ? m_overlay.ChildCount : 0;

    /// Where a tier at `resolution` (none: 0 x 0), fitted by `fit` and held to `orientation`, draws
    /// on a `target`-sized target, inside `area` of it (the window's safe area: what a phone's bars
    /// and camera cutout leave; empty for the whole target). A tier with no resolution lays out at
    /// the area's size there.
    public static GuiScreenPlacement PlaceScreen(Float2 resolution, FitMode fit,
        ScreenOrientation orientation, Float2 target, Rectangle area = default)
    {
        GuiScreenPlacement place = new GuiScreenPlacement();
        if ((target.X <= 0.0f) || (target.Y <= 0.0f))
        {
            return place;
        }

        if ((area.Width <= 0.0f) || (area.Height <= 0.0f))
        {
            area = new Rectangle(0.0f, 0.0f, target.X, target.Y);
        }

        bool whole = (area.X == 0.0f) && (area.Y == 0.0f) && (area.Width == target.X)
            && (area.Height == target.Y);
        ContentRotation turn = ContentFit.TurnFor(orientation, area.Width, area.Height);
        bool hasResolution = (resolution.X > 0.0f) && (resolution.Y > 0.0f);
        if (!hasResolution && (turn == ContentRotation.None) && whole)
        {
            // The plain draw.
            return place;
        }

        bool swaps = (turn == ContentRotation.Quarter) || (turn == ContentRotation.ThreeQuarter);

        // The game's frame: its resolution, else the area's own pixels at the game's shape.
        Float2 size = new Float2(area.Width, area.Height);
        Float2 content = hasResolution
            ? resolution
            : (swaps ? new Float2(size.Y, size.X) : size);
        ContentFit placed = new ContentFit(area, content, hasResolution ? fit : FitMode.Stretch,
            turn);
        place.Fitted = true;
        place.Turn = turn;
        place.Rect = placed.DstRect();
        place.DrawSize = swaps
            ? new Float2(place.Rect.Height, place.Rect.Width)
            : new Float2(place.Rect.Width, place.Rect.Height);

        // Layout units per target pixel, down the game's height.
        float scale = placed.Scale().Y;
        place.DpiScale = (scale > 0.0f) ? (1.0f / scale) : 1.0f;

        // The root's pixels onto the rectangle's, turned as the game's image is.
        place.Transform = TurnedRootTransform(
            new Float2(place.Rect.Width, place.Rect.Height), place.DrawSize, turn);
        return place;
    }

    /// The placement PlaceScreen made in a `window`'s space, onto a target the window draws
    /// pre-rotated into (`preRotation`, ScreenOverlayView.PreRotation): its rectangle turned onto
    /// the target and its turn added to, so the screens land where the display shows them upright;
    /// a plain draw becomes the whole window turned. Unchanged when nothing is turned.
    public static GuiScreenPlacement PlaceOnTarget(GuiScreenPlacement place, Float2 window,
        ContentRotation preRotation)
    {
        if ((preRotation == ContentRotation.None) || (window.X <= 0.0f) || (window.Y <= 0.0f))
        {
            return place;
        }

        GuiScreenPlacement turned = place;

        // A plain draw covers the whole window at its own size.
        if (!turned.Fitted)
        {
            turned.Fitted = true;
            turned.Rect = new Rectangle(0, 0, window.X, window.Y);
            turned.DrawSize = window;
            turned.DpiScale = 1.0f;
        }

        turned.Rect = ContentFit.TurnRectangle(turned.Rect, preRotation, window);
        turned.Turn = ContentFit.AddTurns(turned.Turn, preRotation);
        turned.Transform = TurnedRootTransform(
            new Float2(turned.Rect.Width, turned.Rect.Height), turned.DrawSize, turned.Turn);
        return turned;
    }

    /// The GUI with a reference added for the caller, which releases it.
    ///
    /// THE BEEF'S ContextRef: the context was reference counted and a host that kept it added one.
    /// It is the same object either way, so this is GuiContext with the name the hosts call.
    public GUIContext ContextRef() => m_context;

    /// The project's fonts (defaultUiFontId, uiFontIds): the default and the others, each a family
    /// a label picks by `font-family`. Without a default the built-in font serves (the others wait
    /// for one). The products are BORROWED; `owners` keep them loaded (each a ResourceHold the
    /// caller made from the font's handle), the service made from them taking a reference to each
    /// for as long as it lives.
    public void SetFonts(Font? defaultFont, ReadOnlySpan<Font?> others,
        ReadOnlySpan<ResourceHold?> owners = default)
    {
        // The same fonts again (the editor sets them after every cook): nothing to change.
        if (ReferenceEquals(defaultFont, m_defaultFont) && SameFonts(others))
        {
            return;
        }

        m_defaultFont = defaultFont;
        m_otherFonts.Clear();
        foreach (Font? font in others)
        {
            if (font != null)
            {
                m_otherFonts.Add(font);
            }
        }

        ResourceFontService? was = m_projectFonts;
        m_projectFonts = null;
        if (m_defaultFont != null)
        {
            m_projectFonts = new ResourceFontService();
            foreach (ResourceHold? owner in owners)
            {
                m_projectFonts.Hold(owner);
            }

            m_projectFonts.AddFont(m_defaultFont);
            m_projectFonts.SetDefaultFamily(m_defaultFont.Family);
            foreach (Font font in m_otherFonts)
            {
                m_projectFonts.AddFont(font);
            }
        }
        else if (m_otherFonts.Count != 0)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"GUI: {m_otherFonts.Count} GUI font(s) wait for a default font");
        }

        // Everything that measures or draws text from now on asks the new service; every root
        // measures again.
        IFontService? fonts = Fonts;
        m_context.FontService = fonts;
        m_styles.FontService = fonts;

        // The default family is the new service's.
        ApplyUserAgentSheet();
        m_renderState?.Renderer?.SetFontService(fonts);

        // The old service is kept (m_retiredFonts): a label holds its fonts until it is styled
        // again.
        if (was != null)
        {
            m_retiredFonts.Add(was);
        }

        // Every root styled again, so each label takes its font from the new service, and measured.
        if (m_screen.Root != null)
        {
            Restyle(m_screen.Root);
        }

        foreach (GuiScreenTier tier in m_runTiers)
        {
            Restyle(tier.Root!);
        }

        foreach (GuiSceneTier tier in m_sceneTiers)
        {
            Restyle(tier.Root!);
        }

        foreach (GuiTextureRoot root in m_textureRoots)
        {
            Restyle(root.Root!);
        }
    }

    /// Where asset guids resolve (the application's resource manager); null resolves nothing.
    /// Borrowed.
    public void SetResourceManager(ResourceManager? resources)
    {
        m_resources.SetResourceManager(resources);

        // The sheets resolve in the new project (or not at all).
        ApplySheets();
    }

    /// The game's sheets, over the built-in theme, each over the ones before it (a game's own over
    /// a shared one). Re-read when one's cooked product changes. Nil guids are left out.
    public void SetStyleSheets(ReadOnlySpan<Guid> sheets)
    {
        m_sheets.Clear();
        foreach (Guid sheet in sheets)
        {
            if (sheet != Guid.Empty)
            {
                m_sheets.Add(sheet);
            }
        }

        ApplySheets();
    }

    /// The screen tier at the game's render resolution, fitted into its target by `fit`, its text
    /// crisp at the target's resolution; nought on either axis: the target's own size.
    public void SetScreenResolution(uint width, uint height, FitMode fit) =>
        ApplyResolution(m_screen, width, height, fit);

    /// The size the screen tier's screens are written for, every tier's (nought on either axis:
    /// none). A tier is scaled uniformly by how many times the reference fits its frame (the target,
    /// or the render resolution where the game has one), so a screen written in px follows the
    /// window as a reference-resolution canvas does; the frame's extra on its longer side widens
    /// the layout rather than leaving bars, since nothing lies behind a screen. Its text and
    /// drawables are drawn at the scale, crisp at the target's pixels.
    public void SetScreenReference(uint width, uint height) =>
        m_screenReference = ((width > 0) && (height > 0))
            ? new Float2(width, height)
            : Float2.Zero;

    public Float2 ScreenReference => m_screenReference;

    /// The game's orientation: on a target of the other shape the screen tier lays out at the
    /// game's shape and draws turned a quarter. Any: never turned.
    public void SetScreenOrientation(ScreenOrientation orientation) =>
        m_screen.Orientation = orientation;

    /// `run`'s screen stack and root, made on first use; the shared tier's with run screens off or
    /// no run. The subsystem's. A run's tier goes with its session (the run's stop, or the run gone
    /// without one), every screen on it too: the run manager says so.
    public ScreenStack? ScreensFor(IRun? run) => TierOfRoot(ScreenRootFor(run))?.Screens;

    public SceneRoot? ScreenRootFor(IRun? run) => ScreenRootFor((run != null) ? run.Id : 0);

    /// `run`'s tier sized, made on first use so a tab can size it before anything is pushed.
    public void SetScreenResolution(IRun? run, uint width, uint height, FitMode fit)
    {
        GuiScreenTier? tier = TierOfRoot(ScreenRootFor(run));
        if (tier != null)
        {
            ApplyResolution(tier, width, height, fit);
        }
    }

    public void SetScreenOrientation(IRun? run, ScreenOrientation orientation)
    {
        GuiScreenTier? tier = TierOfRoot(ScreenRootFor(run));
        if (tier != null)
        {
            tier.Orientation = orientation;
        }
    }

    /// Offers `run` its own RunGui, which is HOW A GAME REACHES ITS INTERFACE: a behaviour has its
    /// host's services, its run's, then the application's, so a game finds this where it finds
    /// RunAudio and RunInput. Registered on the run itself, as the audio subsystem registers its
    /// own, and so it goes when the run does: nothing here has to take it back out.
    ///
    /// Idempotent, because a run announced twice must not be given two.
    private void OfferRunGui(IRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        if (run is not RunBase held)
        {
            return;
        }

        if (held.FindService(typeof(RunGui)) != null)
        {
            return;
        }

        held.Register<RunGui>(new RunGui(this, run));
    }

    /// The run whose screen tier the next screen overlay draws under the shared one's overlays
    /// (null: none), set by a host around its overlays for that run's view.
    public void SetRenderRun(IRun? run) => m_renderRun = (run != null) ? run.Id : 0;

    // IRunListener: a run's tier goes with its session.
    public void OnRunCreated(IRun run) => OfferRunGui(run);

    public void OnRunStopping(IRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        EndRunScreens(run.Id);
    }

    public void OnRunDestroyed(IRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        EndRunScreens(run.Id);
    }

    /// `document` built and shown on the overlay layer, above every screen (a loading screen, a
    /// system menu), modal while it shows unless it takes no pointer (`pointer-events: none` on its
    /// root: a watermark). The tree, to take off again; null when it does not build.
    public Node? PushOverlay(GuiDocument? document)
    {
        Node? tree = BuildDocument(document);
        if (tree != null)
        {
            PushOverlay(tree);
        }

        return tree;
    }

    /// A tree made in code shown on the overlay layer.
    public void PushOverlay(Node? overlay)
    {
        if ((m_overlay != null) && (overlay != null) && (overlay.Parent == null))
        {
            _ = m_overlay.AddChild(overlay);
        }
    }

    public void RemoveOverlay(Node? overlay)
    {
        if ((m_overlay != null) && (overlay != null) && ReferenceEquals(overlay.Parent, m_overlay))
        {
            m_overlay.RemoveChild(overlay);
        }
    }

    /// `document`'s tree built in the GUI's context (its resources and fonts, its `{{values}}`
    /// bound to the GUI's data), placed nowhere: a native host's screen to push on Screens. Null
    /// when it does not build.
    public Node? BuildDocument(GuiDocument? document)
    {
        if ((document == null) || string.IsNullOrEmpty(document.Markup))
        {
            return null;
        }

        MarkupLoader loader = new MarkupLoader(m_context.ElementSet, m_resources, Fonts);
        loader.SetDataModel(m_context.Data);
        Node? root = loader.LoadFromString(document.Markup);
        if (root == null)
        {
            GlobalLogger.Log(LogLevel.Warning, $"GUI: a document did not build");
        }

        return root;
    }

    /// The action runtime the GUI's prompts (GUI.Gamekit's Prompt) name the bindings of: the
    /// game's (the application's primary application run's, as the default application sets it);
    /// null, the input subsystem's own. BORROWED: it outlives its use here, or is set to null
    /// first. Its bindings' changes (a map loaded, a rebinding, a set enabled) are seen at the next
    /// frame and every prompt reads them again.
    public void SetPromptRuntime(ActionRuntime? runtime) => m_promptRuntime = runtime;

    /// The scene tier's root for `scene`; null when the scene is unknown. The subsystem's.
    public SceneRoot? SceneRootFor(Scene? scene) => FindSceneTier(scene)?.Root;

    // ==================== lifecycle ====================

    /// Offers the subsystem itself as a service, which is what makes the GUI reachable from a
    /// GAME'S OWN CODE: a behaviour has its host's services and nothing else, so with the GUI
    /// registered nowhere a game could be driven (RunInput) and heard (RunAudio) but could not
    /// touch its own interface. Found by re-authoring a sample, whose camera pushes a document on
    /// the screen stack and reads labels out of it.
    ///
    /// THE SUBSYSTEM AND NOT A FACADE, by decision 35: the Beef's GuiFacade went with the
    /// scripting, and the decision's own words are that native code asks the subsystem for the
    /// root or the stack it wants, "which is the same binding with no object in between". A game
    /// asks ScreenRootFor or ScreensFor with its run, as the engine's own code does.
    public override void OnRegister(SubsystemManager manager)
    {
        ArgumentNullException.ThrowIfNull(manager);

        base.OnRegister(manager);
        manager.RegisterService(m_serviceGui);
    }

    public override void OnUnregister()
    {
        Manager?.UnregisterService<RunGui>();
        base.OnUnregister();
    }

    public void OnSystemsReady(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        if (FindSceneTier(scene) != null)
        {
            return;
        }

        GuiSceneTier tier = new GuiSceneTier
        {
            Scene = scene,
            Root = new SceneRoot(m_context),
        };
        using (new Node.StyleWriteScope(tier.Root))
        {
            // Each canvas fills it.
            tier.Root.EditLayoutStyle(s => s.Kind = Display.Stack);
        }

        // The billboards' layer, under every canvas. It paints nothing and fills the view, so it
        // takes no pointer itself; only its billboards do.
        tier.Billboards = new UIWidget
        {
            Tag = "billboards",
            HitTestVisible = false,
        };
        _ = tier.Root.AddChild(tier.Billboards);
        tier.Bridge = MakeBridge(tier.Root);
        m_sceneTiers.Add(tier);
    }

    public void OnDestroying(Scene scene)
    {
        // The scene's canvases' and panels' own roots go first.
        for (int i = m_textureRoots.Count - 1; i >= 0; i--)
        {
            if (!ReferenceEquals(m_textureRoots[i].Scene, scene))
            {
                continue;
            }

            ForgetInputRoot(m_textureRoots[i].Root);
            m_textureRoots[i].Bridge = null;
            m_textureRoots.RemoveAt(i);
        }

        for (int i = 0; i < m_sceneTiers.Count; i++)
        {
            if (!ReferenceEquals(m_sceneTiers[i].Scene, scene))
            {
                continue;
            }

            GuiSceneTier tier = m_sceneTiers[i];
            ForgetInputRoot(tier.Root);
            m_sceneTiers.RemoveAt(i);
            tier.Bridge = null;
            return;
        }
    }

    /// The frame's opening lane, on UNSCALED time: menus move while the game is paused.
    public override void BeginFrame(float deltaTime)
    {
        using (ProfileScope("GUI.BeginFrame"))
        {
            m_frameSerial++;
            m_renderState?.Renderer?.BeginFrame();
            if (m_resources.Poll())
            {
                // A sheet (or a document) was cooked again: the GUI restyles.
                ApplySheets();
            }

            if (m_resources.TakeImagesArrived())
            {
                // A texture an image asked for before it loaded is here: every root lays out
                // again, and the images that got nothing ask again.
                m_screen.Root?.RequestLayoutTree();
                foreach (GuiScreenTier tier in m_runTiers)
                {
                    tier.Root?.RequestLayoutTree();
                }

                foreach (GuiSceneTier tier in m_sceneTiers)
                {
                    tier.Root?.RequestLayoutTree();
                }

                foreach (GuiTextureRoot root in m_textureRoots)
                {
                    root.Root?.RequestLayoutTree();
                }
            }

            SyncPrompts();

            // Each scene's billboards, canvases and world panels in line.
            SyncComponents();

            // Before the clock, so this frame's input sees this frame's time.
            PumpInputAndEndRuns();

            // By ticks: TimeSpan.FromSeconds would round to whole milliseconds.
            m_context.Update(
                new TimeSpan((long)((double)deltaTime * TimeSpan.TicksPerSecond)));
            if (m_screen.Root != null)
            {
                StyleAndLayOut(m_screen.Root, m_screen.Root.ViewportSize);
            }

            foreach (GuiScreenTier tier in m_runTiers)
            {
                StyleAndLayOut(tier.Root!, tier.Root!.ViewportSize);
            }
        }
    }

    /// The action layer's pointer and keyboard claims cleared after the frame read them: the next
    /// frame's BeginFrame lane republishes them (the GUI's added by PumpInput).
    public override void EndFrame()
    {
        if (m_input == null)
        {
            return;
        }

        m_input.ForEachActionRuntime(runtime =>
            runtime.SetConsumptionMask(new ConsumptionMask()));
    }

    /// Shut down already when a context drove it; else what OnInit made goes here.
    ///
    /// THE BEEF'S DESTRUCTOR. What it did by hand that a collector does not: the tiers go (their
    /// screens cleared while each tier is still whole, so a screen's leaving hooks run), then the
    /// render state, which WAITS FOR THE GPU before it destroys a texture the scene may still be
    /// sampling, and the style pass comes off the context, which may outlive this.
    public void Dispose()
    {
        DropTiers();
        m_renderState?.Dispose();
        m_renderState = null;
        m_resources.Dispose();

        // The context may outlive the pass, which goes with this.
        m_context.StylePass = null;
        m_fonts?.Dispose();
        m_projectFonts?.Dispose();
        foreach (ResourceFontService service in m_retiredFonts)
        {
            service.Dispose();
        }

        m_retiredFonts.Clear();
    }

    protected override void OnInit()
    {
        // The GUI's widgets, by tag from markup, and a game's screens and prompts.
        ElementTypes.RegisterGuiElements();
        GamekitElements.Register();

        // Before any font loads: a font gets its shaper and its atlas's glyphs when it loads.
        HarfBuzzShaping.Install();
        BidiAlgorithm.Install();
        m_fonts = new TrueTypeFontService();

        // The built-in font, from this assembly; the project's own fonts come with its settings.
        if (!LoadBuiltInFont())
        {
            GlobalLogger.Log(LogLevel.Error, $"GUI: the built-in font did not load");
        }

        m_context.FontService = m_fonts;
        m_styles.FontService = m_fonts;
        ApplyUserAgentSheet();
        ApplySheets();

        // The shared screen tier: the screen stack, and the overlay layer above it, each filling
        // the root. Neither paints, so neither takes the pointer from the game until something in
        // it does.
        MakeScreenTier(m_screen);
        m_overlay = new UIWidget
        {
            Tag = "overlays",

            // Over the screens: only what is on it takes the pointer.
            HitTestVisible = false,
        };
        using (new Node.StyleWriteScope(m_overlay))
        {
            m_overlay.EditLayoutStyle(s => s.Kind = Display.Stack);
        }

        _ = m_screen.Root!.AddChild(m_overlay);

        // The touch controls' guide, beneath the screens pushed on this tier and the overlays.
        m_touchGuide = new GuiTouchGuide();
        _ = m_screen.Root.AddChildAt(m_touchGuide, 0);
    }

    protected override void OnReady()
    {
        if (Manager == null)
        {
            return;
        }

        m_input = Manager.GetSubsystem<InputSubsystem>();

        // The shared tier's was made before the input was found.
        PointBridgesAtInputKinds();

        // Every prompt in the game's GUI names its bindings through it.
        m_prompts.Install(m_context);
        SyncPrompts();
        SceneSubsystem? scenes = Manager.GetSubsystem<SceneSubsystem>();
        if (scenes != null)
        {
            scenes.RegisterObserver(this, SceneLifecycleStage.SystemsReady);
            scenes.RegisterObserver(this, SceneLifecycleStage.Destroying);
        }

        // The runs' lifecycle: a run's tier goes with its session.
        m_runManager = Manager.RunManager;
        m_runManager?.Subscribe(this);

        // THE RUNS ALREADY THERE, since a subsystem may start after them (a project opened in
        // the editor, a test that makes its run first): without this their behaviours find no
        // GUI for the whole session, which is the shape of fault that looks like the feature
        // simply not working.
        m_runManager?.ForEachRun(OfferRunGui);

        // Headless contexts (tests, the cooker) have no render subsystem: nothing registers.
        m_render = Manager.GetSubsystem<RenderSubsystem>();
        if (m_render != null)
        {
            m_render.RegisterOverlay((ISceneOverlay)this);
            m_render.RegisterOverlay((IScreenOverlay)this);
        }
    }

    protected override void OnShutdown()
    {
        if (m_runManager != null)
        {
            m_runManager.Unsubscribe(this);
            m_runManager = null;
        }

        if (m_render != null)
        {
            m_render.UnregisterOverlay((ISceneOverlay)this);
            m_render.UnregisterOverlay((IScreenOverlay)this);
            m_render = null;
        }

        Manager?.GetSubsystem<SceneSubsystem>()?.UnregisterObserver(this);
        m_activeRoot = null;
        m_pressRoot = null;
        InputPrompts.Uninstall(m_context);
        m_prompts.SetRuntime(null);
        m_promptsRead = null;
        m_input = null;

        // None: the tracker goes with the input subsystem.
        PointBridgesAtInputKinds();
        DropTiers();
        m_resources.SetTextureSink(null);
        m_context.PictureBaker = null;

        // Waits for the GPU, then lets the renderers go.
        m_renderState?.Dispose();
        m_renderState = null;
    }

    private static void Restyle(Node root)
    {
        root.MarkStyleDirty(true);
        root.RequestLayoutTree();
    }

    private static void ApplyResolution(GuiScreenTier tier, uint width, uint height, FitMode fit)
    {
        tier.Resolution = ((width > 0) && (height > 0))
            ? new Float2(width, height)
            : Float2.Zero;
        tier.Fit = fit;
    }

    /// The affine (row-vector form) that maps a root of `drawSize` onto a rectangle of `rectSize`
    /// turned by `turn`: the image of the origin and of each axis through a stretch fit with that
    /// turn. The identity when nothing is turned.
    private static Float4x4 TurnedRootTransform(Float2 rectSize, Float2 drawSize,
        ContentRotation turn)
    {
        if (turn == ContentRotation.None)
        {
            return Float4x4.Identity();
        }

        ContentFit turned = new ContentFit(new Rectangle(0, 0, rectSize.X, rectSize.Y), drawSize,
            FitMode.Stretch, turn);
        Float2 origin = turned.FromContent(new Float2(0, 0));
        Float2 xAxis = turned.FromContent(new Float2(1, 0));
        Float2 yAxis = turned.FromContent(new Float2(0, 1));
        return new Float4x4(
            xAxis.X - origin.X, xAxis.Y - origin.Y, 0, 0,
            yAxis.X - origin.X, yAxis.Y - origin.Y, 0, 0,
            0, 0, 1, 0,
            origin.X, origin.Y, 0, 1);
    }

    /// A render-space point in the tier's root pixels: the part of the resolution a crop leaves out
    /// offsets it, and the root's scale takes it to its pixels, as PlaceScreen fitted it on the
    /// last draw. The input pump maps the pointer through it.
    private static Float2 ScreenPointerPoint(GuiScreenTier tier, Float2 point)
    {
        if (!tier.HasResolution)
        {
            // The root's own pixels (a turned or inset game's pointer arrives in its frame).
            return point;
        }

        Rectangle area = ((tier.Area.Width > 0.0f) && (tier.Area.Height > 0.0f))
            ? tier.Area
            : new Rectangle(0.0f, 0.0f, tier.TargetSize.X, tier.TargetSize.Y);
        ContentFit fit = new ContentFit(area, tier.Resolution, tier.Fit, tier.Turn);
        Rectangle source = fit.SrcRect();
        float scale = fit.Scale().Y;
        float dpi = (scale > 0.0f) ? (1.0f / scale) : 1.0f;
        return new Float2((point.X - source.X) * dpi, (point.Y - source.Y) * dpi);
    }

    private SceneRoot? ScreenRootFor(RunId run)
    {
        if (!m_runScreens || (run == 0) || (m_screen.Root == null))
        {
            return m_screen.Root;
        }

        GuiScreenTier? found = FindRunTier(run);
        if (found != null)
        {
            return found.Root;
        }

        GuiScreenTier tier = new GuiScreenTier
        {
            Run = run,
        };
        MakeScreenTier(tier);
        m_runTiers.Add(tier);
        return tier.Root;
    }

    /// The frame's input, with a run a handler ended while it dispatched (a "quit to menu" button)
    /// losing its screens after the pump rather than under it: the pump holds the tier's root.
    private void PumpInputAndEndRuns()
    {
        m_pumpingInput = true;
        PumpInput();
        m_pumpingInput = false;
        foreach (RunId run in m_runsEndedInPump)
        {
            EndRunScreens(run);
        }

        m_runsEndedInPump.Clear();
    }

    /// The run's tier and every screen on it go; while the input pump dispatches, once it returns.
    private void EndRunScreens(RunId run)
    {
        if (m_pumpingInput)
        {
            if (!m_runsEndedInPump.Contains(run))
            {
                m_runsEndedInPump.Add(run);
            }

            return;
        }

        for (int i = 0; i < m_runTiers.Count; i++)
        {
            if (m_runTiers[i].Run != run)
            {
                continue;
            }

            GuiScreenTier tier = m_runTiers[i];
            ForgetInputRoot(tier.Root);
            m_runTiers.RemoveAt(i);
            tier.Screens?.Clear();
            tier.Bridge = null;

            // THE TIER'S GUI IS THE RUN'S ALONE and goes with it: disposed, with the screens that
            // left it (a screen leaves at the next update, which a dropped tier never gets), and
            // the styles forget them now. Kept, the style manager held every screen a run showed,
            // and the handlers on them, a reloaded game's old code among what those hold.
            tier.Root?.Dispose();
            tier.Root = null;
            tier.Screens = null;
            m_styles.ForgetGone();
            break;
        }

        if (m_renderRun == run)
        {
            m_renderRun = 0;
        }
    }

    /// Every tier gone, the screens taken off theirs first: the scenes', the runs', the shared
    /// one's with its overlay layer. Idempotent.
    private void DropTiers()
    {
        foreach (GuiTextureRoot root in m_textureRoots)
        {
            root.Bridge = null;
        }

        m_textureRoots.Clear();
        foreach (GuiSceneTier tier in m_sceneTiers)
        {
            tier.Bridge = null;
        }

        m_sceneTiers.Clear();
        foreach (GuiScreenTier tier in m_runTiers)
        {
            tier.Screens?.Clear();
            tier.Bridge = null;
        }

        m_runTiers.Clear();
        m_renderRun = 0;

        m_screen.Bridge = null;
        m_screen.Screens?.Clear();
        m_overlay = null;
        m_touchGuide = null;
        m_screen.Screens = null;
        m_screen.Root = null;
    }

    private GuiSceneTier? FindSceneTier(Scene? scene)
    {
        if (scene == null)
        {
            return null;
        }

        foreach (GuiSceneTier tier in m_sceneTiers)
        {
            if (ReferenceEquals(tier.Scene, scene))
            {
                return tier;
            }
        }

        return null;
    }

    /// A screen tier's root, filled by its stack (its id what a host finds).
    private void MakeScreenTier(GuiScreenTier tier)
    {
        tier.Root = new SceneRoot(m_context);
        using (new Node.StyleWriteScope(tier.Root))
        {
            tier.Root.EditLayoutStyle(s => s.Kind = Display.Stack);
        }

        tier.Screens = new ScreenStack
        {
            Id = "screens",
        };
        _ = tier.Root.AddChild(tier.Screens);
        tier.Bridge = MakeBridge(tier.Root);
    }

    /// `run`'s own tier, or null when none was made.
    private GuiScreenTier? FindRunTier(RunId run)
    {
        if (run == 0)
        {
            return null;
        }

        foreach (GuiScreenTier tier in m_runTiers)
        {
            if (tier.Run == run)
            {
                return tier;
            }
        }

        return null;
    }

    private GuiScreenTier? FindRunTier(IRun? run) => (run != null) ? FindRunTier(run.Id) : null;

    /// The tier whose root is `root`, or null.
    private GuiScreenTier? TierOfRoot(SceneRoot? root)
    {
        if (root == null)
        {
            return null;
        }

        if (ReferenceEquals(root, m_screen.Root))
        {
            return m_screen;
        }

        foreach (GuiScreenTier tier in m_runTiers)
        {
            if (ReferenceEquals(tier.Root, root))
            {
                return tier;
            }
        }

        return null;
    }

    /// `root` at `size`, styled through the GUI's sheets and laid out.
    private void StyleAndLayOut(SceneRoot root, Float2 size)
    {
        if (root.ViewportSize != size)
        {
            root.ViewportSize = size;
        }

        m_styles.MediaContext = root.MediaContext;
        m_styles.ApplyTree(root);
        _ = root.UpdateLayout();
    }

    // Whether `others` are the fonts set now, in order (nulls left out, as SetFonts does).
    private bool SameFonts(ReadOnlySpan<Font?> others)
    {
        int count = 0;
        foreach (Font? font in others)
        {
            if (font == null)
            {
                continue;
            }

            if ((count >= m_otherFonts.Count) || !ReferenceEquals(m_otherFonts[count], font))
            {
                return false;
            }

            count++;
        }

        return count == m_otherFonts.Count;
    }

    // ==================== the sheets ====================

    /// The user agent's sheet: the built-in theme, and the text of every tree in the default family
    /// at the body size. The style applier gives text a font only where a family is declared, and a
    /// root is no text node to hold one: each tree's top elements (:root) declare it, the rest
    /// inherit, and the game's sheets, above the user agent, choose otherwise.
    private void ApplyUserAgentSheet()
    {
        StringBuilder css = new StringBuilder(Theme.DefaultThemeCSS);
        IFontService? fonts = Fonts;
        if (fonts != null)
        {
            string family = fonts.DefaultFontFamily;
            if (!string.IsNullOrEmpty(family))
            {
                _ = css.Append("\n:root { font-family: \"");
                _ = css.Append(family);
                _ = css.Append("\"; font-size: var(--font-body); }\n");
            }
        }

        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css.ToString(), "theme", sheet);
        m_styles.UserAgentSheet = sheet;
    }

    /// A sheet's @font-face: its src is a font asset's guid, as every url() in a game's sheet is,
    /// and the font joins the project's fonts under the face's name, held for as long as they
    /// are. With no project font there is nothing for it to join: the built-in font draws.
    private bool LoadFontFace(ReadOnlySpan<char> face, ReadOnlySpan<char> source)
    {
        if (m_projectFonts == null)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"GUI: the @font-face {face} waits for the project's default UI font");
            return false;
        }

        ResourceManager? resources = m_resources.GetResourceManager();
        if ((resources == null) || !GuiResourceProvider.ParseGuid(source, out Guid id))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"GUI: the @font-face {face} names no font asset ({source})");
            return false;
        }

        Proxy<Font> proxy = resources.Bind<Font>(id);
        Font? font = proxy.Get;
        if (font == null)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"GUI: the @font-face {face}'s font {id} did not load");
            return false;
        }

        m_projectFonts.Hold(new ResourceHold(proxy.Handle));
        m_projectFonts.AddFont(font, face.ToString());
        return true;
    }

    /// The game's sheets as one author sheet importing each, in order: the style manager expands
    /// the imports through the provider, each over the ones before it.
    private void ApplySheets()
    {
        StringBuilder css = new StringBuilder();
        foreach (Guid sheet in m_sheets)
        {
            _ = css.Append("@import \"{");
            _ = css.Append(sheet.ToString());
            _ = css.Append("}\";\n");
        }

        StyleSheet parsed = new StyleSheet();
        CSSParser.Parse(css.ToString(), "game", parsed);
        m_styles.StyleSheet = parsed;
        m_sheetGeneration++;
    }

    // ==================== prompts ====================

    /// The prompts on the runtime they should read, told again when its bindings may have changed.
    private void SyncPrompts()
    {
        ActionRuntime? runtime = PromptRuntime;
        if (!ReferenceEquals(runtime, m_promptsRead))
        {
            m_promptsRead = runtime;
            m_promptsVersion = (runtime != null) ? runtime.BindingsVersion : 0;

            // Tells them.
            m_prompts.SetRuntime(runtime);
            return;
        }

        if ((runtime != null) && (runtime.BindingsVersion != m_promptsVersion))
        {
            m_promptsVersion = runtime.BindingsVersion;
            m_prompts.NotifyBindingsChanged();
        }
    }

    // ==================== the built-in font ====================

    private bool LoadBuiltInFont()
    {
        using System.IO.Stream? stream = typeof(GuiSubsystem).Assembly
            .GetManifestResourceStream(BuiltInFont);
        if (stream == null)
        {
            return false;
        }

        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        if (m_fonts!.LoadFontFromMemory("Roboto", bytes) != FontLoadResult.Success)
        {
            return false;
        }

        m_fonts.SetDefaultFamily("Roboto");
        return true;
    }

    /// Styles a popup's subtree as it opens, before the dispatcher measures it, so a screen or
    /// prompt built and shown in the same frame opens at its sheet's size rather than at its
    /// markup's and then moving.
    private sealed class Styling : IStylePass
    {
        /// Borrowed: the subsystem's.
        private readonly StyleManager m_styles;

        public Styling(StyleManager styles)
        {
            m_styles = styles;
        }

        public void StyleSubtree(Node node) => m_styles.ApplyNewSubtree(node);
    }
}
