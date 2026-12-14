using System;
using System.Collections.Generic;
using Diligent.Audio;
using Diligent.Audio.Resource;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Engine.Render;
using Diligent.Engine.Scenes;
using Diligent.Resource;
using Diligent.Run;
using Diligent.Runtime;
using Diligent.Scenes;
using Diligent.Settings;
using static Diligent.Core.Math;
using static Diligent.Profiling.GlobalProfiler;

namespace Diligent.Engine.Audio;

/// The application level audio broker.
///
/// It owns the ONE engine, hands it to every scene's audio system, pushes the winning listeners, and
/// carries the engine global one shot surface that needs no entity at all.
public sealed class AudioSubsystem : Subsystem, ISceneObserver, IRunListener, IDisposable
{
    private const float RunFadeSeconds = 0.1f;

    private readonly List<SceneEntry> m_systems = [];

    /// Keyed by the cue's InstanceId, never its address: a cue freed and another made at the same
    /// address must not inherit the first one's variant history.
    private readonly Dictionary<ulong, CueOneShotState> m_cueOneShotState = [];

    /// The resources behind voices played by id or path, held while each plays
    /// (HoldWhilePlaying).
    private readonly List<(VoiceHandle Voice, ResourceHold Hold)> m_voiceHolds = [];

    /// Warned once per content path, so a mistyped path does not flood the log.
    private readonly HashSet<string> m_warnedPaths = [];

    private readonly List<RunEntry> m_runs = [];
    private readonly List<EndingRun> m_endingRuns = [];

    /// `Audio` on the application's services, and one per run among the run's.
    private readonly List<(RunId Run, RunAudio Audio)> m_runAudio = [];

    private readonly AudioEngineSettings? m_engineSettings;

    private AudioEngine? m_engine;

    private Core.Random m_cueRandom = new Core.Random();

    /// The heard run; nought hears every run.
    private RunId m_focusedRun;

    /// BORROWED: the runs subscribed to, from OnReady to OnShutdown.
    private IRunManager? m_runManager;

    /// The editor's preference, every Game tab heard rather than the focused one.
    private bool m_hearAllRuns;

    /// The project's mix (ApplyProjectMix): its default bus layout, empty for the neutral buses.
    private Guid m_defaultBusLayout;

    /// The scene systems' way back to the run registry.
    private readonly Func<IRun, ulong> m_runGroupResolver;

    /// `Audio` outside every run, on the application's services.
    private readonly RunAudio m_serviceAudio;

    /// The engine's default settings: what a plugin's part adds (SubsystemManager.AddSubsystem).
    public AudioSubsystem()
        : this(null)
    {
    }

    public AudioSubsystem(AudioEngineSettings? engineSettings)
    {
        m_engineSettings = engineSettings;
        m_serviceAudio = new RunAudio(this, ResolveServiceResources);
        m_runGroupResolver = RunGroupFor;
    }

    /// Where an asset id resolves: the application's resource manager, read per call, since it may
    /// be handed over after this is made. Null resolves none.
    public Func<ResourceManager?>? ServiceResources { get; set; }

    public AudioEngine? Engine => m_engine;

    /// AFTER the scene subsystem: the voices and listeners synced during each scene's own phase, and
    /// here the engine reaps, pumps and takes the listener.
    public override int UpdateOrder => -100;

    /// The run surfaces offered: the shared one on the application's services, each run's among the
    /// run's.
    public RunAudio ServiceAudio => m_serviceAudio;

    public int RunAudioCount => m_runAudio.Count;

    public bool HearAllRuns => m_hearAllRuns;

    public void OnSystemsReady(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        AudioSceneSystem? system = scene.GetSystem<AudioSceneSystem>();
        if (system == null)
        {
            return;
        }

        system.SetEngine(m_engine);
        system.SetRunGroupResolver(m_runGroupResolver);
        m_systems.Add(new SceneEntry(scene, system));
    }

