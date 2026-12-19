using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Scene;
using Diligent.Engine.DefaultApp;
using Diligent.Engine.Input;
using Diligent.Engine.Render;
using Diligent.Engine.Run;
using Diligent.Engine.Scenes;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Input;
using Diligent.Render;
using Diligent.RHI;
using Diligent.Runtime.Client;
using Diligent.Scenes;
using Diligent.Shell;

namespace Diligent.Editor.Play;

/// What the Game tab asks of the editor.
public sealed class GameEditorPageServices
{
    /// Hosts its viewport; null: none (a test). Not owned.
    public GuiHost? Gui;

    /// Its markup by its path under the data root; null: a bare panel (a test).
    public Func<string, Node?>? LoadMarkup;
}

/// The Game tab: plays the project's default scene through its OWN application run, with the run
/// behavior, the default input map and bus layout, and the resolution it draws at (the project's by
/// default).
///
/// On the GUI, from its markup (Data/Editor/Game.xml): the kit's transport (Restart, Play, Pause,
/// Stop, the state named beside them and the scene it runs, a Play waiting for the cook said so),
/// the resolution and the phone; the game on GUI.Viewport, which the GUI host binds, places and
/// routes, and which keeps every key while it runs and has the focus (Shift+F1 gives them back).
///
/// THE BEEF ALSO PUT THE SCRIPT DEBUGGER beside the game here (its panel, its listener, the
/// breakpoints it mirrored and the hover probe that read a paused local). There is no script
/// runtime to debug: a behaviour is C# and the debugger is the one attached to the editor's own
/// process, so the panel, the listener and the toggle are gone with the module's `DebuggerPanel`,
/// `GameDebugListener` and `GameEditorPageDebug`.
///
/// The context, host and embedded application are borrowed. The application run is borrowed from
/// the application and released back to it on close.
[SuppressMessage("Reliability", "CA1001",
    Justification = "The viewport, the capture and the fallback scenes live as long as the tab; OnClose drops them, as the Beef's destructor did.")]
public sealed partial class GameEditorPage : UIEditorPage, IPieInstancePage, IGameRunPage
{
    /// Its markup, under the data root.
    public const string MarkupPath = "Editor/Game.xml";

    private readonly string m_pieId;
    private readonly string m_title;
    private readonly EditorContext m_context;
    private readonly IApplicationHost m_host;
    private readonly GameEditorPageServices m_services;
    private readonly DefaultApplication? m_app;

    /// The level this tab's views draw at, asked for every frame (GameQuality).
    private readonly RenderQualitySettings m_quality = new RenderQualitySettings();

    private readonly GameViewportInputSource m_viewportSource = new GameViewportInputSource();

    /// One reference, the page's: its pane holds its own.
    private readonly Diligent.GUI.Viewport m_viewport;

    /// The placeholder scene group when there is no application run.
    private readonly SceneManager m_fallbackScenes = new SceneManager();

    /// The PIE capture (pie_screenshot): armed by RequestViewportCapture, recorded in
    /// OnAfterSceneRender after the overlays, completed in the next OnUpdate.
    private readonly ViewportCaptureRecorder m_capture = new ViewportCaptureRecorder();

    private readonly Node m_content;

    /// THIS tab's running game: its own run host and scenes.
    private ApplicationRun? m_applicationRun;
    private readonly SceneSubsystem? m_scenes;
    private readonly RenderSubsystem? m_render;
    private Diligent.Scenes.Scene? m_scene;
    private readonly InputSubsystem? m_input;
    private readonly IInputManager? m_shellInput;

    // The content's: the tree holds them.
    private ButtonBase? m_restartButton;
    private ButtonBase? m_playButton;
    private ButtonBase? m_pauseToggle;
    private ButtonBase? m_stopButton;

    /// The transport's state: Stopped, Playing, Paused, Behavior error.
    private Label? m_stateLabel;

    /// The scene it runs.
    private Label? m_sceneLabel;

    /// Shown while a Play waits for the cook.
    private Label? m_cookBadge;

    private string m_sceneTitle = string.Empty;
    private bool m_running;

