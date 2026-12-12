using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Audio.Resource;
using Diligent.Behavior.Resource;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Engine.DefaultApp;
using Diligent.Run;
using Diligent.Engine.Audio;
using Diligent.Engine.Render;
using Diligent.Input;
using Diligent.Input.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;

namespace Diligent.Editor.Play;

/// Starting and stopping a run: the default scene into the instance, the run behavior, the input
/// map and bus layout, and following the scene the game switches to.
public sealed partial class GameEditorPage
{
    /// The sound, BORROWED: the hear-all preference (the run's stop, pause and focus reach it
    /// through the run). Null with no audio.
    private AudioSubsystem? Audio => m_host.Subsystems.GetSubsystem<AudioSubsystem>();

    /// The interface's StopRun, which CA1716 renamed: the page's own method keeps the Beef's name,
    /// which is what the bar's Stop button and OnClose call.
    public void StopRun() => Stop();

    public void Stop()
    {
        // A Stop while waiting for the cook cancels the deferred start.
        m_pendingPlay = false;
        if (!m_running && (m_scene == null))
        {
            return;
        }

        TearDownRun();
    }

    [RequiresUnreferencedCode("Loads a scene, which reads its components by reflection.")]
    private void StartRunNow()
    {
        if (m_running || (m_scenes == null) || (m_context.Project == null))
        {
            return;
        }

        EditorProject project = m_context.Project;
        Instance? instance = null;
        if (project.Settings.DefaultSceneId != Guid.Empty)
        {
            instance = project.SourceDb.GetInstance(project.Settings.DefaultSceneId);
        }

        if ((instance == null) && (project.Settings.DefaultScene.Length != 0))
        {
            instance = project.SourceDb.GetInstanceByPath(project.Settings.DefaultScene);
        }

        if (instance == null)
        {
            GlobalLogger.Log(LogLevel.Information,
                $"Editor: Game: no default scene - the run behavior owns boot.");
        }

        m_frameCount = 0;
        m_stoppedRunTime = 0;
        if (m_applicationRun != null)
        {
            // Run time counts from this start.
            m_applicationRun.ResetRunClock();

            // A Game tab keeps its own saves in the project's ignored Editor/ folder, so testing
            // never touches a player's saves.
            m_applicationRun.SetSavesFolder(project.PlaySavesFolder());

            // The project's levels as they are at this start, for the run's behaviours.
            _ = QualityChoice.Offer(m_applicationRun.Quality, project.Settings,
                m_context.Resources, Guid.Empty);
            SyncQualityChoice();

            // How the game asks to present (Display): the project's mode at the first start, a
            // behaviour's choice kept for the session. Nothing presents in it: the tab draws in the
            // editor's windows, which present as the editor's preferences say.
            string previous = m_applicationRun.Display.CurrentMode;
            DisplayModes.Offer(m_applicationRun.Display,
                DisplayModes.StartupPresentMode(project.Settings, previous));
            StartRunBehaviorFromProject();
        }

        if (instance != null)
        {
            // Through the INSTANCE when there is one: its scenes belong to its run, so their
            // behaviours run on the run's behaviour host, where Input and Run live. The bare
            // group's scenes have no run and use the subsystem's default host, where a behaviour
            // reading Input faults.
            Diligent.Scenes.Scene? startScene = (m_applicationRun != null)
                ? m_applicationRun.CreateScene(instance.Name)
                : m_fallbackScenes.CreateScene(instance.Name);
            if ((startScene == null) || SceneStorage.LoadScene(instance, startScene).IsError)
            {
                m_context.Notify(NoticeKind.Error, "Game: default scene failed to load.");

                // Undone as a Stop undoes a run: the behaviour started above, the scenes. Left
                // wired, the editor would call into this tab once closed.
                TearDownRun();
                return;
            }

            if (m_context.Resources != null)
            {
                SceneResolve.ResolveSceneResources(startScene, m_context.Resources);

                // The prefabs it places come from the run's resources, as a level the game loads
                // later does, so the run places a prefab as it spawns one.
                if (startScene.PendingPrefabInstanceCount > 0)
                {
                    ScenePrefabs.ResolveScenePrefabs(startScene, m_context.Resources);
                    SceneResolve.ResolveSceneResources(startScene, m_context.Resources);
                }
            }

            EnsureCamera(startScene);
            startScene.Start();
            startScene.SetSimulationEnabled(true);
            if (m_applicationRun != null)
            {
                m_applicationRun.SetScene(startScene);
            }
            else
            {
                // No instance to track a current scene.
                m_scene = startScene;
            }
        }

        m_running = true;

        // The run's session: whatever follows the run's lifecycle hears it.
        m_applicationRun?.Start();
        if (m_pauseToggle != null)
        {
            m_pauseToggle.Checked = false;
        }

        if (m_applicationRun != null)
        {
            m_scene = m_applicationRun.GetScene();
        }

        m_sceneTitle = m_scene?.Name ?? "(no scene)";
        BindInput();
        BindBusLayout();

        // The tab Play was pressed in is the one played (and heard).
        if ((m_app?.Runs != null) && (m_applicationRun != null))
        {
            m_app.Runs.SetFocused(m_applicationRun);
        }

        GlobalLogger.Log(LogLevel.Information,
            $"Editor: Game: running scene '{m_sceneTitle}'");
        RefreshToolbar();
    }

