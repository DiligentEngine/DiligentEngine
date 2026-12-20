using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Audio;
using Diligent.Core;
using Diligent.Core.Logging;
using static Diligent.Profiling.GlobalProfiler;
using Diligent.Resource;
using Diligent.Run;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Diligent.Engine.Audio;

/// The per scene audio runtime.
///
/// It owns the scene's VOICE GROUP, which is what makes pausing or stopping one scene's sound fall
/// out of the engine's own graph rather than needing a list of voices here: playing in an editor
/// needs exactly that.
///
/// The tick runs after the transforms are final: it plays what activation armed, syncs each live
/// voice's position and velocity, reaps the finished one shots, works out the listener pose, and
/// settles the reverb.
public sealed class AudioSceneSystem : SceneSystem, IAudioReleaser, IScenePlayback
{
    /// The cue variant selection, one sequence per scene.
    private Core.Random m_cueRandom = new Core.Random();

    private readonly List<ListenerPose> m_listenerPoses = [];

    /// BORROWED: the scene outlives its systems.
    private Scene? m_scene;

    /// BORROWED from the subsystem, or injected directly by a headless test.
    private AudioEngine? m_engine;

    private ulong m_sceneGroup;

    /// How the scene finds its run's group when it starts: the subsystem's registry. Without it the
    /// scene plays outside every run. BORROWED.
    private Func<IRun, ulong>? m_runGroupFor;

    private bool m_started;
    private bool m_wasSimulating = true;

    private bool m_listenerValid;
    private Float3 m_listenerPosition = new Float3(0.0f, 0.0f, 0.0f);
    private Float3 m_listenerForward = new Float3(0.0f, 0.0f, -1.0f);
    private Float3 m_listenerUp = new Float3(0.0f, 1.0f, 0.0f);
    private Float3 m_listenerVelocity = new Float3(0.0f, 0.0f, 0.0f);

    public AudioEngine? Engine => m_engine;

    public ulong SceneGroup => m_sceneGroup;

    public Scene? OwningScene => m_scene;

    public bool Started => m_started;

    // ---- the listener ----

    /// The scene's pose this frame. The SUBSYSTEM pushes the winning scene's to the engine.
    public bool ListenerValid => m_listenerValid;

    public Float3 ListenerPosition => m_listenerPosition;

    public Float3 ListenerForward => m_listenerForward;

    public Float3 ListenerUp => m_listenerUp;

    public Float3 ListenerVelocity => m_listenerVelocity;

    public ReadOnlySpan<ListenerPose> ListenerPoses =>
        CollectionsMarshal.AsSpan(m_listenerPoses);

    public override void OnSceneCreate(Scene scene) => m_scene = scene;

    /// The subsystem wires its run registry in with its engine, so a scene of a run nests under the
    /// run's groups.
    public void SetRunGroupResolver(Func<IRun, ulong>? resolver) => m_runGroupFor = resolver;

    /// The subsystem wires its engine in right after the system is added. A test injects a headless
    /// one the same way.
    public void SetEngine(AudioEngine? engine) => m_engine = engine;

    /// IAudioReleaser: a removed source's voice stops now.
    public void ReleaseVoice(VoiceHandle voice)
    {
        if ((m_engine != null) && m_engine.IsValidHandle(voice))
        {
            m_engine.Stop(voice);
        }
    }

    // ---- the play lifecycle ----

    public override void OnSceneStarted()
    {
        m_started = true;

        // A source removed while the scene plays stops its voice.
        m_scene?.GetSystem<AudioSourceComponentManager>()?.SetReleaser(this);
        m_wasSimulating = true;
        if ((m_engine == null) || (m_scene == null))
        {
            return;
        }

        // A scene of a run nests under the run's groups: the run's stop, pause and mute reach it.
        ulong run = ((m_runGroupFor != null) && (m_scene.Run != null))
            ? m_runGroupFor(m_scene.Run)
            : 0;
        m_sceneGroup = m_engine.CreateSceneGroup(run);

        AudioSourceComponentManager? sources = m_scene.GetSystem<AudioSourceComponentManager>();
        if (sources == null)
        {
            return;
        }

        // The world matrices are current before this fires, so a positional voice starts where it
        // was authored rather than at the origin.
        sources.ForEachEdit((ref AudioSourceComponent component, EntityHandle entity) =>
        {
            component.StartPending = false;
            if (!component.AutoPlay)
            {
                return;
            }

            if (m_scene.IsEffectivelyActive(entity))
            {
                _ = PlayComponent(ref component, entity);
            }
            else
            {
                // Starts inactive: arm the latch so the ACTIVATION edge plays it.
                component.ActiveSuspended = true;
            }
        });
    }

