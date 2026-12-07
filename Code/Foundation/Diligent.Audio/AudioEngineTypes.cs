using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using MiniAudio;

namespace Diligent.Audio;

/// The engine's own record types. The Beef declared these nested inside the class; they stay
/// nested here so none of them is part of the module's surface.
public sealed unsafe partial class AudioEngine
{
    /// One open stream handed to the backend through the bridge.
    private sealed class BridgedFile
    {
        public IStream? Stream { get; set; }
    }

    /// A clip registered with the backend's resource manager.
    ///
    /// The manager holds the payload BY REFERENCE and does not copy it, so this owns the decoded
    /// frames; a compressed clip's encoded bytes are the clip's, and the clip being disposed takes
    /// this entry out first (ForgetClip).
    ///
    /// The Beef's frames were a List it deleted; here the arrays are PINNED, because the backend
    /// keeps the pointer it was handed and a managed array may move. Freed with the entry.
    private sealed class RegisteredClip
    {
        /// BORROWED.
        public AudioClip? Clip { get; set; }

        public float[] DecodedFrames { get; set; } = [];

        public ulong DecodedFrameCount { get; set; }

        public uint DecodedChannels { get; set; }

        public bool Registered { get; set; }

        /// The mono variant, for a spatial play of a multi channel clip.
        public bool MonoRegistered { get; set; }

        public float[] MonoFrames { get; set; } = [];

        public ulong MonoFrameCount { get; set; }

        /// The encoded bytes, pinned for a clip registered compressed.
        public System.Runtime.InteropServices.GCHandle EncodedPin { get; set; }

        public System.Runtime.InteropServices.GCHandle DecodedPin { get; set; }

        public System.Runtime.InteropServices.GCHandle MonoPin { get; set; }

        /// Lets go of every pin. The payload outlives the engine by exactly this much: it is freed
        /// once nothing can be reading it.
        public void Unpin()
        {
            if (EncodedPin.IsAllocated)
            {
                EncodedPin.Free();
            }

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

    private struct DedupeEntry
    {
        public double Time;
        public VoiceHandle Handle;
    }

    /// One link of an effect chain, typed so teardown calls the right destroy.
    private struct BusEffectNode
    {
        public AudioBusEffectKind Kind;
        public mab_node* Node;

        /// Set only for a reverb, whose state lives here rather than in C.
        public ReverbNode? Reverb;
    }

    /// A reverberator wrapped in a graph node: the maths is ours, the node is the backend's.
    private sealed class ReverbNode
    {
        public mab_node* Node { get; set; }

        public FreeverbState State { get; } = new FreeverbState();

        /// This node as the user word the backend hands its process callback.
        public System.Runtime.InteropServices.GCHandle Self { get; set; }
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

        public mab_sound_group* Group { get; set; }

        public List<BusEffectNode> Effects { get; } = [];

        /// Runs' and scenes' child groups under this bus, made lazily, the way the fixed buses have
        /// a child per run and per scene: a voice on this bus routes scene child, run child, this
        /// bus, so the run's and the scene's stop, pause, mute and gains reach it through the
        /// graph.
        public Dictionary<ulong, nint> RunChildren { get; } = [];

        public Dictionary<ulong, nint> SceneChildren { get; } = [];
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
        public mab_sound* Sound { get; set; }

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
        public mab_node* SplitterNode { get; set; }

        public float ReverbSend { get; set; }

        /// The distance filter, between the sound and its group.
        public mab_node* LowpassNode { get; set; }

        public float LowpassFloorHz { get; set; }

        public float LowpassMinDistance { get; set; } = 1.0f;

        public float LowpassMaxDistance { get; set; } = 100.0f;

        public float LowpassCutoffHz { get; set; }
    }

    /// A stolen voice's tail, fading out where nothing can address it.
    private sealed class DyingVoice
    {
        public mab_sound* Sound { get; set; }

        public mab_node* Lowpass { get; set; }

        public mab_node* Splitter { get; set; }

        public AudioClip? Clip { get; set; }
    }

    /// One scene's child groups, made lazily under each bus it actually uses.
    private sealed class SceneGroupData
    {
        /// The run whose groups this scene nests under; nought is the buses.
        public ulong RunGroup { get; set; }

        public nint[] Groups { get; } = new nint[AudioBusCount.Count];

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
        public nint[] Groups { get; } = new nint[AudioBusCount.Count];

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
