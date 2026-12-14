using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Audio;

// What the engine asks of an audio library: an output (a device, or none) mixing a small graph of
// nodes. Groups nest and carry a gain; voices play decoded PCM or pull it from a stream the engine
// decodes; filters, a delay, an engine DSP stage and a two way splitter sit between them; every
// node's output connects to another node's input, ending at the endpoint. The engine builds its
// mixer from these (the buses, each run's and scene's groups, the voices' distance low-pass and
// reverb send) and keeps every policy above them: the voice pool and its stealing, the bus tree,
// runs and scenes, music. A backend registers an IAudioBackend; AudioFeatures says what it has,
// and the engine asks it, never a backend's id.
//
// Threading: every call is on the caller's thread. A backend calls an IAudioDsp and reads an
// IAudioPcmSource on its own mixing thread.
//
// The Beef declared IAudioOutput and IAudioBackend as abstract classes; here they are interfaces,
// as IStream is, C# having no reason to keep them classes. An output is IDisposable where the Beef
// deleted it. Some names differ from the Beef's because CA1716 refuses a reserved word of another
// .NET language on an interface member: Suspend and Resume are SuspendDevice and ResumeDevice,
// Start and Stop are StartNode and StopNode, and Connect's `from` and `to` are `source` and
// `target`.

/// A node in an output's graph: a group, a voice, a filter, a delay, a DSP stage or a splitter.
/// Nought is none.
public readonly struct AudioNodeId : IEquatable<AudioNodeId>
{
    public AudioNodeId(uint value)
    {
        Value = value;
    }

    public uint Value { get; }

    public bool IsValid => Value != 0;

    public static bool operator ==(AudioNodeId a, AudioNodeId b) => a.Value == b.Value;

    public static bool operator !=(AudioNodeId a, AudioNodeId b) => a.Value != b.Value;

    public bool Equals(AudioNodeId other) => Value == other.Value;

    public override bool Equals(object? obj) => (obj is AudioNodeId other) && Equals(other);

    public override int GetHashCode() => (int)Value;
}

/// Decoded PCM a voice plays, shared by every voice of one clip. Nought is none.
public readonly struct AudioBufferId : IEquatable<AudioBufferId>
{
    public AudioBufferId(uint value)
    {
        Value = value;
    }

    public uint Value { get; }

    public bool IsValid => Value != 0;

    public static bool operator ==(AudioBufferId a, AudioBufferId b) => a.Value == b.Value;

    public static bool operator !=(AudioBufferId a, AudioBufferId b) => a.Value != b.Value;

    public bool Equals(AudioBufferId other) => Value == other.Value;

    public override bool Equals(object? obj) => (obj is AudioBufferId other) && Equals(other);

    public override int GetHashCode() => (int)Value;
}

public enum AudioFilterKind : byte
{
    Lowpass,
    Highpass,
}

/// What a backend has. The engine plays without what is missing and says so once.
public struct AudioFeatures
{
    /// A group may feed another group (runs and scenes under buses).
    public bool NestedGroups = true;

    /// Low-pass and high-pass nodes (bus effects, the distance low-pass).
    public bool Filters = true;

    /// The delay node (a bus effect).
    public bool Delay = true;

    /// An engine DSP stage on a group (the reverb).
    public bool DspStages = true;

    /// A two way split with a gain per way (the reverb send).
    public bool Splitters = true;

    /// 3D voices: position, attenuation, panning to the listener.
    public bool Spatial = true;

    /// Pitch from voice and listener velocity.
    public bool Doppler = true;

    /// Directional voices.
    public bool Cones = true;

    /// Voices pulling from an engine stream.
    public bool Streams = true;

    /// Listeners a voice may attach to (the closest wins).
    public uint MaxListeners = 1;

    public AudioFeatures()
    {
    }
}

/// The engine's own processing on a group's way to its parent (the reverb), run by the backend on
/// its MIXING THREAD: `framesIn` and `framesOut` hold `frames` interleaved frames of `channels`.
public unsafe interface IAudioDsp
{
    void Process(float* framesIn, float* framesOut, uint frames, uint channels);
}

