using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using MiniAudio;

using static MiniAudio.MiniAudioNative;

namespace Diligent.Audio;

/// The miniaudio backend: an IAudioOutput over a miniaudio engine. Groups are its sound groups,
/// voices its sounds over decoded frames the engine holds or over a callback reading the engine's
/// stream, filters and the delay its nodes, the engine's DSP stage a custom node, the splitter
/// its own. Every piece of the mixer's miniaudio contact is here.
public sealed class MiniaudioBackend : IAudioBackend
{
    public string Id => MiniaudioAudioBackend.Id;

    public AudioFeatures Features => new AudioFeatures { MaxListeners = 4 };

    public IAudioOutput? CreateOutput(AudioOutputSettings settings)
    {
        MiniaudioOutput output = new MiniaudioOutput();
        if (!output.Open(settings))
        {
            output.Dispose();
            return null;
        }

        return output;
    }
}

/// The miniaudio backend's registration, by whoever plays through it (the default application when
/// nothing else registered one, its plugin's part as a host loads it, or a test suite).
public static class MiniaudioAudioBackend
{
    public const string Id = "miniaudio";

    /// Registers the miniaudio backend (replacing one of its id) and makes it the active one.
    public static void Register()
    {
        AudioBackends.Register(new MiniaudioBackend());
        _ = AudioBackends.SetActive(Id);
    }

    /// Takes it out of the registry; false when it was not there.
    public static bool Unregister() => AudioBackends.Unregister(Id);
}

/// The miniaudio output. A DSP stage and a stream voice reach their managed object through a
/// GCHandle the node holds, where the Beef cast the object to a pointer; the callbacks are
/// [UnmanagedCallersOnly] statics, as every bridge into this binding is.
public sealed unsafe class MiniaudioOutput : IAudioOutput
{
    /// A filter's order. Two poles is enough to hear and cheap enough to run per voice.
    private const uint FilterOrder = 2;

    private readonly List<Node> m_nodes = [];
    private readonly List<uint> m_free = [];
    private readonly List<Buffer> m_buffers = [];
    private readonly List<uint> m_freeBuffers = [];

    /// A headless pull's mix, thrown away.
    private float[] m_scratch = [];

    private mab_engine* m_engine;
    private bool m_device;

    private enum NodeKind : byte
    {
        Free,
        Endpoint,
        Group,
        Voice,
        Lowpass,
        Highpass,
        Delay,
        Dsp,
        Splitter,
    }

    // ---- the output ----

    public bool HasDevice => m_device;

    public uint SampleRate => mab_engine_get_sample_rate(m_engine);

    public uint Channels => mab_engine_get_channels(m_engine);

    public uint ListenerCount => mab_engine_get_listener_count(m_engine);

    public AudioNodeId Endpoint => new AudioNodeId(1);

    public bool Open(AudioOutputSettings settings)
    {
        uint listeners = System.Math.Clamp(settings.ListenerCount, 1u, 4u);
        m_engine = settings.Headless
            ? mab_engine_create(listeners, 1, (settings.Channels != 0) ? settings.Channels : 2,
                (settings.SampleRate != 0) ? settings.SampleRate : 48000)
            : mab_engine_create(listeners, 0, 0, 0);
        if (m_engine is null)
        {
            return false;
        }

        m_device = !settings.Headless;
        m_nodes.Add(new Node
        {
            Kind = NodeKind.Endpoint,
            Object = mab_engine_get_endpoint(m_engine),
        }); // id 1
        return true;
    }

    /// Where the Beef's destructor ran.
    public void Dispose()
    {
        if (m_engine is not null)
        {
            // Voices first (they feed the filters and groups), then the rest from the newest down.
            for (int i = 0; i < m_nodes.Count; i++)
            {
                if (m_nodes[i].Kind == NodeKind.Voice)
                {
                    DestroyNode(new AudioNodeId((uint)i + 1));
                }
            }

            for (int i = m_nodes.Count; i > 0; i--)
            {
                if ((m_nodes[i - 1].Kind != NodeKind.Free)
                    && (m_nodes[i - 1].Kind != NodeKind.Endpoint))
                {
                    DestroyNode(new AudioNodeId((uint)i));
                }
            }

            mab_engine_destroy(m_engine);
            m_engine = null;
        }
    }

    public void SetMasterVolume(float volume) => mab_engine_set_volume(m_engine, volume);

