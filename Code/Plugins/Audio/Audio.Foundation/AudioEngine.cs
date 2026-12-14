using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Audio;

/// The audio engine: the mixer, over an audio backend's output (IAudioOutput).
///
/// It keeps every policy above the backend: the buses and their effects, each run's and scene's
/// groups, the voice pool, music, the distance low-pass and the reverb, built from the output's
/// graph of nodes. Clips are decoded by the engine (AudioCodec): in full before they play, or ahead
/// of the voice for a streamed clip and one kept compressed (AudioPcmStream), so every backend is
/// handed the same samples. The backend is the active one of AudioBackends; with none registered
/// there is no audio.
///
/// A FIXED voice pool with generation checked handles, priority stealing and a recent play merge,
/// rather than unbounded voices: a game that can spawn a thousand sounds in a frame will, and the
/// pool is what makes that survivable.
///
/// Stopping and pausing ALWAYS fade, over about ten milliseconds, and a voice is reaped on the
/// caller's own thread once the fade lands. An instant cut is a click, and a click is the most
/// audible thing an engine can do.
///
/// HEADLESS mode opens no device at all and pumps the mixer from the update, so the whole state
/// machine runs deterministically in a test, in the cooker, and on a machine with no sound card.
/// Asking for a device and not getting one falls back to it rather than failing.
///
/// Every call belongs on ONE thread, the caller's; the backend owns the device and the mixing
/// thread. A stream's decoding ahead runs as a job on the global job system, or in Update where
/// there is no worker.
///
/// DISPOSABLE where the Beef had a destructor: the graph is unmanaged, and it is torn down from
/// the leaves up so nothing is destroyed while something else still feeds it.
public sealed unsafe partial class AudioEngine : IDisposable
{
    private const float DegreesToRadians = 3.14159265358979323846f / 180.0f;

    /// How long muting or unmuting a run takes, so moving the audible Game tab cross fades rather
    /// than clicks.
    private const float RunMuteFadeSeconds = 0.1f;

    /// Every engine alive, which a clip being disposed tells (ForgetClip).
    private static readonly List<AudioEngine> Engines = [];

    private static readonly object EnginesLock = new object();

    private readonly AudioEngineSettings m_settings = new AudioEngineSettings();

    private readonly AudioNodeId[] m_busGroups = new AudioNodeId[AudioBusCount.Count];
    private readonly float[] m_busVolume = [1.0f, 1.0f, 1.0f, 1.0f];
    private readonly bool[] m_busMuted = new bool[AudioBusCount.Count];

    private readonly List<BusEffectNode>[] m_busEffects = [[], [], [], []];

    private readonly List<VoiceSlot> m_voices = [];

    /// A playing voice's handle, to its index in m_voices.
    private readonly HandlePool<VoiceTag, uint> m_handles = new HandlePool<VoiceTag, uint>();

    private readonly List<DyingVoice> m_dyingVoices = [];

    /// Streams whose voice is gone while a fill job still runs on them: freed once it is done.
    private readonly List<EngineStream> m_retiredStreams = [];

    private readonly Dictionary<ulong, SceneGroupData> m_sceneGroups = [];
    private readonly Dictionary<ulong, RunGroupData> m_runGroups = [];

    /// Keyed by the clip's InstanceId, never its address: a clip freed and another made at the same
    /// address must not inherit what was registered for the first.
    private readonly Dictionary<ulong, RegisteredClip> m_registeredClips = [];
    private readonly Dictionary<ulong, DedupeEntry> m_recentPlays = [];

    private readonly List<CustomBusData> m_customBuses = [];

    private readonly bool m_headless;
    private bool m_initialized;

    /// Suspend stopped the output.
    private bool m_suspended;

    /// The backend's output, OWNED; null when audio is off.
    private IAudioOutput? m_output;
    private AudioFeatures m_features;

    /// The features already reported missing (Lacks).
    private uint m_warnedLacks;

    private float m_masterVolume = 1.0f;

    private readonly uint m_voiceCount;
    private readonly uint m_streamVoiceCount;

    /// Counts voices played (VoiceSlot.Started).
    private ulong m_playSerial;

    private ulong m_nextSceneGroupId = 1;
    private ulong m_nextRunGroupId = 1;

    private Float3 m_listenerPosition;
    private VoiceHandle m_musicVoice;

