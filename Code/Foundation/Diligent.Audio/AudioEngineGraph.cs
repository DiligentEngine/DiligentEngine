using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core.Logging;
using MiniAudio;

using static Diligent.Core.Math;
using static MiniAudio.MiniAudioNative;

namespace Diligent.Audio;

/// The graph: bringing it up, tearing it down, registering payloads, and the effect chains.
public sealed unsafe partial class AudioEngine
{
    /// Where the filter sits with no muffling at all: just under Nyquist, with a ceiling at twenty
    /// kilohertz on the high rates.
    private float OpenCutoffHz
        => Min(20000.0f, mab_engine_get_sample_rate(m_engine) * 0.45f);

    /// Registers a clip's payload with the resource manager, decoding it once unless it was asked
    /// to stay compressed.
    ///
    /// The manager holds it BY REFERENCE, so the entry owns the frames and keeps the clip alive for
    /// as long as anything can play it. The arrays are PINNED for that reason: the Beef's lists
    /// never moved, and a managed array may.
    private RegisteredClip? EnsureRegistered(AudioClip clip, bool wantMono)
    {
        ulong key = clip.InstanceId;

        if (!m_registeredClips.TryGetValue(key, out RegisteredClip? entry))
        {
            entry = new RegisteredClip { Clip = clip };
            m_registeredClips[key] = entry;
        }

        if (!entry.Registered)
        {
            byte[] nameZ = NullTerminated("dclip:" + key.ToString("X",
                System.Globalization.CultureInfo.InvariantCulture));

            int result = -1;
            if (clip.KeepCompressed)
            {
                // Compressed in memory: decoded as it plays rather than up front.
                byte[] encoded = clip.EncodedData.ToArray();
                entry.EncodedPin = GCHandle.Alloc(encoded, GCHandleType.Pinned);
                fixed (byte* namePtr = nameZ)
                {
                    result = mab_register_encoded_data(m_engine, namePtr,
                        (void*)entry.EncodedPin.AddrOfPinnedObject(), (nuint)encoded.Length);
                }
            }
            else
            {
                List<float> frames = [];
                if (AudioCodec.DecodeToFloat(clip.EncodedBytes, 0, frames, out uint channels,
                    out ulong frameCount))
                {
                    entry.DecodedFrames = frames.ToArray();
                    entry.DecodedChannels = channels;
                    entry.DecodedFrameCount = frameCount;
                    entry.DecodedPin = GCHandle.Alloc(entry.DecodedFrames, GCHandleType.Pinned);
                    fixed (byte* namePtr = nameZ)
                    {
                        result = mab_register_decoded_data(m_engine, namePtr,
                            (void*)entry.DecodedPin.AddrOfPinnedObject(), frameCount,
                            (uint)mab_format.F32, channels, clip.SampleRate);
                    }
                }
            }

            entry.Registered = result == 0;
            if (!entry.Registered)
            {
                Console.Error.WriteLine("Audio: a clip failed to decode or register, so it is not "
                    + "playable");
                return null;
            }
        }

        if (wantMono && !entry.MonoRegistered)
        {
            byte[] nameZ = NullTerminated("dclipm:" + key.ToString("X",
                System.Globalization.CultureInfo.InvariantCulture));

            List<float> frames = [];
            if (AudioCodec.DecodeToFloat(clip.EncodedBytes, 1, frames, out _,
                out ulong frameCount))
            {
                entry.MonoFrames = frames.ToArray();
                entry.MonoFrameCount = frameCount;
                entry.MonoPin = GCHandle.Alloc(entry.MonoFrames, GCHandleType.Pinned);
                fixed (byte* namePtr = nameZ)
                {
                    entry.MonoRegistered = mab_register_decoded_data(m_engine, namePtr,
                        (void*)entry.MonoPin.AddrOfPinnedObject(), frameCount,
                        (uint)mab_format.F32, 1, clip.SampleRate) == 0;
                }
            }
        }

        return entry;
    }