    public void SuspendDevice()
    {
        if (m_device)
        {
            _ = mab_engine_stop(m_engine);
        }
    }

    public void ResumeDevice()
    {
        if (m_device)
        {
            _ = mab_engine_start(m_engine);
        }
    }

    public void Pull(ulong frames)
    {
        uint channels = Channels;
        if (channels == 0)
        {
            return;
        }

        const ulong ChunkFrames = 1024;
        if (m_scratch.Length < (int)(ChunkFrames * channels))
        {
            m_scratch = new float[ChunkFrames * channels];
        }

        ulong remaining = frames;
        fixed (float* scratch = m_scratch)
        {
            while (remaining > 0)
            {
                ulong read = 0;
                if ((mab_engine_read_pcm_frames(m_engine, scratch,
                        System.Math.Min(remaining, ChunkFrames), &read) != 0)
                    || (read == 0))
                {
                    break;
                }

                remaining -= read;
            }
        }
    }

    // ---- PCM ----

    public AudioBufferId CreateBuffer(ReadOnlySpan<float> frames, uint channels, uint sampleRate)
    {
        if ((channels == 0) || (sampleRate == 0) || frames.IsEmpty)
        {
            return new AudioBufferId();
        }

        Buffer buffer = new Buffer
        {
            // The caller pinned them (IAudioOutput.CreateBuffer), so the address holds.
            Frames = (float*)Unsafe.AsPointer(ref MemoryMarshal.GetReference(frames)),
            FrameCount = (ulong)frames.Length / channels,
            Channels = channels,
            SampleRate = sampleRate,
            Used = true,
        };
        if (m_freeBuffers.Count > 0)
        {
            uint index = m_freeBuffers[^1];
            m_freeBuffers.RemoveAt(m_freeBuffers.Count - 1);
            m_buffers[(int)index] = buffer;
            return new AudioBufferId(index + 1);
        }

        m_buffers.Add(buffer);
        return new AudioBufferId((uint)m_buffers.Count);
    }

    public void DestroyBuffer(AudioBufferId buffer)
    {
        if (BufferIndex(buffer) >= 0)
        {
            m_buffers[(int)buffer.Value - 1] = default;
            m_freeBuffers.Add(buffer.Value - 1);
        }
    }

    // ---- the graph ----

    public AudioNodeId CreateGroup()
    {
        mab_sound_group* group = mab_sound_group_create(m_engine, 0, null);
        return (group is not null) ? Add(NodeKind.Group, group) : new AudioNodeId();
    }

    public AudioNodeId CreateFilter(AudioFilterKind kind, float cutoffHz)
    {
        float cutoff = System.Math.Max(cutoffHz, 10.0f);
        if (kind == AudioFilterKind.Lowpass)
        {
            mab_node* lowpass = mab_lpf_node_create(m_engine, cutoff, FilterOrder);
            return (lowpass is not null) ? Add(NodeKind.Lowpass, lowpass) : new AudioNodeId();
        }

        mab_node* highpass = mab_hpf_node_create(m_engine, cutoff, FilterOrder);
        return (highpass is not null) ? Add(NodeKind.Highpass, highpass) : new AudioNodeId();
    }

    public void SetFilterCutoff(AudioNodeId filter, float cutoffHz)
    {
        int index = NodeIndex(filter);
        if (index < 0)
        {
            return;
        }

        Node node = m_nodes[index];
        float cutoff = System.Math.Max(cutoffHz, 10.0f);
        if (node.Kind == NodeKind.Lowpass)
        {
            _ = mab_lpf_node_set_cutoff((mab_node*)node.Object, m_engine, cutoff, FilterOrder);
        }
        else if (node.Kind == NodeKind.Highpass)
        {
            _ = mab_hpf_node_set_cutoff((mab_node*)node.Object, m_engine, cutoff, FilterOrder);
        }
    }

    public AudioNodeId CreateDelay(float seconds, float decay)
    {
        uint frames = (uint)(System.Math.Max(seconds, 0.001f) * SampleRate);
        mab_node* node = mab_delay_node_create(m_engine, frames, System.Math.Clamp(decay, 0.0f,
            0.99f));
        return (node is not null) ? Add(NodeKind.Delay, node) : new AudioNodeId();
    }