    /// Play latched, waiting for the cook to go idle and the project's code to be in.
    private bool m_pendingPlay;

    /// The game asked to exit (Run.RequestExit); the run stops on the next OnUpdate.
    private bool m_exitRequested;

    /// Frames rendered since the run started, and the run time a stopped run ended at.
    private ulong m_frameCount;
    private double m_stoppedRunTime;

    /// The scene rendered into the viewport this frame.
    private bool m_renderedThisFrame;

    /// Where in the target the capture starts: the fitted image's corner, past the bars.
    private uint m_captureX;
    private uint m_captureY;
    private uint m_captureWidth;
    private uint m_captureHeight;

    /// `services` it takes; `pieId` names the tab: the id its dock panel persists under and the PIE
    /// tools address it by (`game-page`, then `game-page-1`, ...).
    public GameEditorPage(EditorContext context, IApplicationHost host,
        GameEditorPageServices services, DefaultApplication? embeddedApp, ApplicationRun? instance,
        string pieId)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(services);

        m_pieId = pieId;
        m_title = TitleFor(pieId);
        m_context = context;
        m_host = host;
        m_services = services;
        m_app = embeddedApp;
        m_applicationRun = instance;

        m_scenes = host.Subsystems.GetSubsystem<SceneSubsystem>();
        m_render = host.Subsystems.GetSubsystem<RenderSubsystem>();
        m_input = host.Subsystems.GetSubsystem<InputSubsystem>();
        m_shellInput = host.Shell?.Input;

        m_viewport = new Diligent.GUI.Viewport();
        m_viewport.AddClass("game-view");

        // sRGB, like every UI colour.
        m_viewport.ClearColor = new Color(0.248f, 0.248f, 0.272f, 1.0f);

        // The finished game, as the player draws it into its sRGB window: 8-bit sRGB rather than
        // the viewports' float default, so the Game tab matches the player and its screen UI can
        // blend encoded values through the target's UNORM view (RenderOverlays).
        m_viewport.SetFormats(TextureFormat.RGBA8UnormSrgb, m_viewport.DepthFormat);

        // Shift+F1 (the GUI's capture release) gives the keyboard back to the editor: the game view
        // lets the focus go too, as the game reads its keys while the view has it; a click in the
        // view takes it, and the capture, again.
        Diligent.GUI.Viewport view = m_viewport;
        m_viewport.AddNamedListener("keysreleased", e =>
        {
            EventDispatcher? dispatcher = view.EventDispatcher;
            if ((dispatcher != null) && (dispatcher.FocusNode == view))
            {
                dispatcher.FocusNode = null;
            }
        });

        // The game's input is the viewport's surface, gated to it (hover the mouse, focus the
        // keys).
        m_viewportSource.Viewport = m_viewport;
        m_viewportSource.ShellInput = m_shellInput;
        m_input?.SetSourceProvider(ActiveSource);

        // THIS instance's exit request stops THIS tab's run, whichever tab it is: the behaviour
        // asking fires inside the embedded app's update, which runs before the pages, so the stop
        // is deferred to this page's next OnUpdate, no behaviour call on the stack.
        m_applicationRun?.SetExitRequest(code =>
        {
            GlobalLogger.Log(LogLevel.Information,
                $"Editor: Game: '{m_pieId}' requested exit({code})");
            m_exitRequested = true;
        });

        // A behaviour's RenderQuality choice picks the level in the tab's quality dropdown, as the
        // user would; the player would keep it for the next run, the tab keeps it for the session.
        m_applicationRun?.Quality.SetOnChoose(id => SelectQuality(id.ToString("D")));

        // The tab from its markup: the bar over the stage, the game in it.
        m_content = m_services.LoadMarkup?.Invoke(MarkupPath) ?? new Panel();
        Node stage = Find<Node>("game-view-pane") ?? m_content;
        stage.AddChildAt(m_viewport, 0);
        if (m_services.Gui != null)
        {
            m_viewport.HostIn(m_services.Gui);
        }