    /// Undoes whatever a run set up, however far its start got: the behaviour, the scenes, the
    /// input. Stop and every failed start end through it.
    private void TearDownRun()
    {
        // A stopped run scripts nothing.
        DropScriptedInput();
        if (m_input != null)
        {
            // An empty map: the run's actions die with it.
            m_input.SetMap(new InputMap());
            m_input.SetSourceProvider(m_viewportSource, null);
        }

        if (m_running && (m_applicationRun != null))
        {
            m_stoppedRunTime = m_applicationRun.RunTime;
        }

        m_applicationRun?.StopRunBehavior();

        // The run's session ends: its sound fades out and its screens go with it, as everything
        // following the run's lifecycle hears (another tab's run and the editor's own play on).
        m_applicationRun?.Stop();

        List<Diligent.Scenes.Scene> active = [.. SceneGroup.ActiveScenes];
        foreach (Diligent.Scenes.Scene s in active)
        {
            s.Stop();
        }

        if (m_applicationRun != null)
        {
            m_applicationRun.ClearScenes();
        }
        else
        {
            m_fallbackScenes.Clear();
        }

        m_scene = null;
        m_running = false;

        // The run's last frame does not linger.
        m_viewport.ClearPicture();
        RefreshToolbar();
    }

    /// The game may have switched scenes; follow it, and drop the ones it left.
    private void FollowInstanceScene()
    {
        if (!m_running || (m_applicationRun == null))
        {
            return;
        }

        Diligent.Scenes.Scene? current = m_applicationRun.GetScene();
        if (current == m_scene)
        {
            return;
        }

        // May be null: a behaviour that unloaded without loading.
        m_scene = current;

        List<Diligent.Scenes.Scene> outgoing = [];
        foreach (Diligent.Scenes.Scene s in SceneGroup.ActiveScenes)
        {
            if (s != m_scene)
            {
                outgoing.Add(s);
            }
        }

        foreach (Diligent.Scenes.Scene s in outgoing)
        {
            s.Stop();

            // Drops any matching tracked load too.
            m_applicationRun.DestroyScene(s);
        }

        m_input?.SetSourceProvider(ActiveSource, m_scene);
        if (m_scene != null)
        {
            EnsureCamera(m_scene);
            if ((m_pauseToggle != null) && m_pauseToggle.Checked)
            {
                m_scene.SetSimulationEnabled(false);
            }

            m_sceneTitle = m_scene.Name;
        }
        else
        {
            m_sceneTitle = "(no scene)";
        }

        GlobalLogger.Log(LogLevel.Information,
            $"Editor: Game: running scene '{m_sceneTitle}'");
        RefreshToolbar();
    }

