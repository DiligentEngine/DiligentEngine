using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Audio.Resource;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Engine.Audio;
using Diligent.Engine.DefaultApp;
using Diligent.Engine.GUI;
using Diligent.Engine.Project;
using Diligent.Engine.Render;
using Diligent.Engine.Run;
using Diligent.Engine.Scenes;
using Diligent.Fonts.Resource;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Input.Resource;
using Diligent.Resource;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Scenes;
using Diligent.VFS;
using Diligent.VFS.Pak;

using static Diligent.Core.SystemPaths;
using static Diligent.Xml.Serialization.XmlFormat;

using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Engine.Player;

/// The generic game runner: a project with NO native game code at all.
///
/// The engine's subsystems, the project's content, and its default scene. Two layouts are
/// understood, and a staged distribution WINS where both are present, because a distribution can
/// sit inside the project tree it was built from.
///
/// The project's run behaviour is launched before the scene, so a game's own code can own boot
/// entirely: a project with no default scene and a running behaviour has something to run.
public class PlayerApplication : DefaultApplication
{
    /// The engine's logo the default loading screen shows, compiled into the player so a game
    /// needs no file of it.
    ///
    /// The Beef read it at COMPTIME (`Compiler.ReadText`). C# has no such read, so the file is an
    /// embedded resource of this assembly and is read out once on first use: compiled in either
    /// way, and no file beside the player.
    private static readonly Lazy<string> EngineLogo = new Lazy<string>(ReadEngineLogo);

    private readonly PlayerOptions m_options;

    private readonly ProjectSettings m_settings = new ProjectSettings();

    /// The user's settings (the saved quality choice, the mixer's volumes): read once, every
    /// section kept, and written whole, so one section never overwrites another.
    private readonly SettingsStore m_userSettings = new SettingsStore();

    /// The serializer factories the databases and the settings store hold: a database keeps the
    /// one it was given for as long as it lives.
    private readonly SerializerFactory m_binaryFactory =
        (stream, mode) => new BinarySerializerContext(stream, mode);

    private readonly SerializerFactory m_xmlFactory = XmlSerializerFactory();

    /// The game's root: the project directory, or the mount the host gave.
    private IFileSystem? m_root;

    /// Distribution only.
    private PakFileSystem? m_pak;

    // Project mode only.
    private NativeFileSystem? m_contentMount;
    private NativeFileSystem? m_cookedMount;

    /// Project mode: the authored scenes.
    private ContentDatabase? m_sourceDb;

    /// The products, and a distribution's scenes too.
    private ContentDatabase? m_contentDb;

    /// Project mode: what the resources read, the products over the sources, so the authored
    /// records a factory reads (a prefab, never cooked) come from the sources. A distribution's pak
    /// holds everything, so it has none.
    private LayeredContentDatabase? m_resourceDb;

    /// BORROWED: whichever of the source and content databases scenes come from.
    private ContentDatabase? m_sceneDb;

    /// BORROWED: the scene subsystem owns it.
    private Scene? m_scene;

    // The boot splash and the asynchronous load behind it.
    private SceneLoadHandle m_bootLoad;

    /// The splash on the GUI's overlay layer (null: none).
    private Node? m_guiSplash;

    /// The engine's own splash's bar (in m_guiSplash); null for an authored one.
    private ProgressBar? m_splashProgress;

    private string m_bootScenePath = string.Empty;
    private bool m_booting;

    public PlayerApplication(PlayerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        m_options = options;

        // The base owns the exit timer, so a smoke run and a --screenshot-exit run share one.
        SetExitAfterSeconds(options.ExitAfterSeconds);
    }