    /// The node a bus's output feeds when it carries NO effects: Master for the leaves, and the
    /// graph's endpoint for Master itself.
    private mab_node* BusParentNode(int bus)
    {
        if (bus == (int)AudioBus.Master)
        {
            return mab_engine_get_endpoint(m_engine);
        }

        mab_sound_group* master = m_busGroups[(int)AudioBus.Master];
        return (master is not null) ? mab_sound_group_get_node(master) : null;
    }

    /// The voice chain's LAST node, which is what attaches to the group: the splitter's dry output
    /// if there is one, else the distance filter, else the sound itself.
    private static mab_node* VoiceOutputNode(VoiceSlot slot)
    {
        if (slot.SplitterNode is not null)
        {
            return slot.SplitterNode;
        }

        if (slot.LowpassNode is not null)
        {
            return slot.LowpassNode;
        }

        return mab_sound_get_node(slot.Sound);
    }

    private void InitializeBusGroups()
    {
        // Master first, since the leaves parent to it.
        for (int bus = 0; bus < AudioBusCount.Count; bus++)
        {
            mab_node* parent = (bus == (int)AudioBus.Master)
                ? null
                : mab_sound_group_get_node(m_busGroups[(int)AudioBus.Master]);
            m_busGroups[bus] = mab_sound_group_create(m_engine, 0, parent);
        }
    }

    private bool InitializeEngine(bool withoutDevice)
    {
        // NO BACKEND AT ALL IS A STATE, distinct from no playback device. A browser build links
        // only the native code its host asked for, and miniaudio is not in that set, so the first
        // call below throws DllNotFoundException("miniaudio") rather than answering. Headless does
        // not help there: it still creates a native engine. Caught here so the engine comes up
        // SILENT with its handles valid, which is what the headless path already promises
        // callers, rather than taking the whole subsystem's startup down with it.
        try
        {
            return InitializeEngineCore(withoutDevice);
        }
        catch (DllNotFoundException)
        {
            ReportNoBackend();
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            // A library that IS there but is missing a symbol, which is the same outcome for a
            // caller and worth saying separately when someone comes to read a log.
            ReportNoBackend();
            return false;
        }
    }

    /// Said ONCE per engine: a silent engine logs on the way up, not on every voice.
    private void ReportNoBackend()
    {
        m_initialized = false;
        if (m_reportedNoBackend)
        {
            return;
        }

        m_reportedNoBackend = true;
        GlobalLogger.Log(LogLevel.Warning,
            $"Audio: no miniaudio backend in this build, so the engine is silent: voices "
            + $"advance, handles stay valid and nothing is heard. A host that wants sound has "
            + $"to link the library (NativeFileReference on web).");
    }

    private bool m_reportedNoBackend;

    private bool InitializeEngineCore(bool withoutDevice)
    {
        if (m_vfsCallbacks is null)
        {
            // Unmanaged, because the backend keeps the pointer rather than copying the table.
            m_vfsCallbacks = (mab_vfs_callbacks*)NativeMemory.AllocZeroed(
                (nuint)sizeof(mab_vfs_callbacks));
            m_vfsCallbacks->OnOpen = &VfsOpen;
            m_vfsCallbacks->OnClose = &VfsClose;
            m_vfsCallbacks->OnRead = &VfsRead;
            m_vfsCallbacks->OnSeek = &VfsSeek;
            m_vfsCallbacks->OnTell = &VfsTell;
            m_vfsCallbacks->OnSize = &VfsSize;
        }

        if (m_vfs is null)
        {
            m_self = GCHandle.Alloc(this);
            m_vfs = mab_vfs_create(m_vfsCallbacks, (void*)GCHandle.ToIntPtr(m_self));
        }

        uint listeners = (uint)Clamp((int)m_settings.ListenerCount, 1, 4);
        uint sampleRate = (m_settings.SampleRate != 0) ? m_settings.SampleRate : 48000;

        m_engine = withoutDevice
            ? mab_engine_create(m_vfs, listeners, 1, 2, sampleRate)
            : mab_engine_create(m_vfs, listeners, 0, 0, 0);

        m_initialized = m_engine is not null;

        // A master volume set before the engine came up still has to land.
        if (m_initialized && (m_masterVolume != 1.0f))
        {
            mab_engine_set_volume(m_engine, m_masterVolume);
        }

        return m_initialized;
    }