    public void OnDestroying(Scene scene)
    {
        for (int i = m_systems.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(m_systems[i].Scene, scene))
            {
                m_systems.RemoveAt(i);
                return;
            }
        }
    }

    /// The app goes to the background: its sound stops, every voice kept where it is, and goes on
    /// from there when the app comes back.
    public override void OnEnterBackground() => m_engine?.Suspend();

    public override void OnEnterForeground() => m_engine?.Resume();

    /// The listeners and the engine's own tick.
    ///
    /// EVERY active listener component across the started scenes fills a slot, in scene order, up to
    /// what the engine was configured for: a spatial voice attenuates against the CLOSEST enabled
    /// one, which is what a split screen's ears are. With no component anywhere, the first started
    /// scene's camera stands in on slot nought, and the unused slots switch off.
    public override void Update(float deltaTime)
    {
        if (m_engine == null)
        {
            return;
        }

        using (ProfileScope("Audio.Engine"))
        {
            ReapEndedRuns(deltaTime);
            DropEndedHolds();

            uint capacity = m_engine.ListenerCount;
            uint used = 0;

            // Only heard runs' scenes feed the listeners: two Game tabs' cameras must not both be
            // the ears.
            foreach (SceneEntry entry in m_systems)
            {
                if (!entry.System.Started || (used >= capacity)
                    || !IsRunAudible(entry.Scene.Run))
                {
                    continue;
                }

                foreach (ListenerPose pose in entry.System.ListenerPoses)
                {
                    if (used >= capacity)
                    {
                        break;
                    }

                    m_engine.SetListenerTransformIndexed(used, pose.Position, pose.Forward,
                        pose.Up, pose.Velocity);
                    m_engine.SetListenerEnabled(used, true);
                    used++;
                }
            }

            if (used == 0)
            {
                foreach (SceneEntry entry in m_systems)
                {
                    if (!entry.System.Started || !IsRunAudible(entry.Scene.Run))
                    {
                        continue;
                    }

                    if (CameraListenerPose(entry.Scene, out Float3 position, out Float3 forward,
                        out Float3 up))
                    {
                        m_engine.SetListenerTransformIndexed(0, position, forward, up,
                            new Float3(0, 0, 0));
                        m_engine.SetListenerEnabled(0, true);
                        used = 1;
                        break;
                    }
                }
            }

            // Slot nought always stays enabled, so a scene with no listener at all is still heard
            // from the origin rather than falling silent.
            for (uint i = uint.Max(used, 1); i < capacity; i++)
            {
                m_engine.SetListenerEnabled(i, false);
            }

            // Reaping, the merge clock, and the headless pump.
            m_engine.Update(deltaTime);
        }
    }

    // ---- the engine global one shots ----

    /// `runGroup` (RunGroupFor) puts the voice in a run: the run's stop, pause and mute reach it.
    public VoiceHandle PlayOneShot(AudioClip clip, AudioBus bus = AudioBus.Effects,
        float volume = 1.0f, float pitch = 1.0f, ulong runGroup = 0)
    {
        if (m_engine == null)
        {
            return default;
        }

        AudioPlayParams parameters = new AudioPlayParams
        {
            Bus = bus,
            Volume = volume,
            Pitch = pitch,
            RunGroup = runGroup,
        };
        return m_engine.Play(clip, parameters);
    }

    public VoiceHandle PlayOneShot3D(AudioClip clip, Float3 position,
        AudioPlayParams baseParams = default)
    {
        if (m_engine == null)
        {
            return default;
        }

        AudioPlayParams parameters = baseParams;
        parameters.Spatial = true;
        parameters.Position = position;
        return m_engine.Play(clip, parameters);
    }

    /// One cue TRIGGER as a one shot: a weighted variant and its jitter, through the same resolution
    /// the components use.
    public VoiceHandle PlayCueOneShot(SoundCue cue, AudioBus bus = AudioBus.Effects,
        ulong runGroup = 0)
    {
        AudioPlayParams parameters = new AudioPlayParams
        {
            Bus = bus,
            RunGroup = runGroup,
        };
        return PlayCueResolved(cue, parameters);
    }

    public VoiceHandle PlayCueOneShot3D(SoundCue cue, Float3 position,
        AudioPlayParams baseParams = default)
    {
        AudioPlayParams parameters = baseParams;
        parameters.Spatial = true;
        parameters.Position = position;
        return PlayCueResolved(cue, parameters);
    }

    // ---- music, which is scene free and survives a scene swap; one slot per run ----

    public VoiceHandle PlayMusic(AudioClip clip, float crossFadeSeconds = 1.0f,
        float volume = 1.0f, ulong runGroup = 0) =>
        (m_engine != null)
            ? m_engine.PlayMusic(clip, crossFadeSeconds, volume, runGroup)
            : default;

    public void StopMusic(float fadeSeconds = 1.0f, ulong runGroup = 0) =>
        m_engine?.StopMusic(fadeSeconds, runGroup);

    // ---- runs: what one running game plays, keyed by its run's id (Scene.Run) ----
    //
    // A run's group follows its lifecycle: its session's stop (or its destruction) fades the group
    // out, the host's pause pauses it, the run manager's focus decides who is heard. No host relays
    // any of it.

    /// The run's group, made on first use; nought for no run or no engine. A new run starts muted
    /// when another run holds the focus and only the focused run is heard, and paused when its run
    /// is.
    public ulong RunGroupFor(IRun? run)
    {
        if ((run == null) || (m_engine == null))
        {
            return 0;
        }

        ulong found = FindRunGroup(run.Id);
        if (found != 0)
        {
            return found;
        }

        ulong group = m_engine.CreateRunGroup();
        m_runs.Add(new RunEntry
        {
            Run = run.Id,
            Group = group,
        });
        m_engine.SetRunGroupMuted(group, !IsRunAudible(run.Id));
        m_engine.SetRunGroupPaused(group, run.State == RunState.Paused);
        return group;
    }

    /// The run's group if it has one, without making it; nought otherwise.
    public ulong FindRunGroup(IRun? run) => (run != null) ? FindRunGroup(run.Id) : 0;

    // IRunListener: the run manager's announcements.
    public void OnRunCreated(IRun run) => OfferRunAudio(run);

    /// A run starting is the game starting: the project's mix is applied then (its resources are
    /// the application's by now).
    public void OnRunStarted(IRun run) => ApplyProjectMix();

    public void OnRunStopping(IRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        EndRunGroup(run.Id, RunFadeSeconds);
    }

    public void OnRunDestroyed(IRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        EndRunGroup(run.Id, RunFadeSeconds);

        // Its services are gone with it (the run disposed them first): its Audio goes too.
        for (int i = 0; i < m_runAudio.Count; i++)
        {
            if (m_runAudio[i].Run != run.Id)
            {
                continue;
            }

            m_runAudio.RemoveAt(i);
            break;
        }
    }

    public void OnRunPaused(IRun run, bool paused)
    {
        ArgumentNullException.ThrowIfNull(run);

        ulong group = FindRunGroup(run.Id);
        if ((group != 0) && (m_engine != null))
        {
            m_engine.SetRunGroupPaused(group, paused);
        }
    }

    public void OnFocusChanged(IRun? focused)
    {
        m_focusedRun = (focused != null) ? focused.Id : 0;
        ApplyRunAudibility();
    }

    /// The editor's preference, every Game tab heard (default off: the focused one only).
    public void SetHearAllRuns(bool all)
    {
        m_hearAllRuns = all;
        ApplyRunAudibility();
    }

    /// The project's default bus layout (a cooked AudioBusLayoutResource; empty: the built-in
    /// neutral four buses), applied when a run starts.
    public void SetDefaultBusLayout(Guid layout) => m_defaultBusLayout = layout;

    public Guid DefaultBusLayout => m_defaultBusLayout;

    /// The project's mix: its default bus layout through the application's resources, then the
    /// user's saved volumes on top (the layout sets each bus's volume; the user's slider is
    /// absolute, as an options menu expects). Each is skipped where the application offers none
    /// (ApplicationResources, ApplicationUserSettings).
    public void ApplyProjectMix()
    {
        if ((m_engine == null) || (Manager == null))
        {
            return;
        }

        if (m_defaultBusLayout != Guid.Empty)
        {
            ResourceManager? manager = Manager.GetService<ApplicationResources>()?.Get();
            AudioBusLayoutResource? layout =
                manager?.Bind<AudioBusLayoutResource>(m_defaultBusLayout).Get;
            if (layout != null)
            {
                m_engine.ApplyBusLayout(layout.Layout);
                GlobalLogger.Log(LogLevel.Information, $"Audio: the project's bus layout applied");
            }
            else
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Audio: the project's bus layout did not resolve (not cooked yet?)");
            }
        }

        AudioUserSettings? volumes = Manager.GetService<ApplicationUserSettings>()?.Settings
            .Find<AudioUserSettings>();
        if (volumes != null)
        {
            volumes.ApplyTo(m_engine);
            GlobalLogger.Log(LogLevel.Information, $"Audio: the user's audio volumes applied");
        }
    }

    /// Whether `run` is heard; scenes outside every run always are.
    public bool IsRunAudible(IRun? run) => (run == null) || IsRunAudible(run.Id);

    public override void OnRegister(SubsystemManager manager)
    {
        ArgumentNullException.ThrowIfNull(manager);

        base.OnRegister(manager);
        manager.RegisterService(m_serviceAudio);
    }

    public override void OnUnregister()
    {
        Manager?.UnregisterService<RunAudio>();
        base.OnUnregister();
    }

    public void Stop(VoiceHandle handle) => m_engine?.Stop(handle);

    public bool IsPlaying(VoiceHandle handle) => (m_engine != null) && m_engine.IsPlaying(handle);

    public void SetBusVolume(AudioBus bus, float volume) => m_engine?.SetBusVolume(bus, volume);

    public float BusVolume(AudioBus bus) => (m_engine != null) ? m_engine.BusVolume(bus) : 0.0f;

    // ---- content path playback ----
    //
    // The path is the source database's, which is the string an editor shows. The cook mirrors both
    // group paths and ids into the cooked database, so one string resolves against the runtime's.
    // Missing, uncooked or mistyped content WARNS ONCE per path and does nothing: a caller never
    // faults over a content problem.
    //
    // A path resolves BY TYPE: a clip plays, and a cue resolves one weighted trigger.

    public VoiceHandle PlayOneShotByPath(ResourceManager resources, string path,
        AudioBus bus = AudioBus.Effects, ulong runGroup = 0)
    {
        ResolveContentPath(resources, path, out AudioClip? clip, out SoundCue? cue,
            out ResourceHandle? handle);
        VoiceHandle voice = default;
        if (cue != null)
        {
            AudioPlayParams parameters = new AudioPlayParams
            {
                Bus = bus,
                RunGroup = runGroup,
            };
            voice = PlayCueResolved(cue, parameters);
        }
        else if (clip != null)
        {
            voice = PlayOneShot(clip, bus, 1.0f, 1.0f, runGroup);
        }

        HoldWhilePlaying(voice, handle);
        return voice;
    }

    public VoiceHandle PlayOneShot3DByPath(ResourceManager resources, string path,
        Float3 position, ulong runGroup = 0)
    {
        ResolveContentPath(resources, path, out AudioClip? clip, out SoundCue? cue,
            out ResourceHandle? handle);
        AudioPlayParams parameters = new AudioPlayParams
        {
            RunGroup = runGroup,
        };
        VoiceHandle voice = default;
        if (cue != null)
        {
            parameters.Spatial = true;
            parameters.Position = position;
            voice = PlayCueResolved(cue, parameters);
        }
        else if (clip != null)
        {
            voice = PlayOneShot3D(clip, position, parameters);
        }

        HoldWhilePlaying(voice, handle);
        return voice;
    }

    public VoiceHandle PlayCueByPath(ResourceManager resources, string path,
        AudioBus bus = AudioBus.Effects, ulong runGroup = 0)
    {
        ResolveContentPath(resources, path, out AudioClip? clip, out SoundCue? cue,
            out ResourceHandle? handle);
        VoiceHandle voice = default;
        if (cue != null)
        {
            voice = PlayCueOneShot(cue, bus, runGroup);
        }
        else if (clip != null)
        {
            voice = PlayOneShot(clip, bus, 1.0f, 1.0f, runGroup);
        }

        HoldWhilePlaying(voice, handle);
        return voice;
    }

    public VoiceHandle PlayMusicByPath(ResourceManager resources, string path,
        float crossFadeSeconds = 1.0f, ulong runGroup = 0)
    {
        ResolveContentPath(resources, path, out AudioClip? clip, out SoundCue? cue,
            out ResourceHandle? handle);

        if ((clip == null) && (cue != null))
        {
            // Music from a cue: resolve ONE variant and cross fade to it.
            CueOneShotState state = CueState(cue);
            SoundCuePick pick = SoundCue.Resolve(cue, ref m_cueRandom, state.LastVariant,
                ref state.SequentialCursor);
            if (pick.IsValid)
            {
                state.LastVariant = pick.VariantIndex;
                clip = cue.Variants[pick.VariantIndex].Clip;
            }
        }

        VoiceHandle voice = (clip != null)
            ? PlayMusic(clip, crossFadeSeconds, 1.0f, runGroup)
            : default;
        HoldWhilePlaying(voice, handle);
        return voice;
    }

    /// Keeps the resource behind a voice loaded while the voice plays (a clip or cue played by id or
    /// path, which nothing else holds): `handle` is the clip's or the cue's. Dropped once the voice
    /// has ended.
    public void HoldWhilePlaying(VoiceHandle voice, ResourceHandle? handle)
    {
        if (!voice.IsValid || (handle == null))
        {
            return;
        }

        m_voiceHolds.Add((voice, new ResourceHold(handle)));
    }

    /// The engine is this subsystem's: a host that drops the subsystem without shutting it down
    /// still frees the device. OnShutdown does the same and is the ordinary path.
    public void Dispose()
    {
        m_engine?.Dispose();
        m_engine = null;
    }

    protected override void OnInit()
    {
        // The user's saved volumes are read as their section.
        AudioEngineSerializables.RegisterAll();
        m_engine = new AudioEngine(m_engineSettings);

        // Scenes created before this ran are still waiting for an engine.
        foreach (SceneEntry entry in m_systems)
        {
            entry.System.SetEngine(m_engine);
        }
    }

    protected override void OnReady()
    {
        if (Manager == null)
        {
            return;
        }

        SceneSubsystem? scenes = Manager.GetSubsystem<SceneSubsystem>();
        if (scenes != null)
        {
            scenes.RegisterObserver(this, SceneLifecycleStage.SystemsReady);
            scenes.RegisterObserver(this, SceneLifecycleStage.Destroying);
        }

        // The runs' lifecycle; caught up on what holds already (the focus; paused groups are made
        // paused when their run first plays).
        m_runManager = Manager.RunManager;
        if (m_runManager != null)
        {
            m_runManager.Subscribe(this);
            OnFocusChanged(m_runManager.Focused);

            // The runs made before this was ready get their `Audio` too.
            m_runManager.ForEachRun(OfferRunAudio);
        }
    }

    protected override void OnShutdown()
    {
        // The user's volumes, a game's changes included, into their settings, which the
        // application writes after its subsystems have shut down.
        ApplicationUserSettings? user = Manager?.GetService<ApplicationUserSettings>();
        if ((m_engine != null) && (user != null))
        {
            user.Settings.Section<AudioUserSettings>().CaptureFrom(m_engine);
            user.Settings.MarkChanged<AudioUserSettings>();
        }

        WithdrawRunAudio();
        if (m_runManager != null)
        {
            m_runManager.Unsubscribe(this);
            m_runManager = null;
        }

        if (Manager != null)
        {
            Manager.GetSubsystem<SceneSubsystem>()?.UnregisterObserver(this);
        }

        m_engine?.Dispose();
        m_engine = null;
    }

    /// No listener component anywhere means the active CAMERA is the listener, which is what a scene
    /// without an authored listener expects to hear. The first camera wins.
    private static bool CameraListenerPose(Scene scene, out Float3 outPosition,
        out Float3 outForward, out Float3 outUp)
    {
        outPosition = new Float3(0, 0, -0);
        outForward = new Float3(0, 0, -1);
        outUp = new Float3(0, 1, 0);

        CameraComponentManager? cameras = scene.GetSystem<CameraComponentManager>();
        if (cameras == null)
        {
            return false;
        }

        bool found = false;
        Float3 position = new Float3(0, 0, 0);
        Float3 forward = new Float3(0, 0, -1);
        Float3 up = new Float3(0, 1, 0);

        cameras.ForEach((ref CameraComponent camera, EntityHandle entity) =>
        {
            if (found)
            {
                return;
            }

            Float4x4 world = scene.GetWorldMatrix(entity);
            position = TransformPoint(new Float3(0.0f, 0.0f, 0.0f), world);
            forward = Normalized(new Float3(-world[2, 0], -world[2, 1], -world[2, 2]));
            up = Normalized(new Float3(world[1, 0], world[1, 1], world[1, 2]));
            found = true;
        });

        outPosition = position;
        outForward = forward;
        outUp = up;
        return found;
    }

    /// What a game's audio ids resolve through: ServiceResources when set (a test's), else the
    /// application's current manager (ApplicationResources), read per call as it changes with the
    /// project.
    internal ResourceManager? ResolveServiceResources()
    {
        if (ServiceResources != null)
        {
            return ServiceResources();
        }

        return Manager?.GetService<ApplicationResources>()?.Get();
    }

    /// `run`'s own `Audio` among its services, carrying the run, so what it plays goes into it and
    /// its bus volumes are its own. Once per run.
    private void OfferRunAudio(IRun run)
    {
        if (run is not RunBase held)
        {
            return;
        }

        foreach ((RunId Run, RunAudio Audio) entry in m_runAudio)
        {
            if (entry.Run == run.Id)
            {
                return;
            }
        }

        RunAudio audio = new RunAudio(this, ResolveServiceResources, run);
        m_runAudio.Add((run.Id, audio));
        held.Register<RunAudio>(audio);
    }

    /// The runs still alive let go of their `Audio`, which goes with this subsystem.
    private void WithdrawRunAudio()
    {
        m_runManager?.ForEachRun(run =>
        {
            if (run is not RunBase held)
            {
                return;
            }

            object? offered = held.FindService(typeof(RunAudio));
            foreach ((RunId Run, RunAudio Audio) entry in m_runAudio)
            {
                if (ReferenceEquals(entry.Audio, offered))
                {
                    held.Remove<RunAudio>();
                    break;
                }
            }
        });

        m_runAudio.Clear();
    }

    private ulong FindRunGroup(RunId run)
    {
        foreach (RunEntry entry in m_runs)
        {
            if (entry.Run == run)
            {
                return entry.Group;
            }
        }

        return 0;
    }

    /// The run's session is over (stopped, or the run gone without a stop): what it plays fades out
    /// over `fadeSeconds`, then its group is freed. Other runs and the editor are untouched.
    private void EndRunGroup(RunId run, float fadeSeconds)
    {
        for (int i = 0; i < m_runs.Count; i++)
        {
            if (m_runs[i].Run != run)
            {
                continue;
            }

            if (m_engine != null)
            {
                m_engine.StopRunGroup(m_runs[i].Group, fadeSeconds);
                m_endingRuns.Add(new EndingRun
                {
                    Group = m_runs[i].Group,
                    SecondsLeft = fadeSeconds + 0.05f,
                });
            }

            m_runs.RemoveAt(i);
            return;
        }
    }

    private bool IsRunAudible(RunId run) =>
        m_hearAllRuns || (m_focusedRun == 0) || (m_focusedRun == run);

    private void ApplyRunAudibility()
    {
        if (m_engine == null)
        {
            return;
        }

        foreach (RunEntry entry in m_runs)
        {
            m_engine.SetRunGroupMuted(entry.Group, !IsRunAudible(entry.Run));
        }
    }

    /// Frees the ended runs whose fade out has finished.
    private void ReapEndedRuns(float deltaTime)
    {
        for (int i = m_endingRuns.Count - 1; i >= 0; i--)
        {
            EndingRun ending = m_endingRuns[i];
            ending.SecondsLeft -= deltaTime;
            m_endingRuns[i] = ending;
            if (ending.SecondsLeft <= 0.0f)
            {
                m_engine?.DestroyRunGroup(ending.Group);
                m_endingRuns.RemoveAt(i);
            }
        }
    }

    /// The holds of voices that have ended, let go.
    private void DropEndedHolds()
    {
        for (int i = m_voiceHolds.Count - 1; i >= 0; i--)
        {
            if ((m_engine != null) && m_engine.IsValidHandle(m_voiceHolds[i].Voice))
            {
                continue;
            }

            m_voiceHolds[i].Hold.Dispose();
            m_voiceHolds.RemoveAt(i);
        }
    }

    /// The path's product, sniffed by the instance's TYPE. Binding through the manager caches it
    /// exactly as a component's reference does.
    private void ResolveContentPath(ResourceManager resources, string path,
        out AudioClip? outClip, out SoundCue? outCue, out ResourceHandle? outHandle)
    {
        ArgumentNullException.ThrowIfNull(resources);

        outHandle = null;
        ResolveContentPath(resources, path, out outClip, out outCue);
        if ((outClip == null) && (outCue == null))
        {
            return;
        }

        Content.Instance? instance = resources.Database.GetInstanceByPath(path);
        if (instance != null)
        {
            outHandle = resources.FindHandle(instance.Id);
        }
    }

    private void ResolveContentPath(ResourceManager resources, string path,
        out AudioClip? outClip, out SoundCue? outCue)
    {
        outClip = null;
        outCue = null;

        Content.Instance? instance = resources.Database.GetInstanceByPath(path);
        if (instance == null)
        {
            WarnPathOnce(path, "there is no content at this path");
            return;
        }

        if (instance.TypeName.EndsWith("SoundCueSource", StringComparison.Ordinal))
        {
            outCue = resources.Bind<SoundCue>(instance.Id).Get;
            if (outCue == null)
            {
                WarnPathOnce(path, "the sound cue would not load, so it may be uncooked");
            }

            return;
        }

        if (instance.TypeName.EndsWith("AudioClipSource", StringComparison.Ordinal))
        {
            outClip = resources.Bind<AudioClip>(instance.Id).Get;
            if (outClip == null)
            {
                WarnPathOnce(path, "the audio clip would not load, so it may be uncooked");
            }

            return;
        }

        WarnPathOnce(path, "it is neither an audio clip nor a sound cue");
    }

    private void WarnPathOnce(string path, string reason)
    {
        if (!m_warnedPaths.Add(path))
        {
            return;
        }

        GlobalLogger.Log(LogLevel.Warning,
            $"Audio: playing '{path}' was ignored because {reason}. Warned once for this path.");
    }

    private CueOneShotState CueState(SoundCue cue)
    {
        if (m_cueOneShotState.TryGetValue(cue.InstanceId, out CueOneShotState? existing)
            && (existing != null))
        {
            return existing;
        }

        CueOneShotState created = new CueOneShotState();
        m_cueOneShotState[cue.InstanceId] = created;
        return created;
    }

    private VoiceHandle PlayCueResolved(SoundCue? cue, AudioPlayParams baseParams)
    {
        if ((m_engine == null) || (cue == null))
        {
            return default;
        }

        CueOneShotState state = CueState(cue);
        SoundCuePick pick = SoundCue.Resolve(cue, ref m_cueRandom, state.LastVariant,
            ref state.SequentialCursor);
        if (!pick.IsValid)
        {
            return default;
        }

        state.LastVariant = pick.VariantIndex;

        AudioPlayParams parameters = baseParams;
        parameters.Pitch *= pick.Pitch;
        parameters.Volume *= pick.Volume;

        // Distinct triggers are never merged with one another.
        parameters.AllowDedupe = false;

        return m_engine.Play(cue.Variants[pick.VariantIndex].Clip, parameters);
    }

    /// One watched scene and its audio system, both BORROWED.
    private readonly struct SceneEntry
    {
        public SceneEntry(Scene scene, AudioSceneSystem system)
        {
            Scene = scene;
            System = system;
        }

        public Scene Scene { get; }

        public AudioSceneSystem System { get; }
    }

    /// One live run's group, by its run's id.
    private struct RunEntry
    {
        public RunId Run;
        public ulong Group;
    }

    /// An ended run fading out before its group is freed.
    private struct EndingRun
    {
        public ulong Group;

        /// Freed once its voices' fades have landed.
        public float SecondsLeft;
    }

    /// A cue's no repeat state, kept per cue PRODUCT so two call sites triggering one cue share its
    /// sequence rather than each starting over.
    private sealed class CueOneShotState
    {
        public int LastVariant = -1;
        public uint SequentialCursor;
    }
}