    /// The player draws everything through the frame's turn (the scene through its fit, its screens
    /// through the overlay view), so on a display that presents turned (a phone held away from its
    /// natural orientation) it draws pre-rotated and the display has no turning to do. A desktop's
    /// display presents as the window stands, and nothing changes there.
    public override RenderWindowDesc MainRenderWindow
    {
        get
        {
            RenderWindowDesc desc = RenderWindowDesc.Create();
            desc.PreRotate = true;
            desc.PresentMode = m_options.PresentMode;
            return desc;
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The project's content binds by reflection; see open question 6.")]
    public override void OnStartup(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        if (!OpenProject(host))
        {
            return;
        }

        // The base builds the resource manager and the standard factories over this database, and
        // registers the product types with them.
        SetContentDatabase((m_resourceDb != null) ? m_resourceDb : m_contentDb);
        base.OnStartup(host);

        // The game GUI's text input: the player owns its window, so the GUI drives the platform's
        // text input on it as a text field's focus moves. An editor leaves this null, its own GUI
        // owning that there.
        if ((Gui != null) && (host.Shell != null))
        {
            Gui.SetTextInputTarget(host.Shell.MainWindow);
        }

        // The plugins the project enables that this player links (the engine's, and a project's
        // own player's packages), after the base startup so a part finds the engine's subsystems,
        // and before the first scene, whose components may be theirs.
        PluginHost? plugins = CreatePluginHost(HostRole.Player);
        if (plugins != null)
        {
            ProjectPlugins.Load(plugins, m_settings, new PluginLoadReport());
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The startup scene and its resources bind by reflection; see open question 6.")]
    public override void OnLaunch(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        if (m_sceneDb == null)
        {
            return;
        }

        if (host.Subsystems.GetSubsystem<SceneSubsystem>() == null)
        {
            return;
        }

        Instance? instance = ResolveStartupScene(host);
        if ((instance == null) && !string.IsNullOrEmpty(m_options.SceneOverride))
        {
            return;
        }

        ApplyProjectBindings(host);

        // The game's saves live beside the user's settings, the global store read before the game
        // launches.
        {
            string savesName = ProjectLayout.SavesFolderName(m_settings.Name);
            Instance.SetSavesFolder(Core.IO.Path.Join(GetUserDataDirectory(), savesName));
        }

        // The run behaviour launches FIRST: its start may load the first level itself, and a
        // startup scene, when the manifest names one, loads behind it. The player's one run plays
        // one session, from here to OnExit.
        Instance.Start();
        LoadAndStartRunBehavior();

        if (instance != null)
        {
            BeginBootScene(host, instance);
        }
        else if (RunBehaviorRunning)
        {
            GlobalLogger.Log(LogLevel.Information,
                $"Player: no startup scene; the run behaviour owns boot");
        }
        else
        {
            GlobalLogger.Log(LogLevel.Information,
                $"Player: no startup scene resolved, and no run behaviour to own boot, so nothing is running");
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The boot load's scene resolves its resources by reflection; see open question 6.")]
    public override void OnUpdate(IApplicationHost host, float deltaTime)
    {
        base.OnUpdate(host, deltaTime);

        if (m_booting)
        {
            DriveBoot(host);
        }
    }

    public override void OnExit(IApplicationHost host)
    {
        StopRunBehavior();

        // Its session ends: whatever follows the run's lifecycle hears it.
        Instance.Stop();
        SetPrimaryScene(null);
        m_scene?.Stop();

        // The run's scenes go now, while the subsystems are alive; m_scene was one of them.
        base.OnExit(host);
        m_scene = null;
    }

    public override void OnShutdown(IApplicationHost host)
    {
        CaptureUserAudioSettings();

        // Releases the products while the device is still alive.
        base.OnShutdown(host);
    }

    /// A loaded level gets the player's full activation: a camera, then the base's start and
    /// simulation. The load's scene is the run's current one from here.
    protected override void ApplyLoadedSceneActivation(Scene? scene)
    {
        EnsureCameraOn(scene);
        base.ApplyLoadedSceneActivation(scene);
        m_scene = scene;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // The Beef freed each of these by hand; none of them holds anything but memory here,
            // and the mount the host gave (an Android app's over its APK) is the one exception, so
            // it is the one disposed.
            (m_root as IDisposable)?.Dispose();
        }

        base.Dispose(disposing);
    }

    /// A scene with no camera renders nothing at all, which looks like a broken build rather than
    /// an unfinished one, so one is added and the omission is said out loud.
    private static void EnsureCameraOn(Scene? scene)
    {
        if (scene == null)
        {
            return;
        }

        CameraComponentManager? cameras = scene.GetSystem<CameraComponentManager>();
        if (cameras == null)
        {
            return;
        }

        bool hasCamera = false;
        cameras.ForEach((ref CameraComponent component, EntityHandle owner) => hasCamera = true);
        if (hasCamera)
        {
            return;
        }

        GlobalLogger.Log(LogLevel.Warning,
            $"Player: the scene has no camera, so a default one is added");

        EntityHandle entity = scene.CreateEntity("PlayerCamera");
        Transform transform = new Transform
        {
            Position = new Float3(8.0f, 6.0f, 10.0f),
            Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), 0.675f)
                * Quaternion.FromAxisAngle(new Float3(1, 0, 0), -0.42f),
        };
        scene.SetLocalTransform(entity, transform);
        _ = cameras.Add(entity);
    }

    /// The logo out of this assembly's resources; empty when it is not there, which leaves the
    /// loading screen's bar and line without it.
    private static string ReadEngineLogo()
    {
        System.IO.Stream? stream = typeof(PlayerApplication).Assembly
            .GetManifestResourceStream("Diligent.Engine.Player.EngineLogo.svg");
        if (stream == null)
        {
            return string.Empty;
        }

        using (stream)
        {
            using System.IO.StreamReader reader = new System.IO.StreamReader(stream);
            return reader.ReadToEnd();
        }
    }

    /// Opens whichever layout the project directory actually is. False means the run cannot
    /// continue, and it has already asked to exit.
    private bool OpenProject(IApplicationHost host)
    {
        if (m_options.GameRoot != null)
        {
            m_root = m_options.GameRoot;
            m_options.GameRoot = null;
        }
        else
        {
            m_root = new NativeFileSystem(m_options.ProjectDir);
        }

        // A distribution WINS when present: a staged one can sit inside a project tree.
        if ((m_options.ContentPak != null) || m_root.Exists(ProjectLayout.DistContentPak))
        {
            return OpenDistribution(host);
        }

        if (m_root.Exists(ProjectLayout.ManifestFile))
        {
            return OpenProjectTree(host);
        }

        GlobalLogger.Log(LogLevel.Error,
            $"Player: '{m_options.ProjectDir}' is neither a project nor a distribution: it has no manifest and no content pak");
        host.RequestExit(1);
        return false;
    }

    private bool OpenDistribution(IApplicationHost host)
    {
        if (m_options.ContentPak != null)
        {
            m_pak = m_options.ContentPak;
            m_options.ContentPak = null;
        }
        else
        {
            m_pak = new PakFileSystem(
                Core.IO.Path.Join(m_options.ProjectDir, ProjectLayout.DistContentPak));
        }

        if (!m_pak.IsValid
            || ProjectManifest.Load(m_root!, m_settings, ProjectLayout.DistManifestFile).IsError)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Player: the distribution at '{m_options.ProjectDir}' is unreadable");
            host.RequestExit(1);
            return false;
        }

        m_contentDb = new ContentDatabase(m_pak, m_binaryFactory,
            ProjectLayout.CookedAssetExtension);

        // The scenes live IN the pak, binary like every other product.
        m_sceneDb = m_contentDb;
        SetSceneDatabase(m_sceneDb);

        GlobalLogger.Log(LogLevel.Information,
            $"Player: distribution mode, {m_pak.EntryCount} pak entries");
        return true;
    }

    private bool OpenProjectTree(IApplicationHost host)
    {
        if (ProjectManifest.Load(m_root!, m_settings).IsError)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Player: the project manifest at '{m_options.ProjectDir}' is unreadable");
            host.RequestExit(1);
            return false;
        }

        m_contentMount = new NativeFileSystem(
            Core.IO.Path.Join(m_options.ProjectDir, ProjectLayout.ContentDir));
        m_cookedMount = new NativeFileSystem(
            Core.IO.Path.Join(m_options.ProjectDir, ProjectLayout.CookedDir));

        m_sourceDb = new ContentDatabase(m_contentMount, m_xmlFactory,
            ProjectLayout.SourceAssetExtension);
        m_contentDb = new ContentDatabase(m_cookedMount, m_binaryFactory,
            ProjectLayout.CookedAssetExtension);

        // Read once, at start: the player is not an editor, and nothing here changes them.
        m_resourceDb = new LayeredContentDatabase(m_contentDb, m_sourceDb);

        // The authored scenes, with the products (and the prefabs) coming through the resources. A
        // scene is never loaded through a reference, so scenes are read from the sources.
        m_sceneDb = m_sourceDb;
        SetSceneDatabase(m_sceneDb);
        return true;
    }

    /// The manifest's run behaviour is a cooked BehaviorClass, bound from the content database by
    /// id. None is fine; one that does not resolve is an error the run survives.
    [RequiresUnreferencedCode(
        "A behaviour's properties are reached by reflection; see open question 6.")]
    private void LoadAndStartRunBehavior()
    {
        Guid behaviorId = m_settings.RunBehaviorId;
        if ((behaviorId == Guid.Empty) || (Resources == null))
        {
            return;
        }

        Diligent.Behavior.Resource.BehaviorClass? behaviorClass =
            Resources.Bind<Diligent.Behavior.Resource.BehaviorClass>(behaviorId).Get;
        if (behaviorClass == null)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Player: the run behaviour asset did not resolve");
            return;
        }

        _ = StartRunBehavior(behaviorClass);
    }