    /// Tears the graph down from the leaves up, so nothing is destroyed while something else still
    /// feeds it.
    private void Shutdown()
    {
        if (m_initialized)
        {
            while (m_dyingVoices.Count > 0)
            {
                ReapDyingVoice(m_dyingVoices.Count - 1);
            }

            foreach (VoiceSlot slot in m_voices)
            {
                ReleaseSlot(slot);
            }

            List<ulong> groupIds = [.. m_sceneGroups.Keys];
            foreach (ulong id in groupIds)
            {
                DestroySceneGroupData(id);
            }

            List<ulong> runIds = [.. m_runGroups.Keys];
            foreach (ulong id in runIds)
            {
                DestroyRunGroupData(id);
            }

            foreach (CustomBusData bus in m_customBuses)
            {
                DestroyCustomBus(bus);
            }

            m_customBuses.Clear();

            for (int bus = 0; bus < AudioBusCount.Count; bus++)
            {
                ClearBusEffects(bus);
            }

            for (int bus = AudioBusCount.Count - 1; bus >= 0; bus--)
            {
                if (m_busGroups[bus] is not null)
                {
                    mab_sound_group_destroy(m_busGroups[bus]);
                    m_busGroups[bus] = null;
                }
            }

            mab_engine_destroy(m_engine);
            m_engine = null;
            m_initialized = false;
        }

        if (m_vfs is not null)
        {
            mab_vfs_destroy(m_vfs);
            m_vfs = null;
        }

        if (m_self.IsAllocated)
        {
            m_self.Free();
        }

        if (m_vfsCallbacks is not null)
        {
            NativeMemory.Free(m_vfsCallbacks);
            m_vfsCallbacks = null;
        }

        // The payloads outlive the engine by exactly this much: they are unpinned once nothing can
        // be reading them.
        foreach (RegisteredClip entry in m_registeredClips.Values)
        {
            entry.Unpin();
        }

        m_registeredClips.Clear();
    }

    // ==================== the reverb node ====================