    private double m_timeSeconds;
    private bool m_warnedMonoDownmix;
    private bool m_warnedStreamStereoSpatial;
    private bool m_warnedUnknownBusName;

    private bool m_disposed;

    public AudioEngine(AudioEngineSettings? settings = null)
    {
        lock (EnginesLock)
        {
            Engines.Add(this);
        }

        // Its OWN copy, so the caller may keep, change or free what it passed.
        if (settings is not null)
        {
            m_settings.CopyFrom(settings);
        }

        IAudioBackend? backend = AudioBackends.Active;
        if (backend == null)
        {
            Console.Error.WriteLine("Audio: no audio backend is registered, so audio is off");
            return;
        }

        m_features = backend.Features;
        m_headless = m_settings.Headless;
        if (!InitializeEngine(backend, m_headless) && !m_headless)
        {
            Console.Error.WriteLine("Audio: no playback device available, so the engine runs "
                + "headless: the voices advance silently and the handles stay valid");
            m_headless = true;

            // May ALSO answer false, when there is no backend to run headless on either: see
            // InitializeEngine. The engine is then silent and every call below guards on
            // m_initialized, which is what keeps a host's startup alive.
            _ = InitializeEngine(backend, true);
        }

        if (!m_initialized)
        {
            Console.Error.WriteLine("Audio: the engine failed to initialise, so audio is off");
            return;
        }

        if (!m_features.NestedGroups)
        {
            Console.Error.WriteLine($"Audio: the audio backend '{backend.Id}' has no nested "
                + "groups, so run and scene gains and pauses do not reach their voices");
        }

        InitializeBusGroups();

        m_voiceCount = m_settings.VoiceCount;
        m_streamVoiceCount = m_settings.StreamVoiceCount;
        for (uint i = 0; i < m_voiceCount + m_streamVoiceCount; i++)
        {
            m_voices.Add(new VoiceSlot());
        }
    }

    /// True when mixing without a device, whether that was asked for or fallen back to.
    public bool IsHeadless => m_headless;

    public bool IsSuspended => m_suspended;

    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;

        lock (EnginesLock)
        {
            _ = Engines.Remove(this);
        }