    public AudioNodeId CreateDsp(IAudioDsp dsp)
    {
        ArgumentNullException.ThrowIfNull(dsp);

        GCHandle handle = GCHandle.Alloc(dsp);
        mab_node* node = mab_custom_node_create(m_engine, &DspProcess,
            (void*)GCHandle.ToIntPtr(handle));
        if (node is null)
        {
            handle.Free();
            return new AudioNodeId();
        }

        return Add(new Node { Kind = NodeKind.Dsp, Object = node, Target = handle });
    }

    public AudioNodeId CreateSplitter()
    {
        mab_node* node = mab_splitter_node_create(m_engine);
        return (node is not null) ? Add(NodeKind.Splitter, node) : new AudioNodeId();
    }

    public AudioNodeId CreateVoice(AudioVoiceDesc desc)
    {
        Node voice = new Node { Kind = NodeKind.Voice };
        mab_sound* sound = null;
        int buffer = BufferIndex(desc.Buffer);
        if (buffer >= 0)
        {
            Buffer frames = m_buffers[buffer];
            sound = mab_sound_create_from_pcm(m_engine, frames.Frames, frames.FrameCount,
                frames.Channels, frames.SampleRate, 0);
            voice.BufferFrames = frames.FrameCount;
            voice.OverBuffer = true;
        }
        else if (desc.Stream is not null)
        {
            voice.Target = GCHandle.Alloc(desc.Stream);
            sound = mab_sound_create_from_callback(m_engine, &StreamRead,
                (void*)GCHandle.ToIntPtr(voice.Target), desc.Stream.Channels,
                desc.Stream.SampleRate, 0);
        }

        if (sound is null)
        {
            if (voice.Target.IsAllocated)
            {
                voice.Target.Free();
            }

            return new AudioNodeId();
        }

        mab_sound_set_spatialization_enabled(sound, desc.Spatial ? 1 : 0);
        if (desc.Spatial)
        {
            mab_sound_set_positioning_absolute(sound);
        }

        voice.Object = sound;
        return Add(voice);
    }

    public void DestroyNode(AudioNodeId node)
    {
        int index = NodeIndex(node);
        if ((index < 0) || (m_nodes[index].Kind == NodeKind.Endpoint))
        {
            return;
        }

        Node found = m_nodes[index];
        switch (found.Kind)
        {
            case NodeKind.Group:
                mab_sound_group_destroy((mab_sound_group*)found.Object);
                break;

            case NodeKind.Voice:
                mab_sound_destroy((mab_sound*)found.Object);
                break;

            case NodeKind.Lowpass:
                mab_lpf_node_destroy((mab_node*)found.Object);
                break;

            case NodeKind.Highpass:
                mab_hpf_node_destroy((mab_node*)found.Object);
                break;

            case NodeKind.Delay:
                mab_delay_node_destroy((mab_node*)found.Object);
                break;

            case NodeKind.Dsp:
                mab_custom_node_destroy((mab_node*)found.Object);
                break;

            case NodeKind.Splitter:
                mab_splitter_node_destroy((mab_node*)found.Object);
                break;

            default:
                break;
        }

        // After the node is gone, so no block can still be reading through it.
        if (found.Target.IsAllocated)
        {
            found.Target.Free();
        }

        m_nodes[index] = default;
        m_free.Add(node.Value - 1);
    }

    public bool Connect(AudioNodeId source, uint output, AudioNodeId target)
    {
        mab_node* from = GraphNode(source);
        mab_node* to = GraphNode(target);
        return (from is not null) && (to is not null)
            && (mab_node_attach_output_bus(from, output, to, 0) == 0);
    }

    public void SetOutputGain(AudioNodeId node, uint output, float gain)
    {
        mab_node* graphNode = GraphNode(node);
        if (graphNode is not null)
        {
            _ = mab_node_set_output_bus_volume(graphNode, output, gain);
        }
    }

    // ---- playing ----

    public void SetVolume(AudioNodeId node, float volume)
    {
        mab_sound* sound = SoundOf(node);
        if (sound is not null)
        {
            mab_sound_set_volume(sound, volume);
        }
    }

    public void StartNode(AudioNodeId node, ulong fadeInMilliseconds)
    {
        mab_sound* sound = SoundOf(node);
        if (sound is null)
        {
            return;
        }

        // The scheduled stop is cleared first, or starting again would run straight back into a
        // fade already in flight.
        mab_sound_reset_stop_time_and_fade(sound);
        if (fadeInMilliseconds > 0)
        {
            mab_sound_set_fade_in_ms(sound, 0.0f, 1.0f, fadeInMilliseconds);
        }

        _ = mab_sound_start(sound);
    }