    public override void OnSceneStopped()
    {
        m_started = false;

        AudioSourceComponentManager? sources = m_scene?.GetSystem<AudioSourceComponentManager>();
        if (sources != null)
        {
            // The scene group's voices stop with it below.
            sources.SetReleaser(null);
            sources.ForEachEdit((ref AudioSourceComponent component, EntityHandle entity) =>
            {
                component.Voice = default;
                component.HasPreviousPosition = false;
                component.ActiveSuspended = false;
            });
        }

        // Destroying the group stops the scene's voices.
        if ((m_engine != null) && (m_sceneGroup != 0))
        {
            m_engine.DestroySceneGroup(m_sceneGroup);
        }

        m_sceneGroup = 0;
        m_listenerValid = false;
    }

    // ---- the control surface ----

    /// Starts, or restarts, the entity's source.
    public VoiceHandle Play(EntityHandle entity)
    {
        AudioSourceComponentManager? sources = Sources();
        if ((sources == null) || !sources.Has(entity))
        {
            return default;
        }

        return PlayComponent(ref sources.Edit(entity), entity);
    }

    public void Stop(EntityHandle entity)
    {
        AudioSourceComponentManager? sources = Sources();
        if ((sources == null) || !sources.Has(entity))
        {
            return;
        }

        ref AudioSourceComponent component = ref sources.Edit(entity);
        m_engine?.Stop(component.Voice);
        component.Voice = default;
        component.HasPreviousPosition = false;
    }

    public void SetPaused(EntityHandle entity, bool paused)
    {
        AudioSourceComponentManager? sources = Sources();
        if ((sources == null) || !sources.Has(entity) || (m_engine == null))
        {
            return;
        }

        m_engine.SetPaused(sources.Get(entity).Voice, paused);
    }

    /// The source's volume, kept on the component (a later play starts there) and eased onto its
    /// playing voice over `seconds`: a wind rising with speed. The component's volume is otherwise
    /// read only when the source starts.
    public void SetVolume(EntityHandle entity, float volume, float seconds)
    {
        AudioSourceComponentManager? sources = Sources();
        if ((sources == null) || !sources.Has(entity))
        {
            return;
        }

        ref AudioSourceComponent component = ref sources.Edit(entity);
        component.Volume = volume;
        if ((m_engine != null) && m_engine.IsValidHandle(component.Voice))
        {
            m_engine.SetVoiceVolume(component.Voice, volume, seconds);
        }
    }

    /// The source's pitch, kept and eased the same way: an engine's note rising with its revs.
    public void SetPitch(EntityHandle entity, float pitch, float seconds)
    {
        AudioSourceComponentManager? sources = Sources();
        if ((sources == null) || !sources.Has(entity))
        {
            return;
        }

        ref AudioSourceComponent component = ref sources.Edit(entity);
        component.Pitch = pitch;
        if ((m_engine != null) && m_engine.IsValidHandle(component.Voice))
        {
            m_engine.SetVoicePitch(component.Voice, pitch, seconds);
        }
    }

    public override IScenePlayback AsPlayback => this;

    /// Whether the source's voice is playing, or a looping one waits for a voice to come free.
    public bool IsPlaying(EntityHandle entity)
    {
        AudioSourceComponentManager? sources = Sources();
        if ((sources == null) || !sources.Has(entity))
        {
            return false;
        }

        ref readonly AudioSourceComponent component = ref sources.Get(entity);
        return component.AwaitingVoice
            || ((m_engine != null) && m_engine.IsPlaying(component.Voice));
    }