    /// A scene with no camera gets a default one, so a run is never a black screen.
    private static void EnsureCamera(Diligent.Scenes.Scene scene)
    {
        CameraComponentManager? cameras = scene.GetSystem<CameraComponentManager>();
        if ((cameras == null) || (cameras.ComponentCount > 0))
        {
            return;
        }

        GlobalLogger.Log(LogLevel.Warning,
            $"Editor: Game: scene has no camera - adding a default one");
        EntityHandle e = scene.CreateEntity("PlayerCamera");
        scene.SetLocalTransform(e, new Transform
        {
            Position = new Float3(8.0f, 6.0f, 10.0f),
            Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), 0.675f)
                * Quaternion.FromAxisAngle(new Float3(1, 0, 0), -0.42f),
        });

        _ = cameras.Add(e);
    }

    private void BindInput()
    {
        if (m_input == null)
        {
            return;
        }

        m_viewportSource.Viewport = m_viewport;
        m_viewportSource.ShellInput = m_shellInput;
        m_input.SetSourceProvider(ActiveSource, m_scene);
        m_applicationRun?.SetInputSource(ActiveSource);

        Guid mapId = m_context.Project!.Settings.DefaultInputMapId;
        if ((mapId == Guid.Empty) || (m_context.Resources == null))
        {
            return;
        }

        InputMapResource? map = m_context.Resources.Bind<InputMapResource>(mapId).Get;
        if (map != null)
        {
            m_applicationRun?.SetInputMap(map.Map);
            GlobalLogger.Log(LogLevel.Information, $"Editor: Game: input map bound");
        }
        else
        {
            m_context.Notify(NoticeKind.Warning, "Game: default input map is not cooked yet.");
        }
    }

    /// The run follows the tab: the host's pause and the focus, and the sound the hear-all
    /// preference.
    private void SyncRunAudio()
    {
        AudioSubsystem? audio = Audio;
        if ((audio == null) || (m_applicationRun == null))
        {
            return;
        }

        bool hearAll = GameAudioEditorSettings.HearAllRunsPreference(m_context);
        if (audio.HearAllRuns != hearAll)
        {
            audio.SetHearAllRuns(hearAll);
        }

        if (!m_running)
        {
            return;
        }

        // The toolbar's pause freezes the run's sound with the game (a game's own pause menu is
        // time scale nought, the game's business: its music plays on).
        bool paused = (m_pauseToggle != null) && m_pauseToggle.Checked;

        // The host's pause: the run (its sound with it) hears it once per change.
        m_applicationRun.SetPaused(paused);

        // Clicking into this tab's viewport makes its run the one played, and the one heard.
        RunRegistry? runs = m_app?.Runs;
        if (m_viewport.IsFocused && (runs != null)
            && !ReferenceEquals(runs.Focused, m_applicationRun))
        {
            runs.SetFocused(m_applicationRun);
        }
    }

    private void BindBusLayout()
    {
        AudioSubsystem? audio = m_host.Subsystems.GetSubsystem<AudioSubsystem>();
        if (audio?.Engine == null)
        {
            return;
        }

        Guid layoutId = m_context.Project!.Settings.DefaultBusLayoutId;
        if ((layoutId == Guid.Empty) || (m_context.Resources == null))
        {
            return;
        }

        AudioBusLayoutResource? layout =
            m_context.Resources.Bind<AudioBusLayoutResource>(layoutId).Get;
        if (layout != null)
        {
            audio.Engine.ApplyBusLayout(layout.Layout);
            GlobalLogger.Log(LogLevel.Information, $"Editor: Game: audio bus layout applied");
        }
        else
        {
            m_context.Notify(NoticeKind.Warning, "Game: default bus layout is not cooked yet.");
        }
    }

    private void StartRunBehaviorFromProject()
    {
        Guid behaviorId = m_context.Project!.Settings.RunBehaviorId;
        if ((behaviorId == Guid.Empty) || (m_context.Resources == null))
        {
            return;
        }

        BehaviorClass? behaviorClass = m_context.Resources.Bind<BehaviorClass>(behaviorId).Get;
        if (behaviorClass == null)
        {
            m_context.Notify(NoticeKind.Warning,
                "Game: the run behavior asset was not found.");
            return;
        }

        if ((m_applicationRun == null) || !m_applicationRun.StartRunBehavior(behaviorClass))
        {
            m_context.Notify(NoticeKind.Error,
                "Game: the run behavior did not start (see Console).");
        }
    }
}