    /// The override first, then the manifest's identifier, which survives a rename, then its path
    /// mirror.
    private Instance? ResolveStartupScene(IApplicationHost host)
    {
        if (!string.IsNullOrEmpty(m_options.SceneOverride))
        {
            Instance? instance = m_sceneDb!.GetInstanceByPath(m_options.SceneOverride);

            // An EXPLICIT scene that did not resolve is a user error, unlike an absent default,
            // which simply means there is none.
            if (instance == null)
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"Player: the requested scene '{m_options.SceneOverride}' did not resolve");
                host.RequestExit(1);
            }

            return instance;
        }

        if (m_settings.DefaultSceneId != Guid.Empty)
        {
            Instance? instance = m_sceneDb!.GetInstance(m_settings.DefaultSceneId);
            if (instance != null)
            {
                return instance;
            }
        }

        if (!string.IsNullOrEmpty(m_settings.DefaultScene))
        {
            return m_sceneDb!.GetInstanceByPath(m_settings.DefaultScene);
        }

        return null;
    }

    /// Everything the project asked the engine for: the input map, the multisampling, the mixer,
    /// the per user volumes, and the GUI's fonts and sheets.
    private void ApplyProjectBindings(IApplicationHost host)
    {
        BindInputMap();
        LoadUserSettings();
        ApplyQuality(host);
        ApplyPresentMode(host);
        BindAudio();
        BindUserAudioSettings();
        BindGuiFontsAndSheets();

        // The resolution the game draws at, fitted into whatever window it got.
        SetRenderResolution(m_settings.RenderWidth, m_settings.RenderHeight,
            m_settings.RenderFit);

        // Presented turned on a window of the other shape.
        SetOrientation(m_settings.Orientation);
    }

    /// The project's default map, onto the PRIMARY instance's own runtime. Unset or unresolved
    /// binds no actions at all.
    private void BindInputMap()
    {
        if ((Input == null) || (m_settings.DefaultInputMapId == Guid.Empty)
            || (Resources == null))
        {
            return;
        }

        InputMapResource? map = Resources.Bind<InputMapResource>(
            m_settings.DefaultInputMapId).Get;
        if (map == null)
        {
            GlobalLogger.Log(LogLevel.Warning, $"Player: the default input map did not resolve");
            return;
        }

        Instance.SetInputMap(map.Map);
        GlobalLogger.Log(LogLevel.Information,
            $"Player: input map bound, {map.Map.Sets.Count} set(s)");
    }

    /// The quality level the game starts at (the player's saved choice, else its export preset's,
    /// else the project's), set before the first scene: its MSAA count, antialiasing and tiers over
    /// what the scenes ask for. The subsystem clamps the count per view to what the device can do
    /// (2x is 1x on WebGPU). A game that lists no levels runs at the engine's own highest. The run
    /// offers the levels to the game: a choice plays at once and is kept for the next run.
    private void ApplyQuality(IApplicationHost host)
    {
        RenderSubsystem? render = host.Subsystems.GetSubsystem<RenderSubsystem>();
        if (render == null)
        {
            return;
        }

        Guid start = QualityChoice.Offer(Instance.Quality, m_settings, Resources,
            QualityChoice.Saved(m_userSettings));

        // --quality: this run's level by its label, for measuring a level or trying it; a label the
        // game does not offer leaves the start as it was.
        if (!string.IsNullOrEmpty(m_options.QualityOverride))
        {
            Guid asked = Instance.Quality.Find(m_options.QualityOverride);
            if (asked != Guid.Empty)
            {
                Instance.Quality.CurrentId = start = asked;
            }
            else
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Player: --quality '{m_options.QualityOverride}': the game offers no level of that label");
            }
        }

        RenderQualityLevel? quality = (start != Guid.Empty)
            ? Resources!.Bind<RenderQualityLevel>(start).Get
            : null;
        if (quality != null)
        {
            render.SetQuality(quality.Values);
            GlobalLogger.Log(LogLevel.Information,
                $"Player: quality level '{quality.Values.Label}' ({quality.Values.MsaaSamples}x MSAA)");
        }
        else
        {
            GlobalLogger.Log(LogLevel.Information,
                $"Player: quality: the engine's own highest ({render.Quality.MsaaSamples}x MSAA)");
        }

        Instance.Quality.SetOnChoose(id =>
        {
            RenderQualityLevel? chosen = Resources?.Bind<RenderQualityLevel>(id).Get;
            if (chosen == null)
            {
                return;
            }

            render.SetQuality(chosen.Values);
            QualityChoice.Keep(m_userSettings, id);
            SaveUserSettings();
            GlobalLogger.Log(LogLevel.Information,
                $"Player: quality level '{chosen.Values.Label}' chosen");
        });
    }

    /// How the window presents: --present-mode for this run, else the player's saved choice, else
    /// the project's (an export preset's in a dist). The run offers the modes to the game: a choice
    /// presents at once and is kept for the next run.
    private void ApplyPresentMode(IApplicationHost host)
    {
        DisplayOptions display = Instance.Display;
        string start = DisplayModes.StartupPresentMode(m_settings,
            DisplayModes.Saved(m_userSettings), m_options.PresentModeOverride);
        if (!string.IsNullOrEmpty(m_options.PresentModeOverride)
            && (start != m_options.PresentModeOverride))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Player: --present-mode '{m_options.PresentModeOverride}': no mode has that name (vsync, mailbox or immediate)");
        }

        DisplayModes.Offer(display, start);
        RenderWindow? window = host.MainRenderWindow;
        if (window != null)
        {
            if (PresentModes.Find(start, out RHI.PresentMode mode)
                && (window.PresentMode != mode) && !window.SetPresentMode(mode))
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Player: the window cannot present as '{start}'");
            }

            display.CurrentMode = PresentModes.Name(window.PresentMode);
        }

        GlobalLogger.Log(LogLevel.Information,
            $"Player: present mode '{display.CurrentMode}'");
        display.SetOnChoose(name =>
        {
            RenderWindow? shown = host.MainRenderWindow;
            if (!PresentModes.Find(name, out RHI.PresentMode chosen)
                || ((shown != null) && !shown.SetPresentMode(chosen)))
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Player: the window cannot present as '{name}'; it keeps the mode it had");
                return false;
            }

            DisplayModes.Keep(m_userSettings, name);
            SaveUserSettings();
            GlobalLogger.Log(LogLevel.Information, $"Player: present mode '{name}' chosen");
            return true;
        });
    }

    /// The user's settings file, read once: &lt;userdata&gt;/&lt;project&gt;.user.settings.xml.
    /// Absent on a first run.
    private void LoadUserSettings()
    {
        AudioSettings.RegisterAll();
        DefaultAppUserSettings.RegisterAll();
        NativeFileSystem userFs = new NativeFileSystem(GetUserDataDirectory());
        IStream? stream = userFs.Open(UserSettingsFileName(), Core.IO.FileMode.Read);
        if (stream == null)
        {
            return;
        }

        try
        {
            if (m_userSettings.Load(stream, m_xmlFactory).IsError)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Player: the user settings did not read; the defaults stand");
            }
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }

    /// Writes the user's settings whole, every section.
    private void SaveUserSettings()
    {
        string dataDir = GetUserDataDirectory();
        _ = Core.IO.FileSystem.CreateDirectory(dataDir);
        NativeFileSystem userFs = new NativeFileSystem(dataDir);
        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        if (m_userSettings.Save(buffer, m_xmlFactory).IsError)
        {
            return;
        }

        if (userFs.Save(UserSettingsFileName(), buffer.Bytes).IsOk)
        {
            PersistUserData();
        }
    }

    /// The project's mixer. Unset or unresolved leaves the built in neutral layout.
    private void BindAudio()
    {
        if ((Audio == null) || (Audio.Engine == null)
            || (m_settings.DefaultBusLayoutId == Guid.Empty) || (Resources == null))
        {
            return;
        }

        AudioBusLayoutResource? layout = Resources.Bind<AudioBusLayoutResource>(
            m_settings.DefaultBusLayoutId).Get;
        if (layout == null)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Player: the default bus layout did not resolve");
            return;
        }

        Audio.Engine.ApplyBusLayout(layout.Layout);
        GlobalLogger.Log(LogLevel.Information, $"Player: audio bus layout applied");
    }

    /// The per user volumes (a section of the user's settings), applied ON TOP of the layout: a
    /// user's slider is absolute. Absent on a first run, and captured back at shutdown so a change
    /// made in game persists without anything asking it to.
    private void BindUserAudioSettings()
    {
        if ((Audio == null) || (Audio.Engine == null))
        {
            return;
        }

        AudioUserSettings? audio = m_userSettings.Find<AudioUserSettings>();
        if (audio != null)
        {
            audio.ApplyTo(Audio.Engine);
            GlobalLogger.Log(LogLevel.Information, $"Player: user audio settings applied");
        }
    }

    /// The engine GUI: the project's fonts (the default and the others, each a family) and its
    /// sheets, in order. The default is a cooked font; unset or unresolved leaves the GUI's built in
    /// font, WHICH A DISTRIBUTION DOES NOT HAVE: a distributed game needs it bound for any text.
    private void BindGuiFontsAndSheets()
    {
        if ((Gui == null) || (Resources == null))
        {
            return;
        }

        // A hold per font bound: the GUI's font service points into each product.
        List<ResourceHold?> owners = [];
        Font? defaultFont = null;
        if (m_settings.DefaultUiFontId != Guid.Empty)
        {
            Proxy<Font> proxy = Resources.Bind<Font>(m_settings.DefaultUiFontId);
            owners.Add(new ResourceHold(proxy.Handle));
            defaultFont = proxy.Get;
            if (defaultFont != null)
            {
                GlobalLogger.Log(LogLevel.Information, $"Player: default UI font bound");
            }
            else
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Player: the default UI font did not resolve");
            }
        }
        else
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Player: no default UI font is set in the project, so game UI text will not render in a distribution");
        }

        List<Font?> others = [];
        foreach (Guid id in m_settings.UiFontIds)
        {
            Proxy<Font> proxy = Resources.Bind<Font>(id);
            Font? font = proxy.Get;
            if (font != null)
            {
                others.Add(font);
                owners.Add(new ResourceHold(proxy.Handle));
            }
            else
            {
                GlobalLogger.Log(LogLevel.Warning, $"Player: UI font {id} did not resolve");
            }
        }

        Gui.SetFonts(defaultFont, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(others),
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(owners));
        Gui.SetStyleSheets(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(
            m_settings.GuiStyleSheetIds));
    }

    /// Pushes the splash, then loads the scene BEHIND it, with the update driving both.
    [RequiresUnreferencedCode(
        "The scene's resolve and its prefabs walk components by reflection; see open question 6.")]
    private void BeginBootScene(IApplicationHost host, Instance instance)
    {
        m_bootScenePath = instance.GetPath();

        PushSplash();

        m_bootLoad = Instance.LoadSceneAsync(instance, Resources!);

        if (m_bootLoad.Failed)
        {
            PopSplash();
            GlobalLogger.Log(LogLevel.Error,
                $"Player: the scene '{m_bootScenePath}' failed to load");
            host.RequestExit(1);
            return;
        }

        m_booting = true;

        // Painted once before the first pump, so the splash is on screen immediately.
        DriveSplash(0.0f);
    }

    private void DriveBoot(IApplicationHost host)
    {
        DriveSplash(m_bootLoad.Progress);
        if (!m_bootLoad.IsComplete)
        {
            return;
        }

        m_booting = false;
        Scene? activated = Instance.ActivateLoadedScene(ref m_bootLoad);
        PopSplash();

        if (activated == null)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Player: the scene '{m_bootScenePath}' failed to activate");
            host.RequestExit(1);
            return;
        }

        m_scene = activated;
        EnsureCameraOn(m_scene);
        m_scene.Start();
        m_scene.SetSimulationEnabled(true);
        SetPrimaryScene(m_scene);

        GlobalLogger.Log(LogLevel.Information,
            $"Player: running the scene '{m_bootScenePath}'");
    }

    /// Writes the volumes back, with the rest of the user's settings, so a change made in game
    /// survives the run.
    private void CaptureUserAudioSettings()
    {
        if ((Audio == null) || (Audio.Engine == null))
        {
            return;
        }

        m_userSettings.Section<AudioUserSettings>().CaptureFrom(Audio.Engine);
        m_userSettings.MarkChanged<AudioUserSettings>();
        SaveUserSettings();
    }

    private string UserSettingsFileName() =>
        (string.IsNullOrEmpty(m_settings.Name) ? "project" : m_settings.Name)
        + ".user.settings.xml";

    /// The engine GUI's splash, when the project names one (GuiLoadingDocumentId): on the GUI's
    /// overlay layer, its progress the GUI's data value `bootProgress`. False when there is none or
    /// it does not resolve, and the engine's own shows instead.
    private bool PushGuiSplash()
    {
        if ((Gui == null) || (m_settings.GuiLoadingDocumentId == Guid.Empty)
            || (Resources == null))
        {
            return false;
        }

        Diligent.GUI.Resources.GuiDocument? document = Resources
            .Bind<Diligent.GUI.Resources.GuiDocument>(m_settings.GuiLoadingDocumentId).Get;
        if (document == null)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Player: the GUI loading screen did not resolve; the engine's own shows");
            return false;
        }

        SetBootProgress(0.0f);
        m_guiSplash = Gui.PushOverlay(document);
        return m_guiSplash != null;
    }

    private void SetBootProgress(float progress) =>
        Gui!.GuiContext.Data.Set("bootProgress", new Variant((double)progress));

    private void PushSplash()
    {
        if (PushGuiSplash() || (Gui == null))
        {
            return;
        }

        // None authored: the engine's own, with its logo.
        GuiLoadingScreen screen = GuiLoadingScreen.Build(EngineLogo.Value);
        m_guiSplash = screen.Root;
        m_splashProgress = screen.Progress;
        Gui.PushOverlay(m_guiSplash);
    }

    private void PopSplash()
    {
        if (m_guiSplash != null)
        {
            Gui?.RemoveOverlay(m_guiSplash);
            m_guiSplash = null;
        }

        m_splashProgress = null;
    }

    private void DriveSplash(float progress)
    {
        if ((m_guiSplash == null) || (Gui == null))
        {
            return;
        }

        if (m_splashProgress != null)
        {
            // The engine's own.
            m_splashProgress.Value = progress;
        }
        else
        {
            SetBootProgress(progress);
        }
    }
}