    public void StopNode(AudioNodeId node, ulong fadeMilliseconds)
    {
        mab_sound* sound = SoundOf(node);
        if (sound is null)
        {
            return;
        }

        _ = (fadeMilliseconds == 0)
            ? mab_sound_stop(sound)
            : mab_sound_stop_with_fade_ms(sound, fadeMilliseconds);
    }

    public void FadeIn(AudioNodeId node, ulong fadeMilliseconds)
    {
        mab_sound* sound = SoundOf(node);
        if (sound is not null)
        {
            mab_sound_set_fade_in_ms(sound, 0.0f, 1.0f, fadeMilliseconds);
        }
    }

    public bool IsPlaying(AudioNodeId node)
    {
        mab_sound* sound = SoundOf(node);
        return (sound is not null) && (mab_sound_is_playing(sound) != 0);
    }

    // ---- voices ----

    public bool AtEnd(AudioNodeId voice)
    {
        mab_sound* sound = SoundOf(voice);
        return (sound is not null) && (mab_sound_at_end(sound) != 0);
    }

    public void SetPitch(AudioNodeId voice, float pitch)
    {
        mab_sound* sound = SoundOf(voice);
        if (sound is not null)
        {
            mab_sound_set_pitch(sound, pitch);
        }
    }

    public void SetPan(AudioNodeId voice, float pan)
    {
        mab_sound* sound = SoundOf(voice);
        if (sound is not null)
        {
            mab_sound_set_pan(sound, pan);
        }
    }

    public void SetLooping(AudioNodeId voice, bool looping)
    {
        mab_sound* sound = SoundOf(voice);
        if (sound is not null)
        {
            mab_sound_set_looping(sound, looping ? 1 : 0);
        }
    }

    public void SetLoopPoints(AudioNodeId voice, ulong startFrame, ulong endFrame)
    {
        int index = NodeIndex(voice);
        if ((index < 0) || !m_nodes[index].OverBuffer)
        {
            return;
        }

        Node node = m_nodes[index];
        _ = mab_sound_set_loop_point_frames((mab_sound*)node.Object, startFrame,
            (endFrame > 0) ? endFrame : node.BufferFrames);
    }

    public void Seek(AudioNodeId voice, float seconds)
    {
        int index = NodeIndex(voice);
        if ((index >= 0) && m_nodes[index].OverBuffer)
        {
            _ = ma_sound_seek_to_second((mab_sound*)m_nodes[index].Object,
                System.Math.Max(seconds, 0.0f));
        }
    }

    public float CursorSeconds(AudioNodeId voice)
    {
        int index = NodeIndex(voice);
        if ((index < 0) || !m_nodes[index].OverBuffer)
        {
            return 0.0f;
        }

        float cursor = 0.0f;
        return (mab_sound_get_cursor_seconds((mab_sound*)m_nodes[index].Object, &cursor) == 0)
            ? cursor
            : 0.0f;
    }

    public void SetSpatialParams(AudioNodeId voice, AudioSpatialParams parameters)
    {
        mab_sound* sound = SoundOf(voice);
        if (sound is null)
        {
            return;
        }

        mab_sound_set_attenuation_model(sound, (uint)parameters.AttenuationModel);
        mab_sound_set_min_distance(sound, parameters.MinDistance);
        mab_sound_set_max_distance(sound, parameters.MaxDistance);
        mab_sound_set_rolloff(sound, parameters.Rolloff);
        mab_sound_set_doppler_factor(sound, parameters.DopplerFactor);
        float noCone = Diligent.Core.Math.Pi * 2.0f;
        if ((parameters.ConeInnerRadians < noCone) || (parameters.ConeOuterRadians < noCone))
        {
            mab_sound_set_cone(sound, parameters.ConeInnerRadians, parameters.ConeOuterRadians,
                parameters.ConeOuterGain);
        }
    }

    public void SetPosition(AudioNodeId voice, Float3 position, Float3 velocity)
    {
        mab_sound* sound = SoundOf(voice);
        if (sound is not null)
        {
            mab_sound_set_position(sound, position.X, position.Y, position.Z);
            mab_sound_set_velocity(sound, velocity.X, velocity.Y, velocity.Z);
        }
    }

    // ---- listeners ----

