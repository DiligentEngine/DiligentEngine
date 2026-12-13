using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using MiniAudio;

using static MiniAudio.MiniAudioNative;

namespace Diligent.Audio;

/// The audio engine.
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
/// Every call belongs on ONE thread, the caller's; the backend owns the mixing thread and its own
/// control surface is safe for that pattern.
///
/// DISPOSABLE where the Beef had a destructor: the graph is unmanaged, and it is torn down from
/// the leaves up so nothing is destroyed while something else still feeds it.
public sealed unsafe partial class AudioEngine : IDisposable
{
    /// The filter's order. Two poles is enough to hear and cheap enough to run per voice.
    private const uint LowpassOrder = 2;

    private const float DegreesToRadians = 3.14159265358979323846f / 180.0f;

    /// How long muting or unmuting a run takes, so moving the audible Game tab cross fades rather
    /// than clicks.
    private const float RunMuteFadeSeconds = 0.1f;

    /// Every engine alive, which a clip being disposed tells (ForgetClip).
    private static readonly List<AudioEngine> Engines = [];

    private static readonly object EnginesLock = new object();

    private readonly AudioEngineSettings m_settings = new AudioEngineSettings();

    private readonly mab_sound_group*[] m_busGroups = new mab_sound_group*[AudioBusCount.Count];
    private readonly float[] m_busVolume = [1.0f, 1.0f, 1.0f, 1.0f];
    private readonly bool[] m_busMuted = new bool[AudioBusCount.Count];

    private readonly List<BusEffectNode>[] m_busEffects = [[], [], [], []];

    private readonly List<VoiceSlot> m_voices = [];

    /// A playing voice's handle, to its index in m_voices.
    private readonly HandlePool<VoiceTag, uint> m_handles = new HandlePool<VoiceTag, uint>();

    private readonly List<DyingVoice> m_dyingVoices = [];

    private readonly Dictionary<ulong, SceneGroupData> m_sceneGroups = [];
    private readonly Dictionary<ulong, RunGroupData> m_runGroups = [];

    /// Keyed by the clip's InstanceId, never its address: a clip freed and another made at the same
    /// address must not inherit what was registered for the first.
    private readonly Dictionary<ulong, RegisteredClip> m_registeredClips = [];
    private readonly Dictionary<ulong, AudioClip> m_streamClips = [];
    private readonly Dictionary<ulong, DedupeEntry> m_recentPlays = [];

    private readonly List<CustomBusData> m_customBuses = [];

    /// The headless mixing scratch.
    private readonly List<float> m_pumpScratch = [];

    /// This engine as a pointer the backend hands back to the VFS callbacks. A GCHandle where the
    /// Beef took a raw object pointer, for the same reason the physics world needs one: an
    /// unmanaged callback cannot be an instance method.
    private GCHandle m_self;

    /// The procs table, in UNMANAGED memory: the backend keeps the pointer rather than copying
    /// what it points at, and a managed field has no address that stays put.
    private mab_vfs_callbacks* m_vfsCallbacks;

    private readonly bool m_headless;
    private bool m_initialized;

    /// Suspend stopped the output.
    private bool m_suspended;

    private mab_engine* m_engine;
    private mab_vfs* m_vfs;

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

        m_headless = m_settings.Headless;
        if (!InitializeEngine(m_headless) && !m_headless)
        {
            Console.Error.WriteLine("Audio: no playback device available, so the engine runs "
                + "headless: the voices advance silently and the handles stay valid");
            m_headless = true;

            // May ALSO answer false, when there is no backend to run headless on either: see
            // InitializeEngine. The engine is then silent and every call below guards on
            // m_initialized, which is what keeps a host's startup alive.
            _ = InitializeEngine(true);
        }

        if (!m_initialized)
        {
            Console.Error.WriteLine("Audio: the engine failed to initialise, so audio is off");
            return;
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

        ulong key = clip.InstanceId;

        // The backend's record of the payload stays, under a name nothing builds again; the frames
        // it pointed at go with the entry.
        _ = m_registeredClips.Remove(key);
        _ = m_streamClips.Remove(key);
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
        if (m_initialized && !m_headless)
        {
            _ = mab_engine_stop(m_engine);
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
        if (m_initialized && !m_headless)
        {
            _ = mab_engine_start(m_engine);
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

        if (m_headless && (delta > 0.0f))
        {
            PumpHeadless(delta);
        }

        // The stolen tails: reaped as their fades land.
        for (int i = m_dyingVoices.Count - 1; i >= 0; i--)
        {
            if (mab_sound_is_playing(m_dyingVoices[i].Sound) == 0)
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
                    mab_sound_set_volume(slot.Sound,
                        slot.Volume * ((slot.Clip is not null) ? slot.Clip.Gain : 1.0f));
                }

                if (slot.PitchRamp.Active)
                {
                    slot.Pitch = slot.PitchRamp.Advance(delta);
                    mab_sound_set_pitch(slot.Sound, slot.Pitch);
                }
            }

            // A voice that has finished, or whose fade to stop has landed, releases here on the
            // caller's own thread rather than from under the mixer.
            if (slot.State == VoiceState.Stopping)
            {
                if (mab_sound_is_playing(slot.Sound) == 0)
                {
                    ReleaseSlot(slot);
                }

                continue;
            }

            if ((slot.State == VoiceState.Playing) && !slot.Looping
                && (mab_sound_at_end(slot.Sound) != 0))
            {
                ReleaseSlot(slot);
            }
        }
    }

    /// Pumps the mixer by hand, in the time that has passed.
    private void PumpHeadless(float deltaTime)
    {
        uint channels = mab_engine_get_channels(m_engine);
        uint sampleRate = mab_engine_get_sample_rate(m_engine);
        if ((channels == 0) || (sampleRate == 0))
        {
            return;
        }

        const ulong ChunkFrames = 1024;
        int needed = (int)(ChunkFrames * channels);
        if (m_pumpScratch.Count < needed)
        {
            CollectionsMarshal.SetCount(m_pumpScratch, needed);
        }

        ulong remaining = (ulong)(deltaTime * sampleRate);
        Span<float> scratch = CollectionsMarshal.AsSpan(m_pumpScratch);
        fixed (float* first = scratch)
        {
            while (remaining > 0)
            {
                ulong frames = System.Math.Min(remaining, ChunkFrames);
                ulong read = 0;
                if ((mab_engine_read_pcm_frames(m_engine, first, frames, &read) != 0)
                    || (read == 0))
                {
                    break;
                }

                remaining -= read;
            }
        }
    }
}
