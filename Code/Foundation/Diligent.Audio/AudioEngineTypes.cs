using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Audio;

/// The engine's own record types. The Beef declared these nested inside the class; they stay
/// nested here so none of them is part of the module's surface.
public sealed unsafe partial class AudioEngine
{
    /// A clip decoded for the output, and the buffers made over it. The output does not copy, so
    /// this owns the frames; the clip being disposed takes this entry out first (ForgetClip).
    ///
    /// The Beef's frames were a List it deleted; here they are arrays PINNED for as long as a
    /// buffer is over them, because the output keeps the address it was handed and a managed array
    /// may move.
    private sealed class RegisteredClip
    {
        public float[] DecodedFrames { get; set; } = [];

        public AudioBufferId Buffer { get; set; }

        /// The spatial downmix.
        public float[] MonoFrames { get; set; } = [];

        public AudioBufferId MonoBuffer { get; set; }

        /// Did not decode: not tried again.
        public bool Failed { get; set; }

        public System.Runtime.InteropServices.GCHandle DecodedPin { get; set; }

        public System.Runtime.InteropServices.GCHandle MonoPin { get; set; }

        /// Lets go of every pin, once no buffer is over the frames.
        public void Unpin()
        {
            if (DecodedPin.IsAllocated)
            {
                DecodedPin.Free();
            }

            if (MonoPin.IsAllocated)
            {
                MonoPin.Free();
            }
        }
    }

    /// A stream voice's decoding ahead, and the job filling it now (null or done: none).
    private sealed class EngineStream : IDisposable
    {
        public EngineStream(AudioClip clip)
        {
            Clip = clip;
            FillWork = Stream.Fill;
        }

        public AudioPcmStream Stream { get; } = new AudioPcmStream();

        public Counter? Fill { get; set; }

        /// The fill, as the job runs it: made once rather than per fill.
        public Action FillWork { get; }

        /// What it decodes: a clip being disposed waits for its fill (ForgetClip). BORROWED.
        public AudioClip Clip { get; }

        public bool Filling => (Fill is not null) && (Fill.Value != 0);

        public void Dispose() => Stream.Dispose();
    }

    private struct DedupeEntry
    {
        public double Time;
        public VoiceHandle Handle;
    }

    /// One link of an effect chain.
    private struct BusEffectNode
    {
        public AudioBusEffectKind Kind;
        public AudioNodeId Node;

        /// Set only for a reverb, whose state lives here rather than in the backend.
        public ReverbNode? Reverb;
    }

    /// The engine's reverb as the output's DSP stage: the maths is ours, the node is the
    /// backend's.
    private sealed class ReverbNode : IAudioDsp
    {
        public AudioNodeId Node { get; set; }

        public FreeverbState State { get; } = new FreeverbState();

        /// One block, ON THE AUDIO THREAD. Anything but stereo passes straight through:
        /// Freeverb's topology IS a stereo one, and a wrong-width guess is worse than no reverb.
        public void Process(float* framesIn, float* framesOut, uint frames, uint channels)
        {
            if ((channels == 2) && State.IsInitialized)
            {
                State.ProcessStereo(framesIn, framesOut, frames);
            }
            else
            {
                long bytes = (long)frames * channels * sizeof(float);
                System.Buffer.MemoryCopy(framesIn, framesOut, bytes, bytes);
            }
        }
    }

    /// A named CUSTOM bus, realised as one more group parented per the layout.
    private sealed class CustomBusData
    {
        public string Name { get; set; } = string.Empty;

        /// The parent when there is no custom one.
        public AudioBus FixedParent { get; set; } = AudioBus.Master;

        /// An index into the custom buses, or negative.
        public int ParentCustom { get; set; } = -1;

        public float Volume { get; set; } = 1.0f;

        public bool Muted { get; set; }

        public AudioNodeId Group { get; set; }

        public List<BusEffectNode> Effects { get; } = [];

        /// Runs' and scenes' child groups under this bus, made lazily, the way the fixed buses have
        /// a child per run and per scene: a voice on this bus routes scene child, run child, this
        /// bus, so the run's and the scene's stop, pause, mute and gains reach it through the
        /// graph.
        public Dictionary<ulong, AudioNodeId> RunChildren { get; } = [];

        public Dictionary<ulong, AudioNodeId> SceneChildren { get; } = [];
    }

    /// A value eased from `From` to `To` over `Duration` seconds; inactive is settled.
    private struct VoiceRamp
    {
        public float From;
        public float To;
        public float Elapsed;
        public float Duration;
        public bool Active;

        public void Start(float current, float target, float seconds)
        {
            From = current;
            To = target;
            Elapsed = 0.0f;
            Duration = seconds;
            Active = true;
        }