    public void SetListener(uint index, Float3 position, Float3 forward, Float3 up,
        Float3 velocity)
    {
        if (index >= ListenerCount)
        {
            return;
        }

        mab_engine_listener_set_position(m_engine, index, position.X, position.Y, position.Z);
        mab_engine_listener_set_direction(m_engine, index, forward.X, forward.Y, forward.Z);
        mab_engine_listener_set_world_up(m_engine, index, up.X, up.Y, up.Z);
        mab_engine_listener_set_velocity(m_engine, index, velocity.X, velocity.Y, velocity.Z);
    }

    public void SetListenerEnabled(uint index, bool enabled)
    {
        if (index < ListenerCount)
        {
            mab_engine_listener_set_enabled(m_engine, index, enabled ? 1 : 0);
        }
    }

    // ---- the mixing thread ----

    /// The engine's DSP stage, ON THE AUDIO THREAD.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void DspProcess(void* user, float* framesIn, float* framesOut,
        uint frameCount, uint channels)
    {
        IAudioDsp dsp = (IAudioDsp)GCHandle.FromIntPtr((nint)user).Target!;
        dsp.Process(framesIn, framesOut, frameCount, channels);
    }

    /// A stream voice's read, ON THE AUDIO THREAD. An underrun plays silence for the rest, so the
    /// voice plays on and picks the stream up; nought only once the stream has ended.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static ulong StreamRead(void* user, float* outFrames, ulong frames)
    {
        IAudioPcmSource source = (IAudioPcmSource)GCHandle.FromIntPtr((nint)user).Target!;
        ulong got = source.Read(outFrames, frames);
        if ((got < frames) && !source.Ended)
        {
            uint channels = source.Channels;
            new Span<float>(outFrames + (got * channels), (int)((frames - got) * channels))
                .Clear();
            got = frames;
        }

        return got;
    }

    // ---- the table ----

    private AudioNodeId Add(NodeKind kind, void* nativeObject) =>
        Add(new Node { Kind = kind, Object = nativeObject });

    private AudioNodeId Add(Node node)
    {
        if (m_free.Count > 0)
        {
            uint index = m_free[^1];
            m_free.RemoveAt(m_free.Count - 1);
            m_nodes[(int)index] = node;
            return new AudioNodeId(index + 1);
        }

        m_nodes.Add(node);
        return new AudioNodeId((uint)m_nodes.Count);
    }

    /// The node's index in the table, or negative.
    private int NodeIndex(AudioNodeId id)
    {
        if ((id.Value == 0) || (id.Value > (uint)m_nodes.Count))
        {
            return -1;
        }

        int index = (int)id.Value - 1;
        return (m_nodes[index].Kind != NodeKind.Free) ? index : -1;
    }

    private mab_node* GraphNode(AudioNodeId id)
    {
        int index = NodeIndex(id);
        if (index < 0)
        {
            return null;
        }

        Node node = m_nodes[index];
        return node.Kind switch
        {
            NodeKind.Group => mab_sound_group_get_node((mab_sound_group*)node.Object),
            NodeKind.Voice => mab_sound_get_node((mab_sound*)node.Object),
            _ => (mab_node*)node.Object,
        };
    }

    /// A voice or a group: a group IS a sound to miniaudio, so the sound calls take either.
    private mab_sound* SoundOf(AudioNodeId id)
    {
        int index = NodeIndex(id);
        if (index < 0)
        {
            return null;
        }

        Node node = m_nodes[index];
        return ((node.Kind == NodeKind.Group) || (node.Kind == NodeKind.Voice))
            ? (mab_sound*)node.Object
            : null;
    }

    private int BufferIndex(AudioBufferId id)
    {
        if ((id.Value == 0) || (id.Value > (uint)m_buffers.Count)
            || !m_buffers[(int)id.Value - 1].Used)
        {
            return -1;
        }

        return (int)id.Value - 1;
    }

    private struct Node
    {
        public NodeKind Kind;

        /// The miniaudio object: a sound, a group or a node.
        public void* Object;

        /// A buffer voice's length (the loop's end when none is given); nought for a stream
        /// voice.
        public ulong BufferFrames;
        public bool OverBuffer;

        /// A DSP stage's or a stream voice's managed object, as its callbacks' user word.
        public GCHandle Target;
    }

    private struct Buffer
    {
        public float* Frames;
        public ulong FrameCount;
        public uint Channels;
        public uint SampleRate;
        public bool Used;
    }
}