/// A stream the engine decodes ahead, read by the backend on its MIXING THREAD.
public unsafe interface IAudioPcmSource
{
    uint Channels { get; }

    uint SampleRate { get; }

    /// True once the stream's last frame has been read (it does not loop).
    bool Ended { get; }

    /// Reads up to <paramref name="frames"/> frames into <paramref name="outFrames"/>; returns how
    /// many. Fewer than asked while the stream has not ended is an underrun: the backend plays
    /// silence for the rest.
    ulong Read(float* outFrames, ulong frames);
}

/// How a voice is heard in 3D.
public struct AudioSpatialParams
{
    public AudioAttenuationModel AttenuationModel = AudioAttenuationModel.Inverse;
    public float MinDistance = 1.0f;
    public float MaxDistance = 100.0f;
    public float Rolloff = 1.0f;
    public float DopplerFactor = 1.0f;

    /// The cone, in radians: two pi for both angles is no cone.
    public float ConeInnerRadians = Diligent.Core.Math.Pi * 2.0f;
    public float ConeOuterRadians = Diligent.Core.Math.Pi * 2.0f;
    public float ConeOuterGain;

    public AudioSpatialParams()
    {
    }
}

/// A voice to make: over a buffer, or pulling from a stream.
public struct AudioVoiceDesc
{
    /// What it plays when set.
    public AudioBufferId Buffer;

    /// Else what it pulls. BORROWED: it outlives the voice.
    public IAudioPcmSource? Stream;

    public bool Spatial;
}

public struct AudioOutputSettings
{
    /// Mix on demand (Pull) with no device.
    public bool Headless;

    /// The headless rate; a device uses its own.
    public uint SampleRate = 48000;

    /// The headless channel count.
    public uint Channels = 2;

    public uint ListenerCount = 1;

    public AudioOutputSettings()
    {
    }
}

/// One output and its graph. Nodes are made unconnected and stopped (a group started); connect
/// each to where it feeds, then start it.
public interface IAudioOutput : IDisposable
{
    // ---- the output ----
    bool HasDevice { get; }

    uint SampleRate { get; }

    uint Channels { get; }

    uint ListenerCount { get; }

    /// Where the mix leaves the graph.
    AudioNodeId Endpoint { get; }

    void SetMasterVolume(float volume);

    /// Stops and restarts the device (the app in the background); voices keep their place.
    void SuspendDevice();

    void ResumeDevice();

    /// Mixes <paramref name="frames"/> frames with no device, which is how a headless output
    /// advances.
    void Pull(ulong frames);

    // ---- PCM ----

    /// <paramref name="frames"/> (interleaved, <paramref name="channels"/> wide) stay the caller's
    /// and outlive the buffer. PINNED by the caller: the backend keeps their address, where the
    /// Beef's lists never moved.
    AudioBufferId CreateBuffer(ReadOnlySpan<float> frames, uint channels, uint sampleRate);

    void DestroyBuffer(AudioBufferId buffer);

    // ---- the graph ----

    /// A group: its inputs summed, with a gain, started (playing) when made.
    AudioNodeId CreateGroup();

    AudioNodeId CreateFilter(AudioFilterKind kind, float cutoffHz);

    void SetFilterCutoff(AudioNodeId filter, float cutoffHz);

    AudioNodeId CreateDelay(float seconds, float decay);

    /// <paramref name="dsp"/> outlives the node.
    AudioNodeId CreateDsp(IAudioDsp dsp);

    /// Two outputs, each with its own gain (one when made).
    AudioNodeId CreateSplitter();

    /// A voice; it starts stopped.
    AudioNodeId CreateVoice(AudioVoiceDesc desc);

    /// Destroys <paramref name="node"/>; what fed it is left unconnected.
    void DestroyNode(AudioNodeId node);

    /// Connects <paramref name="source"/>'s output <paramref name="output"/> (nought, or one on a
    /// splitter) to <paramref name="target"/>.
    bool Connect(AudioNodeId source, uint output, AudioNodeId target);

    void SetOutputGain(AudioNodeId node, uint output, float gain);