    /// Swaps the source's clip to the resource with this id, bound through the manager the scene was
    /// resolved with. A playing voice runs on; the next Play uses the new clip.
    public void SetClip(EntityHandle entity, Guid id)
    {
        AudioSourceComponentManager? sources = Sources();
        if ((sources == null) || !sources.Has(entity))
        {
            return;
        }

        ref AudioSourceComponent component = ref sources.Edit(entity);
        component.Clip.SetId(id);

        // Rebound even with no manager: the rebind CLEARS the direct override, so a swapped
        // identity stops naming the object code set, and Bind(null) then does nothing.
        component.Clip.Rebind(sources.Resources);
    }

    // ---- the per frame sync, with the final transforms ready ----

    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        if (phase != ScenePhase.PostTransform)
        {
            return;
        }

        if ((m_engine == null) || (m_scene == null) || !m_started)
        {
            return;
        }

        using (ProfileScope("Audio.Sources"))
        {
            // The scene's sounds hold while it is paused, its group fading both ways rather than
            // cutting: its simulation off, or no time passing in it (a game's pause, a time scale of
            // nought: behaviours and physics stand still, so its rain and its footsteps do too).
            bool simulating = m_scene.SimulationEnabled && (deltaTime > 0.0f);
            if ((simulating != m_wasSimulating) && (m_sceneGroup != 0))
            {
                m_engine.SetSceneGroupPaused(m_sceneGroup, !simulating);
            }

            m_wasSimulating = simulating;

            if (!simulating)
            {
                return;
            }

            AudioSourceComponentManager? sources =
                m_scene.GetSystem<AudioSourceComponentManager>();
            sources?.ForEachEdit((ref AudioSourceComponent component, EntityHandle entity) =>
                SyncSource(ref component, entity, deltaTime));

            UpdateListenerPose(deltaTime);
            UpdateReverbZones();
        }
    }

    private void SyncSource(ref AudioSourceComponent component, EntityHandle entity,
        float deltaTime)
    {
        // The entity active EDGES: deactivating STOPS the voice, which is silence rather than a
        // skipped update, and reactivating restarts an automatic source. A one shot stopped this way
        // does not resume mid buffer.
        if (!m_scene!.IsEffectivelyActive(entity))
        {
            if (component.Voice.IsValid)
            {
                m_engine!.Stop(component.Voice);
                component.Voice = default;
                component.HasPreviousPosition = false;
                component.ActiveSuspended = true;
            }

            return;
        }

        if (component.ActiveSuspended)
        {
            component.ActiveSuspended = false;
            if (component.AutoPlay)
            {
                _ = PlayComponent(ref component, entity);
            }
        }

        // Added while the scene runs (a spawned prefab's sound): an automatic source starts on its
        // first frame active, as one there at the scene's start started then.
        if (component.StartPending)
        {
            component.StartPending = false;
            if (component.AutoPlay)
            {
                _ = PlayComponent(ref component, entity);
            }
        }

        if (component.AwaitingVoice && component.AutoPlay)
        {
            // Taken for another voice: back once one is free, taking no other's (two loops at the
            // pool's edge would otherwise keep taking each other's place).
            AudioClip? clip = (component.SourceType == AudioSourceType.Clip)
                ? component.Clip.Get
                : null;

            // A cue's next pick: the in-memory pool.
            bool free = (clip != null)
                ? m_engine!.HasFreeVoiceFor(clip)
                : m_engine!.HasFreeVoice();
            if (free)
            {
                _ = PlayComponent(ref component, entity);
            }
        }

        if (!component.Voice.IsValid)
        {
            return;
        }

        if (!m_engine!.IsValidHandle(component.Voice))
        {
            // A looping automatic voice never ends by itself: it was taken for a voice of higher
            // priority (or nearer). Otherwise a finished one shot. Either way the handle is reaped.
            component.AwaitingVoice = component.VoiceLoops && component.AutoPlay;
            component.Voice = default;
            component.HasPreviousPosition = false;
            return;
        }

        if (!component.Spatial)
        {
            return;
        }

        Float3 position = EntityPosition(entity);

        // The velocity is the PREVIOUS frame's delta, which is what feeds the doppler shift.
        Float3 velocity = (component.HasPreviousPosition && (deltaTime > 0.0f))
            ? new Float3((position.X - component.PreviousPosition.X) / deltaTime,
                (position.Y - component.PreviousPosition.Y) / deltaTime,
                (position.Z - component.PreviousPosition.Z) / deltaTime)
            : new Float3(0.0f, 0.0f, 0.0f);

        m_engine.SetVoicePosition(component.Voice, position, velocity);
        component.PreviousPosition = position;
        component.HasPreviousPosition = true;
    }

    private AudioSourceComponentManager? Sources() =>
        m_scene?.GetSystem<AudioSourceComponentManager>();

    private Float3 EntityPosition(EntityHandle entity) =>
        TransformPoint(new Float3(0.0f, 0.0f, 0.0f), m_scene!.GetWorldMatrix(entity));

    private VoiceHandle PlayComponent(ref AudioSourceComponent component, EntityHandle entity)
    {
        if (m_engine == null)
        {
            return default;
        }

        // An inactive entity makes no sound.
        if ((m_scene != null) && !m_scene.IsEffectivelyActive(entity))
        {
            return default;
        }

        // The discriminant decides. A CUE resolves one weighted variant plus this trigger's jitter;
        // a CLIP plays the one clip. An EMPTY cue stays a silent no operation, its pick naming no
        // variant and leaving the clip null.
        AudioClip? clip = null;
        float cuePitch = 1.0f;
        float cueVolume = 1.0f;

        if (component.SourceType == AudioSourceType.Cue)
        {
            SoundCue? cue = component.Cue.Get;
            if (cue != null)
            {
                SoundCuePick pick = SoundCue.Resolve(cue, ref m_cueRandom,
                    component.LastCueVariant, ref component.CueSequentialCursor);
                if (pick.IsValid)
                {
                    component.LastCueVariant = pick.VariantIndex;
                    clip = cue.Variants[pick.VariantIndex].Clip;
                    cuePitch = pick.Pitch;
                    cueVolume = pick.Volume;
                }
            }
        }
        else
        {
            clip = component.Clip.Get;
        }

        if (clip == null)
        {
            string named = (m_scene != null) ? m_scene.GetEntityName(entity) : string.Empty;
            GlobalLogger.Log(LogLevel.Warning, $"Audio: '{named}' has no clip or cue");
            return default;
        }

        if (m_engine.IsValidHandle(component.Voice))
        {
            m_engine.Stop(component.Voice);
        }

        AudioPlayParams parameters = new AudioPlayParams
        {
            Bus = component.Bus,
            BusName = component.BusName.AsMemory(),
            Volume = component.Volume * cueVolume,
            Pitch = component.Pitch * cuePitch,
            Loop = component.Loop,
            Priority = component.Priority,
            SceneGroup = m_sceneGroup,

            // A persistent authored source is NEVER merged with another: four torches sharing one
            // clip are four voices, and automatic playback starts them in the same instant, which
            // the one shot merge window would otherwise collapse into one.
            AllowDedupe = false,
            ReverbSend = component.ReverbSend,
            Spatial = component.Spatial,
        };

        if (component.Spatial)
        {
            parameters.DistanceLowpassHz = component.DistanceLowpassHz;
            parameters.Position = EntityPosition(entity);
            parameters.MinDistance = component.MinDistance;
            parameters.MaxDistance = component.MaxDistance;
            parameters.AttenuationModel = component.AttenuationModel;
            parameters.Rolloff = component.Rolloff;
            parameters.DopplerFactor = component.DopplerFactor;
            parameters.ConeInnerAngleDegrees = component.ConeInnerAngleDegrees;
            parameters.ConeOuterAngleDegrees = component.ConeOuterAngleDegrees;
            parameters.ConeOuterGain = component.ConeOuterGain;
        }

        component.Voice = m_engine.Play(clip, parameters);
        if (component.Voice.IsValid)
        {
            ResourceHold.Replace(ref component.VoiceHold,
                (component.SourceType == AudioSourceType.Cue)
                    ? component.Cue.Handle
                    : component.Clip.Handle);
        }

        component.VoiceLoops = component.Loop || clip.Loop;

        // No voice now: later.
        component.AwaitingVoice = !component.Voice.IsValid && component.VoiceLoops
            && component.AutoPlay;
        component.PreviousPosition = parameters.Position;
        component.HasPreviousPosition = component.Spatial;
        return component.Voice;
    }

    /// The WETTEST zone containing the listener drives the scene's reverb, its wet signal fading
    /// across the edge band. No listener, or no zone, means dry: the node bypasses and the tail
    /// decays on its own rather than cutting.
    private void UpdateReverbZones()
    {
        if ((m_engine == null) || (m_sceneGroup == 0))
        {
            return;
        }

        AudioReverbParams best = new AudioReverbParams
        {
            Wet = 0.0f,
        };

        AudioReverbZoneComponentManager? zones =
            m_scene!.GetSystem<AudioReverbZoneComponentManager>();
        if (m_listenerValid && (zones != null))
        {
            zones.ForEach((in AudioReverbZoneComponent zone, EntityHandle entity) =>
            {
                if (!zone.Enabled || (zone.Radius <= 0.0f) || (zone.WetLevel <= 0.0f))
                {
                    return;
                }

                Float3 center = EntityPosition(entity);
                Float3 delta = new Float3(m_listenerPosition.X - center.X,
                    m_listenerPosition.Y - center.Y, m_listenerPosition.Z - center.Z);
                float distance = Sqrt((delta.X * delta.X) + (delta.Y * delta.Y)
                    + (delta.Z * delta.Z));
                if (distance >= zone.Radius)
                {
                    return;
                }

                float fadeWidth = Max(zone.EdgeFade * zone.Radius, 0.001f);
                float blend = Clamp((zone.Radius - distance) / fadeWidth, 0.0f, 1.0f);
                float wet = zone.WetLevel * blend;
                if (wet > best.Wet)
                {
                    best.Wet = wet;
                    best.RoomSize = zone.RoomSize;
                    best.Damping = zone.Damping;
                }
            });
        }

        m_engine.SetSceneReverb(m_sceneGroup, best);
    }

    /// EVERY active listener collects, which is what a split screen's ears are, and the FIRST stays
    /// the scene's primary for the zones and the single pose accessors.
    private void UpdateListenerPose(float deltaTime)
    {
        m_listenerValid = false;
        m_listenerPoses.Clear();

        AudioListenerComponentManager? listeners =
            m_scene!.GetSystem<AudioListenerComponentManager>();
        if (listeners == null)
        {
            return;
        }

        listeners.ForEachEdit((ref AudioListenerComponent component, EntityHandle entity) =>
        {
            if (!component.IsActive)
            {
                return;
            }

            Float4x4 world = m_scene.GetWorldMatrix(entity);

            ListenerPose pose = new ListenerPose
            {
                Position = TransformPoint(new Float3(0.0f, 0.0f, 0.0f), world),
            };

            // Row vector convention: forward is the negated third row, up is the second.
            pose.Forward = Normalized(new Float3(-world[2, 0], -world[2, 1], -world[2, 2]));
            pose.Up = Normalized(new Float3(world[1, 0], world[1, 1], world[1, 2]));
            pose.Velocity = (component.HasPreviousPosition && (deltaTime > 0.0f))
                ? new Float3((pose.Position.X - component.PreviousPosition.X) / deltaTime,
                    (pose.Position.Y - component.PreviousPosition.Y) / deltaTime,
                    (pose.Position.Z - component.PreviousPosition.Z) / deltaTime)
                : new Float3(0.0f, 0.0f, 0.0f);

            component.PreviousPosition = pose.Position;
            component.HasPreviousPosition = true;

            if (!m_listenerValid)
            {
                m_listenerPosition = pose.Position;
                m_listenerForward = pose.Forward;
                m_listenerUp = pose.Up;
                m_listenerVelocity = pose.Velocity;
                m_listenerValid = true;
            }

            m_listenerPoses.Add(pose);
        });
    }
}