        /// Advances by `dt` and answers the value now, eased in and out so a speed up has no
        /// corner.
        public float Advance(float dt)
        {
            Elapsed += dt;
            if (Elapsed >= Duration)
            {
                Active = false;
                return To;
            }

            float t = Elapsed / Duration;
            return From + ((To - From) * (t * t * (3.0f - (2.0f * t))));
        }
    }

    /// One pool slot.
    private sealed class VoiceSlot
    {
        public AudioNodeId Voice { get; set; }

        /// A stream voice's decoding ahead (OWNED until retired).
        public EngineStream? Stream { get; set; }

        /// While it plays; invalid when free.
        public VoiceHandle Handle { get; set; }

        public VoiceState State { get; set; } = VoiceState.Free;

        public byte Priority { get; set; }

        /// When it was played (m_playSerial): the oldest of a tie is taken.
        public ulong Started { get; set; }

        public bool Spatial { get; set; }

        public bool Looping { get; set; }

        /// Non empty means it routes through a named bus.
        public string CustomBusName { get; set; } = string.Empty;

        public Float3 Position { get; set; }

        public float Volume { get; set; } = 1.0f;

        public float Pitch { get; set; } = 1.0f;

        /// SetVoiceVolume and SetVoicePitch over a duration.
        public VoiceRamp VolumeRamp;
        public VoiceRamp PitchRamp;

        public AudioBus Bus { get; set; } = AudioBus.Effects;

        public ulong SceneGroup { get; set; }

        /// The run this voice belongs to: its own, or its scene group's.
        public ulong RunGroup { get; set; }

        /// BORROWED: the caller keeps the clip alive.
        public AudioClip? Clip { get; set; }

        /// A splitter at the END of the chain: its first output is the dry path to the group, its
        /// second feeds the scene's send reverb in parallel. Null when the voice was played with
        /// no send.
        public AudioNodeId SplitterNode { get; set; }

        public float ReverbSend { get; set; }

        /// The distance filter, between the voice and its group.
        public AudioNodeId LowpassNode { get; set; }

        public float LowpassFloorHz { get; set; }

        public float LowpassMinDistance { get; set; } = 1.0f;

        public float LowpassMaxDistance { get; set; } = 100.0f;

        public float LowpassCutoffHz { get; set; }
    }

    /// A stolen voice's tail, fading out where nothing can address it.
    private sealed class DyingVoice
    {
        public AudioNodeId Voice { get; set; }

        public AudioNodeId Lowpass { get; set; }

        public AudioNodeId Splitter { get; set; }

        public EngineStream? Stream { get; set; }

        public AudioClip? Clip { get; set; }
    }

    /// One scene's child groups, made lazily under each bus it actually uses.
    private sealed class SceneGroupData
    {
        /// The run whose groups this scene nests under; nought is the buses.
        public ulong RunGroup { get; set; }

        public AudioNodeId[] Groups { get; } = new AudioNodeId[AudioBusCount.Count];

        public bool Paused { get; set; }

        /// The zone reverb on the scene's own effects group.
        public ReverbNode? Reverb { get; set; }

        public float ReverbWet { get; set; }

        /// The per voice send target: a WET ONLY reverberator fed by the voices' splitters,
        /// straight into the effects bus. A zone retunes its room; whether it is heard is the
        /// VOICE's own knob rather than the zone's.
        public ReverbNode? SendReverb { get; set; }
    }

    /// One running game's groups: a child under each bus the run uses (lazy), the run's own bus
    /// gains, its music slot, and its whole run pause, mute and volume. The scene groups of the
    /// run parent under these instead of the buses.
    private sealed class RunGroupData
    {
        public AudioNodeId[] Groups { get; } = new AudioNodeId[AudioBusCount.Count];

        public float[] BusGain { get; } = [1.0f, 1.0f, 1.0f, 1.0f];

        public bool[] BusMuted { get; } = new bool[AudioBusCount.Count];

        public float Volume { get; set; } = 1.0f;

        public bool Paused { get; set; }

        public bool Muted { get; set; }

        /// Ramps toward nought (muted) or one over RunMuteFadeSeconds.
        public float MuteFactor { get; set; } = 1.0f;

        public VoiceHandle MusicVoice { get; set; }

        public List<NamedGain> NamedGains { get; } = [];

        public NamedGain? FindNamed(string name)
        {
            foreach (NamedGain entry in NamedGains)
            {
                if (entry.Name == name)
                {
                    return entry;
                }
            }

            return null;
        }

        public NamedGain EnsureNamed(string name)
        {
            NamedGain? found = FindNamed(name);
            if (found is not null)
            {
                return found;
            }

            NamedGain entry = new NamedGain { Name = name };
            NamedGains.Add(entry);
            return entry;
        }

        /// The run's own gain for one of a layout's custom buses, kept by name across a rebuild.
        public sealed class NamedGain
        {
            public string Name { get; set; } = string.Empty;

            public float Gain { get; set; } = 1.0f;

            public bool Muted { get; set; }
        }
    }
}