        BindBar();
        RefreshToolbar();
    }

    public override string Title => m_title;

    /// The game's view (for tests: its focus and capture).
    public Diligent.GUI.Viewport View => m_viewport;

    public override Node Content => m_content;

    public bool IsRunning => m_running;

    public Diligent.Scenes.Scene? RunningScene => m_scene;

    /// The running scene's key, which binds this tab's input source to it; None with no scene.
    private Diligent.Scenes.SceneKey RunningSceneKey =>
        (m_scene != null) ? m_scene.Key : Diligent.Scenes.SceneKey.None;

    public string PieId => m_pieId;

    public bool IsStarting => m_pendingPlay;

    /// Its run holds play in editor's saves from Play until it stops: it writes them as it stops.
    public bool HoldsPlaySaves => m_running || m_pendingPlay;

    public string SceneName => m_scene?.Name ?? string.Empty;

    public ulong FrameCount => m_frameCount;

    public double RunTime =>
        (m_running && (m_applicationRun != null)) ? m_applicationRun.RunTime : m_stoppedRunTime;

    public PieRunBehaviorState RunBehaviorState
    {
        get
        {
            if (m_applicationRun == null)
            {
                return PieRunBehaviorState.None;
            }

            if (m_applicationRun.RunBehaviorRunning)
            {
                return PieRunBehaviorState.Running;
            }

            return (m_applicationRun.RunBehaviorFault.Length == 0)
                ? PieRunBehaviorState.None
                : PieRunBehaviorState.Faulted;
        }
    }

    public string RunBehaviorFault => m_applicationRun?.RunBehaviorFault ?? string.Empty;

    public ViewportCapture LastViewportCapture => m_capture.State;

    /// The instance's scenes, or the page's own placeholder group without an instance.
    public SceneManager SceneGroup => m_applicationRun?.Scenes ?? m_fallbackScenes;

    /// The quality level the Game tab plays its game at: `chosen` (the tab's quality dropdown's, or
    /// the previewed export preset's) when the project lists it, else the project's starting level,
    /// as a run from the project folder starts at. Nil when the project lists no levels.
    public static Guid GameQualityLevel(Diligent.Engine.Project.ProjectSettings settings,
        Guid chosen = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return ((chosen != Guid.Empty) && settings.IsQualityLevel(chosen))
            ? chosen
            : settings.StartupQuality(Guid.Empty);
    }

    /// That level's values (GameQualityLevel), into `outQuality`, read through `resources`. The
    /// engine's own highest when the project lists no levels, or its level does not resolve. The
    /// editor's render subsystem serves every page, so the tab asks for the level on its own views
    /// alone.
    public static void GameQuality(Diligent.Engine.Project.ProjectSettings settings,
        Diligent.Resource.ResourceManager? resources, RenderQualitySettings outQuality, Guid chosen = default)
    {
        ArgumentNullException.ThrowIfNull(outQuality);

        Guid level = GameQualityLevel(settings, chosen);
        if ((level != Guid.Empty) && (resources != null))
        {
            RenderQualityLevel? quality = resources.Bind<RenderQualityLevel>(level).Get;
            if (quality != null)
            {
                quality.Values.CopyTo(outQuality);
                return;
            }
        }

        new RenderQualitySettings().CopyTo(outQuality);
    }

    /// A Game tab's name from its play id: the first "Game", Play New Instance's "Game 2", "Game 3"
    /// (its id's number and one), so tabs side by side are told apart.
    public static string TitleFor(string pieId)
    {
        const string NewInstance = "game-page-";
        if ((pieId == null) || !pieId.StartsWith(NewInstance, StringComparison.Ordinal))
        {
            return "Game";
        }

        return long.TryParse(pieId.AsSpan(NewInstance.Length), CultureInfo.InvariantCulture,
            out long number)
            ? string.Create(CultureInfo.InvariantCulture, $"Game {number + 1}")
            : pieId;
    }

    /// Nothing here is a document.
    public override Result Save() => Result.Ok;

    /// Asks for a cook and starts once it is idle and the project's code is in.
    public void Play()
    {
        if (m_running || m_pendingPlay)
        {
            return;
        }

        m_context.RequestCook(false);
        m_pendingPlay = true;
        if (m_context.IsCodeBusy)
        {
            m_context.SetStatus("Game: waiting for the project's code...");
        }
        else if (m_context.IsCookBusy)
        {
            m_context.SetStatus("Game: waiting for cook...");
        }

        RefreshToolbar();
    }

    public void RequestViewportCapture(string path) => m_capture.Request(path);

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A run loads scenes, which read their components by reflection; the editor is not trimmed.")]
    public override void OnUpdate(IApplicationHost host, float dt)
    {
        ArgumentNullException.ThrowIfNull(host);

        // A capture recorded last frame: the GPU has to finish the copy.
        m_capture.Complete(host.Graphics?.Raw);
        if (m_exitRequested)
        {
            m_exitRequested = false;
            Stop();
        }

        if (m_pendingPlay && !m_context.IsCookBusy && !m_context.IsCodeBusy)
        {
            m_pendingPlay = false;
            StartRunNow();
        }

        FollowInstanceScene();
        AdvanceScriptedInput();
        TickResolution(dt);

        // The dropdown or the previewed preset may have changed the level played.
        SyncQualityChoice();

        // The target may have changed shape: the turn, and so the pointer's map.
        SyncGameFit();

        // A running game owns every key while its view has the focus (the editor's focus moves and
        // its bindings stay out of it); Shift+F1 gives the keyboard back, the focus with it, until a
        // click in the view. Armed only while focused: armed whenever it ran, the release was undone
        // the next frame and the game kept the keys.
        bool capture = m_running && m_viewport.IsFocused;
        if (m_viewport.CapturesAllKeys != capture)
        {
            m_viewport.CapturesAllKeys = capture;
        }

        RefreshToolbar();

        // The game UI's input (one pump for every Game tab) goes to the tab a playtest is
        // scripting, or failing that to the tab the keyboard is in; with neither, it stays with the
        // tab that took it last, so a lone tab keeps it from Play on. A focused tab leaves another
        // tab's playtest its input. Each run's screens are its own (run screens), so the claim
        // decides only whose menus the keys and clicks reach.
        if (m_running && (m_input != null))
        {
            bool anotherPlaytest = (m_input.ActiveSource is ScriptedInputSource)
                && !ReferenceEquals(m_input.ActiveSource, m_scripted);
            bool focused = m_viewport.IsFocused && (m_viewport.HostedSurface != null)
                && m_viewport.HostedSurface.Focused;
            if (IsScripted || (focused && !anotherPlaytest))
            {
                m_input.SetSourceProvider(ActiveSource, RunningSceneKey);
            }
        }

        // The window's text input follows the game GUI's focus: the viewport (the editor GUI's
        // focused node while playing) says the game's GUI wants text, and the editor GUI's bridge
        // starts it.
        m_viewport.SetHostedTextInputWanted((m_app?.Gui != null) && m_app.Gui.WantsTextInput);
        SyncRunState();
    }

    public override void OnRenderWindow(IApplicationHost host, ref FrameContext frame)
    {
        ArgumentNullException.ThrowIfNull(host);

        if (!m_viewport.IsReady || !frame.Valid)
        {
            return;
        }

        // Idle (no run): the viewport keeps what it was cleared to (Stop asks for the clear).
        if (m_scene == null)
        {
            return;
        }

        if ((m_render == null) || !m_render.IsReady)
        {
            return;
        }

        uint w = m_viewport.RenderWidth;
        uint h = m_viewport.RenderHeight;
        if ((w == 0) || (h == 0) || !m_viewport.IsTreeVisible)
        {
            return;
        }

        m_app?.Gui?.RenderTextures(frame.Encoder!, (uint)frame.FrameIndex);

        TargetState targetState = new TargetState(m_viewport.ColorTexture, m_viewport.ColorState,
            Diligent.RHI.ResourceState.ShaderRead);
        m_captureX = 0;
        m_captureY = 0;
        m_captureWidth = w;
        m_captureHeight = h;

        // The game's quality level (the dropdown's, else the previewed preset's, else the
        // project's), as the player draws it, on this tab's views alone (keyed by the page). Asked
        // every frame, so a level's edit or a settings change shows at once.
        if (m_context.Project != null)
        {
            GameQuality(m_context.Project.Settings, m_context.Resources, m_quality,
                PlayedQualityLevel());
        }
        else
        {
            new RenderQualitySettings().CopyTo(m_quality);
        }

        m_render.SetViewportQuality(this, m_quality);

        ContentFit fit = GameFitIn(w, h);
        if (GameFitted(fit))
        {
            // At the render resolution (or turned), fitted into the panel as the player fits its
            // window; the capture is the game's image, without the bars.
            Rectangle dst = fit.DstRect();
            ViewportRect viewport = new ViewportRect((int)dst.X, (int)dst.Y,
                (uint)System.Math.Max(dst.Width, 1.0f), (uint)System.Math.Max(dst.Height, 1.0f));
            m_render.RenderScene(m_scene, m_viewport.ColorView, m_viewport.ColorFormat, w, h,
                viewport, null, targetState, null, this, null, SceneSize.FromFit(fit));
            m_captureX = (uint)System.Math.Max(viewport.X, 0);
            m_captureY = (uint)System.Math.Max(viewport.Y, 0);
            m_captureWidth = System.Math.Min(viewport.Width, w - m_captureX);
            m_captureHeight = System.Math.Min(viewport.Height, h - m_captureY);
        }
        else
        {
            m_render.RenderScene(m_scene, m_viewport.ColorView, m_viewport.ColorFormat, w, h,
                new ViewportRect(0, 0, w, h), null, targetState, null, this);
        }

        m_viewport.ColorState = Diligent.RHI.ResourceState.ShaderRead;
        if (m_running)
        {
            m_frameCount++;
        }

        m_renderedThisFrame = true;
    }

    public override void OnAfterSceneRender(IApplicationHost host, ref FrameContext frame)
    {
        ArgumentNullException.ThrowIfNull(host);

        bool rendered = m_renderedThisFrame;
        m_renderedThisFrame = false;
        if (!m_running || (m_scene == null) || !m_viewport.IsReady || !frame.Valid
            || (m_render == null))
        {
            return;
        }

        uint w = m_viewport.RenderWidth;
        uint h = m_viewport.RenderHeight;
        if ((w == 0) || (h == 0))
        {
            return;
        }

        frame.Encoder!.TransitionTexture(m_viewport.ColorTexture, m_viewport.ColorState,
            Diligent.RHI.ResourceState.RenderTarget);

        // The GUI is shared between the Game tabs; each draws its own run's screen tier, laid out
        // at its own render resolution (the shared tier's global overlays draw above it).
        if (m_app?.Gui != null)
        {
            m_app.Gui.SetScreenResolution(m_applicationRun, m_renderWidth, m_renderHeight,
                m_renderFit);
            m_app.Gui.SetScreenOrientation(m_applicationRun, m_orientation);
            m_app.Gui.SetRenderRun(m_applicationRun);
        }

        // Through the viewport's UNORM view: the screen UI blends encoded values, as in the player.
        m_render.RenderOverlays(frame.Encoder!, m_viewport.ColorView, m_viewport.ColorFormat, w, h,
            frame.FrameIndex, m_viewport.ColorAlternateView);
        m_app?.Gui?.SetRenderRun(null);

        frame.Encoder!.TransitionTexture(m_viewport.ColorTexture,
            Diligent.RHI.ResourceState.RenderTarget,
            Diligent.RHI.ResourceState.ShaderRead);
        m_viewport.ColorState = Diligent.RHI.ResourceState.ShaderRead;

        // The capture, once the frame is whole: the scene, then the game's overlays over it.
        if (rendered && m_capture.Armed && (host.Graphics != null))
        {
            m_capture.Record(host.Graphics.Raw, frame.Encoder, m_viewport.ColorTexture,
                m_viewport.ColorFormat, m_captureWidth, m_captureHeight, Diligent.RHI.ResourceState.ShaderRead,
                frame.Fence, frame.FenceValue, m_captureX, m_captureY, m_renderWidth, m_renderHeight);
        }
    }

    public override void OnClose()
    {
        // Before the sources it replaced are torn down.
        DropScriptedInput();
        Stop();

        // The key is this page, about to go.
        m_render?.ClearViewportQuality(this);
        m_input?.ClearSourceProviderIf(m_viewportSource);
        m_applicationRun?.SetInputSource(m_input?.ShellSource);
        if (m_applicationRun != null)
        {
            // They point at this page, which is going.
            m_applicationRun.SetExitRequest(null);
            m_applicationRun.Quality.SetOnChoose(null);
            m_applicationRun.Quality.Clear();
            m_applicationRun.Display.Clear();
            m_app?.ReleaseInstance(m_applicationRun);
        }

        m_applicationRun = null;
        if (m_host.Graphics != null)
        {
            // A copy in flight completes first: freeing its buffer in flight is the device's
            // error (the scene viewport's, 2026-10-25).
            m_capture.Finish(m_host.Graphics.Raw);

            // The readback buffer, while the device lives.
            m_capture.Release(m_host.Graphics.Raw);
        }
    }

    /// The content's part with this id, as a T; null when it has none.
    private T? Find<T>(string id)
        where T : Node => m_content?.FindElement(id) as T;

    /// The bar from the markup: the transport, the resolutions and the phone.
    private void BindBar()
    {
        m_restartButton = Find<ButtonBase>("game-restart");
        m_playButton = Find<ButtonBase>("game-play");
        m_pauseToggle = Find<ButtonBase>("game-pause");
        m_stopButton = Find<ButtonBase>("game-stop");
        m_stateLabel = Find<Label>("game-state");
        m_sceneLabel = Find<Label>("game-scene");
        m_cookBadge = Find<Label>("game-cook");

        m_restartButton?.SetOnClick(() =>
        {
            Stop();
            Play();
        });

        m_playButton?.SetOnClick(Play);
        m_pauseToggle?.SetOnToggled(paused =>
        {
            if ((m_scene != null) && m_running)
            {
                m_scene.SetSimulationEnabled(!paused);
            }

            RefreshToolbar();
        });

        m_stopButton?.SetOnClick(Stop);
        BindResolution();
        BindQuality();
    }

    /// The kit's transport as the run is now: Play while stopped, Pause and Stop while it runs (or
    /// waits for the cook), Restart either way; its state named beside it (Playing, Paused, a
    /// behaviour's fault) and the scene it runs.
    private void RefreshToolbar()
    {
        bool faulted = m_running && (RunBehaviorState == PieRunBehaviorState.Faulted);
        bool paused = m_running && (m_pauseToggle != null) && m_pauseToggle.Checked;

        if (m_playButton != null)
        {
            m_playButton.Enabled = !m_running && !m_pendingPlay;
        }

        if (m_pauseToggle != null)
        {
            m_pauseToggle.Enabled = m_running;
        }

        if (m_stopButton != null)
        {
            m_stopButton.Enabled = m_running || m_pendingPlay;
        }

        if ((m_cookBadge != null) && (m_cookBadge.Displayed != m_pendingPlay))
        {
            m_cookBadge.Displayed = m_pendingPlay;
        }

        if (m_stateLabel != null)
        {
            string state = !m_running
                ? "Stopped"
                : (faulted ? "Behavior error" : (paused ? "Paused" : "Playing"));
            string kind = !m_running
                ? "stopped"
                : (faulted ? "faulted" : (paused ? "paused" : "playing"));
            if (m_stateLabel.Text != state)
            {
                m_stateLabel.Text = state;
                foreach (string old in (string[])["stopped", "faulted", "paused", "playing"])
                {
                    m_stateLabel.RemoveClass(old);
                }

                m_stateLabel.AddClass(kind);
                m_stateLabel.Tooltip = faulted ? RunBehaviorFault : string.Empty;
            }
        }

        if (m_sceneLabel != null)
        {
            string scene = m_running ? m_sceneTitle : string.Empty;
            if (m_sceneLabel.Text != scene)
            {
                m_sceneLabel.Text = scene;
            }
        }
    }
}