        Shutdown();
        m_handles.Dispose();
    }

    /// A clip that was played is being disposed: every engine stops the voices playing it, its
    /// dying tails included, and lets go of what it registered for it, before the bytes they read
    /// go. Called from the clip's Dispose, on the thread that disposes it.
    internal static void ForgetClip(AudioClip clip)
    {
        List<AudioEngine> engines = [];
        lock (EnginesLock)
        {
            engines.AddRange(Engines);
        }

        foreach (AudioEngine engine in engines)
        {
            engine.Forget(clip);
        }
    }

    private void Forget(AudioClip clip)
    {
        foreach (VoiceSlot slot in m_voices)
        {
            if (ReferenceEquals(slot.Clip, clip))
            {
                ReleaseSlot(slot);
            }
        }

        for (int i = m_dyingVoices.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(m_dyingVoices[i].Clip, clip))
            {
                ReapDyingVoice(i);
            }
        }

        // A stream retired while its fill still runs reads the clip's bytes or its source: that
        // fill ends before they go.
        for (int i = m_retiredStreams.Count - 1; i >= 0; i--)
        {
            EngineStream stream = m_retiredStreams[i];
            if (!ReferenceEquals(stream.Clip, clip))
            {
                continue;
            }

            FinishFill(stream);
            stream.Dispose();
            m_retiredStreams.RemoveAt(i);
        }

        ulong key = clip.InstanceId;

        // The buffers over the decoded frames go before the frames do.
        if (m_registeredClips.Remove(key, out RegisteredClip? registered))
        {
            DestroyBuffers(registered);
            registered.Unpin();
        }

        _ = m_recentPlays.Remove(key);
    }

    /// Stops the output, the voices kept where they are: the app going to the background, where a
    /// phone's platform wants it silent. A headless engine has no output to stop, so only the
    /// state changes.
    public void Suspend()
    {
        if (m_suspended)
        {
            return;
        }

        m_suspended = true;
        if (m_initialized)
        {
            m_output!.SuspendDevice();
        }
    }

    /// Starts the output again, the voices going on from where they were.
    public void Resume()
    {
        if (!m_suspended)
        {
            return;
        }

        m_suspended = false;
        if (m_initialized)
        {
            m_output!.ResumeDevice();
        }
    }

    // ==================== the frame ====================

    /// The caller's tick: reaps the voices whose fade or stream finished, advances the merge clock,
    /// and, headless, pumps the elapsed time through the mixer.
    public void Update(float deltaTime)
    {
        if (!m_initialized)
        {
            return;
        }

        float delta = deltaTime;
        if (delta < 0.0f)
        {
            delta = 0.0f;
        }

        // A hitch clamp: a long stall must not pump a second of audio in one go.
        if (delta > 0.25f)
        {
            delta = 0.25f;
        }

        m_timeSeconds += delta;

        // The runs' mute ramps: a muted run fades out, and an unmuted one back in, over a short
        // window instead of clicking, so moving the audible Game tab cross fades.
        float rampStep = delta / RunMuteFadeSeconds;
        foreach (KeyValuePair<ulong, RunGroupData> entry in m_runGroups)
        {
            RunGroupData run = entry.Value;
            float target = run.Muted ? 0.0f : 1.0f;
            if (run.MuteFactor != target)
            {
                run.MuteFactor = (run.MuteFactor < target)
                    ? System.Math.Min(run.MuteFactor + rampStep, target)
                    : System.Math.Max(run.MuteFactor - rampStep, target);
                ApplyRunGains(entry.Key, run);
            }
        }

        IAudioOutput output = m_output!;

        // Decode ahead for every stream voice before the mix reads it.
        foreach (VoiceSlot slot in m_voices)
        {
            if (slot.Stream is not null)
            {
                ScheduleFill(slot.Stream);
            }
        }

        foreach (DyingVoice dying in m_dyingVoices)
        {
            if (dying.Stream is not null)
            {
                ScheduleFill(dying.Stream);
            }
        }

        // Headless, the mixer advances in the caller's time.
        if (m_headless && (delta > 0.0f))
        {
            output.Pull((ulong)((double)delta * output.SampleRate));
        }

        // Streams whose fill outlived their voice.
        for (int i = m_retiredStreams.Count - 1; i >= 0; i--)
        {
            if (!m_retiredStreams[i].Filling)
            {
                FinishFill(m_retiredStreams[i]);
                m_retiredStreams[i].Dispose();
                m_retiredStreams.RemoveAt(i);
            }
        }

        // The stolen tails: reaped as their fades land.
        for (int i = m_dyingVoices.Count - 1; i >= 0; i--)
        {
            if (!output.IsPlaying(m_dyingVoices[i].Voice))
            {
                ReapDyingVoice(i);
            }
        }

        foreach (VoiceSlot slot in m_voices)
        {
            if (slot.State == VoiceState.Free)
            {
                continue;
            }

            UpdateVoiceLowpass(slot);

            // The eased volume and pitch: held while the voice is paused, so a pause keeps its
            // place.
            if ((slot.State == VoiceState.Playing) || (slot.State == VoiceState.Stopping))
            {
                if (slot.VolumeRamp.Active)
                {
                    slot.Volume = slot.VolumeRamp.Advance(delta);
                    output.SetVolume(slot.Voice,
                        slot.Volume * ((slot.Clip is not null) ? slot.Clip.Gain : 1.0f));
                }

                if (slot.PitchRamp.Active)
                {
                    slot.Pitch = slot.PitchRamp.Advance(delta);
                    output.SetPitch(slot.Voice, slot.Pitch);
                }
            }

            // A voice that has finished, or whose fade to stop has landed, releases here on the
            // caller's own thread rather than from under the mixer.
            if (slot.State == VoiceState.Stopping)
            {
                if (!output.IsPlaying(slot.Voice))
                {
                    ReleaseSlot(slot);
                }

                continue;
            }

            if ((slot.State == VoiceState.Playing) && !slot.Looping && output.AtEnd(slot.Voice))
            {
                ReleaseSlot(slot);
            }
        }
    }

    /// What the backend lacks, said once each: <paramref name="bit"/> is the feature's own.
    private void Lacks(uint bit, string what)
    {
        if ((m_warnedLacks & bit) != 0)
        {
            return;
        }

        m_warnedLacks |= bit;
        Console.Error.WriteLine($"Audio: the audio backend has no {what}, so it is played without "
            + "it (said once)");
    }
}