    /// One block of the reverb, ON THE AUDIO THREAD.
    ///
    /// Anything but stereo passes straight through: Freeverb's topology IS a stereo one, and a
    /// wrong-width guess is worse than no reverb.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void ReverbProcess(void* user, float* framesIn, float* framesOut,
        uint frameCount, uint channels)
    {
        ReverbNode reverb = (ReverbNode)GCHandle.FromIntPtr((nint)user).Target!;
        if ((channels == 2) && reverb.State.IsInitialized)
        {
            reverb.State.ProcessStereo(framesIn, framesOut, frameCount);
        }
        else
        {
            long bytes = (long)frameCount * channels * sizeof(float);
            Buffer.MemoryCopy(framesIn, framesOut, bytes, bytes);
        }
    }

    private ReverbNode? CreateReverbNode(AudioReverbParams parameters)
    {
        ReverbNode reverb = new ReverbNode();
        reverb.State.Initialize(mab_engine_get_sample_rate(m_engine));
        reverb.State.SetParams(parameters);
        reverb.Self = GCHandle.Alloc(reverb);
        reverb.Node = mab_custom_node_create(m_engine, &ReverbProcess,
            (void*)GCHandle.ToIntPtr(reverb.Self));
        if (reverb.Node is null)
        {
            reverb.Self.Free();
            return null;
        }

        return reverb;
    }

    private static void DestroyReverbNode(ReverbNode? reverb)
    {
        if (reverb is null)
        {
            return;
        }

        if (reverb.Node is not null)
        {
            mab_custom_node_destroy(reverb.Node);
            reverb.Node = null;
        }

        // After the node is gone, so no block can still be reading through it.
        if (reverb.Self.IsAllocated)
        {
            reverb.Self.Free();
        }
    }

    // ==================== effect chains ====================

    /// Frees every node in the chain. The caller re-attaches the source FIRST, so nothing is
    /// destroyed while the graph still points at it.
    private static void ClearEffectChain(List<BusEffectNode> chain)
    {
        foreach (BusEffectNode effect in chain)
        {
            switch (effect.Kind)
            {
                case AudioBusEffectKind.Lowpass:
                    mab_lpf_node_destroy(effect.Node);
                    break;

                case AudioBusEffectKind.Highpass:
                    mab_hpf_node_destroy(effect.Node);
                    break;

                case AudioBusEffectKind.Delay:
                    mab_delay_node_destroy(effect.Node);
                    break;

                case AudioBusEffectKind.Reverb:
                    DestroyReverbNode(effect.Reverb);
                    break;

                default:
                    break;
            }
        }

        chain.Clear();
    }

    private void ClearBusEffects(int bus)
    {
        if (m_busGroups[bus] is not null)
        {
            _ = mab_node_attach_output_bus(mab_sound_group_get_node(m_busGroups[bus]), 0,
                BusParentNode(bus), 0);
        }

        ClearEffectChain(m_busEffects[bus]);
    }

    /// Rebuilds one bus's chain: group, then each effect in order, then the parent.
    private void BuildBusEffects(int bus, List<AudioBusEffectDesc> effects)
    {
        ClearBusEffects(bus);
        if (m_busGroups[bus] is null)
        {
            return;
        }

        BuildEffectChain(mab_sound_group_get_node(m_busGroups[bus]), m_busEffects[bus],
            BusParentNode(bus), effects);
    }

    /// The generic splice, shared by the fixed buses and the named ones: source, then each effect
    /// in order, then the parent. The chain must be empty on entry.
    ///
    /// An effect that fails to build is SKIPPED rather than breaking the chain, so a bad parameter
    /// costs its own effect and nothing downstream of it.
    private void BuildEffectChain(mab_node* source, List<BusEffectNode> chain, mab_node* parent,
        List<AudioBusEffectDesc> effects)
    {
        uint sampleRate = mab_engine_get_sample_rate(m_engine);

        mab_node* upstream = source;
        foreach (AudioBusEffectDesc desc in effects)
        {
            BusEffectNode effect = default;
            effect.Kind = desc.Kind;

            switch (desc.Kind)
            {
                case AudioBusEffectKind.Lowpass:
                    effect.Node = mab_lpf_node_create(m_engine, Max(desc.FrequencyHz, 10.0f),
                        LowpassOrder);
                    break;

                case AudioBusEffectKind.Highpass:
                    effect.Node = mab_hpf_node_create(m_engine, Max(desc.FrequencyHz, 10.0f),
                        LowpassOrder);
                    break;

                case AudioBusEffectKind.Delay:
                {
                    uint delayFrames = (uint)(Max(desc.DelaySeconds, 0.001f) * sampleRate);
                    effect.Node = mab_delay_node_create(m_engine, delayFrames,
                        Clamp(desc.DelayDecay, 0.0f, 0.99f));
                    break;
                }

                case AudioBusEffectKind.Reverb:
                {
                    AudioReverbParams parameters = new AudioReverbParams
                    {
                        RoomSize = desc.RoomSize,
                        Damping = desc.Damping,
                        Wet = desc.WetLevel,
                    };
                    effect.Reverb = CreateReverbNode(parameters);
                    if (effect.Reverb is not null)
                    {
                        effect.Node = effect.Reverb.Node;
                    }

                    break;
                }

                default:
                    continue;
            }

            if (effect.Node is null)
            {
                continue;
            }

            _ = mab_node_attach_output_bus(upstream, 0, effect.Node, 0);
            upstream = effect.Node;
            chain.Add(effect);
        }

        _ = mab_node_attach_output_bus(upstream, 0, parent, 0);
    }
}