    // ---- playing (groups and voices) ----

    void SetVolume(AudioNodeId node, float volume);

    /// Starts (or resumes) <paramref name="node"/>; with <paramref name="fadeInMilliseconds"/> it
    /// rises from silence over that.
    void StartNode(AudioNodeId node, ulong fadeInMilliseconds);

    /// Fades <paramref name="node"/> to silence over <paramref name="fadeMilliseconds"/>, then
    /// stops it where it is.
    void StopNode(AudioNodeId node, ulong fadeMilliseconds);

    /// Fades a playing <paramref name="node"/> up from silence over
    /// <paramref name="fadeMilliseconds"/>, from where it is.
    void FadeIn(AudioNodeId node, ulong fadeMilliseconds);

    bool IsPlaying(AudioNodeId node);

    // ---- voices ----

    /// True once a voice that does not loop has played its last frame.
    bool AtEnd(AudioNodeId voice);

    void SetPitch(AudioNodeId voice, float pitch);

    void SetPan(AudioNodeId voice, float pan);

    void SetLooping(AudioNodeId voice, bool looping);

    /// The loop's frames over a buffer (an end of nought is the buffer's end).
    void SetLoopPoints(AudioNodeId voice, ulong startFrame, ulong endFrame);

    /// Moves a buffer voice to <paramref name="seconds"/>.
    void Seek(AudioNodeId voice, float seconds);

    float CursorSeconds(AudioNodeId voice);

    void SetSpatialParams(AudioNodeId voice, AudioSpatialParams parameters);

    void SetPosition(AudioNodeId voice, Float3 position, Float3 velocity);

    // ---- listeners ----

    void SetListener(uint index, Float3 position, Float3 forward, Float3 up, Float3 velocity);

    void SetListenerEnabled(uint index, bool enabled);
}

/// An audio library.
public interface IAudioBackend
{
    /// "miniaudio".
    string Id { get; }

    AudioFeatures Features { get; }

    /// An output, OWNED by the caller, or null when it cannot open one (no device: ask again
    /// headless).
    IAudioOutput? CreateOutput(AudioOutputSettings settings);
}

/// The backends registered: a backend's library registers and an engine reads.
///
/// Registration is the caller's thread's, as the Beef's was: a library registers at load, before
/// an engine opens one.
public static class AudioBackends
{
    private static readonly List<IAudioBackend> s_backends = [];
    private static string s_active = string.Empty;

    /// The backend new engines open, or null when none is registered. BORROWED.
    public static IAudioBackend? Active => Find(s_active);

    /// Adds <paramref name="backend"/>, replacing one with its id. The first registered is active
    /// until another is chosen.
    public static void Register(IAudioBackend? backend)
    {
        if (backend is null)
        {
            return;
        }

        for (int i = 0; i < s_backends.Count; i++)
        {
            if (s_backends[i].Id == backend.Id)
            {
                s_backends[i] = backend;
                return;
            }
        }

        s_backends.Add(backend);
        if (s_active.Length == 0)
        {
            s_active = backend.Id;
        }
    }

    /// Removes the backend <paramref name="id"/>; false when there is none. When it was active,
    /// the first left becomes active.
    public static bool Unregister(string id)
    {
        for (int i = 0; i < s_backends.Count; i++)
        {
            if (s_backends[i].Id == id)
            {
                bool wasActive = s_active == id;
                s_backends.RemoveAt(i);
                if (wasActive)
                {
                    s_active = (s_backends.Count > 0) ? s_backends[0].Id : string.Empty;
                }

                return true;
            }
        }

        return false;
    }

    /// The backend <paramref name="id"/>, or null. BORROWED.
    public static IAudioBackend? Find(string id)
    {
        foreach (IAudioBackend backend in s_backends)
        {
            if (backend.Id == id)
            {
                return backend;
            }
        }

        return null;
    }

    /// Makes <paramref name="id"/> the backend new engines open; false (nothing changes) when it
    /// is not registered.
    public static bool SetActive(string id)
    {
        if (Find(id) is null)
        {
            return false;
        }

        s_active = id;
        return true;
    }
}
