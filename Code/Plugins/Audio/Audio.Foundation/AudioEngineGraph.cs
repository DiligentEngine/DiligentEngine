using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core.Logging;

using static Diligent.Core.Math;

namespace Diligent.Audio;

/// The graph: bringing it up, tearing it down, decoding clips for it, and the effect chains.
public sealed unsafe partial class AudioEngine
{
    /// Where the filter sits with no muffling at all: just under Nyquist, with a ceiling at twenty
    /// kilohertz on the high rates.
    private float OpenCutoffHz => Min(20000.0f, m_output!.SampleRate * 0.45f);

    /// Decodes a clip once for the output, and its mono downmix when a spatial play wants it.
    ///
    /// The output holds the frames BY REFERENCE, so the entry owns them for as long as anything
    /// can play them. The arrays are PINNED for that reason: the Beef's lists never moved, and a
    /// managed array may.
    private RegisteredClip? EnsureRegistered(AudioClip clip, bool wantMono)
    {
        ulong key = clip.InstanceId;

        if (!m_registeredClips.TryGetValue(key, out RegisteredClip? entry))
        {
            entry = new RegisteredClip();
            m_registeredClips[key] = entry;
        }

        if (entry.Failed)
        {
            return null;
        }

        if (!entry.Buffer.IsValid)
        {
            List<float> frames = [];
            if (AudioCodec.DecodeToFloat(clip.EncodedBytes, 0, frames, out uint channels,
                out _))
            {
                entry.DecodedFrames = frames.ToArray();
                entry.DecodedPin = GCHandle.Alloc(entry.DecodedFrames, GCHandleType.Pinned);
                entry.Buffer = m_output!.CreateBuffer(entry.DecodedFrames, channels,
                    clip.SampleRate);
            }

            if (!entry.Buffer.IsValid)
            {
                entry.Failed = true;
                entry.Unpin();
                Console.Error.WriteLine("Audio: a clip failed to decode, so it is not playable");
                return null;
            }
        }

        if (wantMono && !entry.MonoBuffer.IsValid)
        {
            List<float> frames = [];
            if (AudioCodec.DecodeToFloat(clip.EncodedBytes, 1, frames, out _, out _))
            {
                entry.MonoFrames = frames.ToArray();
                entry.MonoPin = GCHandle.Alloc(entry.MonoFrames, GCHandleType.Pinned);
                entry.MonoBuffer = m_output!.CreateBuffer(entry.MonoFrames, 1, clip.SampleRate);
            }
        }

        return entry;
    }

    private void DestroyBuffers(RegisteredClip entry)
    {
        if (m_output is null)
        {
            return;
        }

        if (entry.Buffer.IsValid)
        {
            m_output.DestroyBuffer(entry.Buffer);
        }

        if (entry.MonoBuffer.IsValid)
        {
            m_output.DestroyBuffer(entry.MonoBuffer);
        }

        entry.Buffer = new AudioBufferId();
        entry.MonoBuffer = new AudioBufferId();
    }

    /// The node a bus's output feeds when it carries NO effects: Master for the leaves, and the
    /// graph's endpoint for Master itself.
    private AudioNodeId BusParentNode(int bus)
    {
        if (bus == (int)AudioBus.Master)
        {
            return m_output!.Endpoint;
        }

        return m_busGroups[(int)AudioBus.Master];
    }

    /// The voice chain's LAST node, which is what attaches to the group: the splitter's dry output
    /// if there is one, else the distance filter, else the voice itself.
    private static AudioNodeId VoiceOutputNode(VoiceSlot slot)
    {
        if (slot.SplitterNode.IsValid)
        {
            return slot.SplitterNode;
        }

        if (slot.LowpassNode.IsValid)
        {
            return slot.LowpassNode;
        }

        return slot.Voice;
    }

    /// A group feeding <paramref name="parent"/> (made started), or none.
    private AudioNodeId MakeGroup(AudioNodeId parent)
    {
        AudioNodeId group = m_output!.CreateGroup();
        if (group.IsValid && parent.IsValid)
        {
            _ = m_output.Connect(group, 0, parent);
        }

        return group;
    }

    /// Destroys <paramref name="node"/> when it is one; the caller forgets it.
    private void FreeNode(AudioNodeId node)
    {
        if (node.IsValid)
        {
            m_output!.DestroyNode(node);
        }
    }

    private void InitializeBusGroups()
    {
        // Master first, since the leaves parent to it.
        for (int bus = 0; bus < AudioBusCount.Count; bus++)
        {
            m_busGroups[bus] = MakeGroup(BusParentNode(bus));
        }
    }

    private bool InitializeEngine(IAudioBackend backend, bool withoutDevice)
    {
        // NO BACKEND AT ALL IS A STATE, distinct from no playback device. A browser build links
        // only the native code its host asked for, and miniaudio is not in that set, so the first
        // call below throws DllNotFoundException("miniaudio") rather than answering. Headless does
        // not help there: it still creates a native engine. Caught here so the engine comes up
        // SILENT with its handles valid, which is what the headless path already promises
        // callers, rather than taking the whole subsystem's startup down with it.
        try
        {
            return InitializeEngineCore(backend, withoutDevice);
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

    private bool InitializeEngineCore(IAudioBackend backend, bool withoutDevice)
    {
        AudioOutputSettings settings = new AudioOutputSettings
        {
            Headless = withoutDevice,
            SampleRate = (m_settings.SampleRate != 0) ? m_settings.SampleRate : 48000,
            Channels = 2,
            ListenerCount = System.Math.Clamp(m_settings.ListenerCount, 1u,
                System.Math.Max(m_features.MaxListeners, 1u)),
        };
        m_output = backend.CreateOutput(settings);
        m_initialized = m_output is not null;

        // A master volume set before the engine came up still has to land.
        if (m_initialized && (m_masterVolume != 1.0f))
        {
            m_output!.SetMasterVolume(m_masterVolume);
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
                FreeNode(m_busGroups[bus]);
                m_busGroups[bus] = new AudioNodeId();
            }

            m_initialized = false;
        }

        // A stream a fill job still holds is freed once that job is done.
        foreach (EngineStream stream in m_retiredStreams)
        {
            FinishFill(stream);
            stream.Dispose();
        }

        m_retiredStreams.Clear();

        // The output goes before the decoded clips its buffers read.
        m_output?.Dispose();
        m_output = null;
        foreach (RegisteredClip entry in m_registeredClips.Values)
        {
            entry.Unpin();
        }

        m_registeredClips.Clear();
    }

    // ==================== the reverb ====================

    /// The engine's reverb as a DSP stage, or null when the backend has none.
    private ReverbNode? CreateReverbNode(AudioReverbParams parameters)
    {
        if (!m_features.DspStages)
        {
            Lacks(1 << 0, "DSP stages (the reverb)");
            return null;
        }

        ReverbNode reverb = new ReverbNode();
        reverb.State.Initialize(m_output!.SampleRate);
        reverb.State.SetParams(parameters);
        reverb.Node = m_output.CreateDsp(reverb);
        return reverb.Node.IsValid ? reverb : null;
    }

    private void DestroyReverbNode(ReverbNode? reverb)
    {
        if (reverb is null)
        {
            return;
        }

        FreeNode(reverb.Node);
        reverb.Node = new AudioNodeId();
    }

    // ==================== effect chains ====================

    /// Frees every node in the chain. The caller re-attaches the source FIRST, so nothing is
    /// destroyed while the graph still points at it.
    private void ClearEffectChain(List<BusEffectNode> chain)
    {
        foreach (BusEffectNode effect in chain)
        {
            if (effect.Kind == AudioBusEffectKind.Reverb)
            {
                DestroyReverbNode(effect.Reverb);
            }
            else
            {
                FreeNode(effect.Node);
            }
        }

        chain.Clear();
    }

    private void ClearBusEffects(int bus)
    {
        if (m_busGroups[bus].IsValid)
        {
            _ = m_output!.Connect(m_busGroups[bus], 0, BusParentNode(bus));
        }

        ClearEffectChain(m_busEffects[bus]);
    }

    /// Rebuilds one bus's chain: group, then each effect in order, then the parent.
    private void BuildBusEffects(int bus, List<AudioBusEffectDesc> effects)
    {
        ClearBusEffects(bus);
        if (!m_busGroups[bus].IsValid)
        {
            return;
        }

        BuildEffectChain(m_busGroups[bus], m_busEffects[bus], BusParentNode(bus), effects);
    }

    /// The generic splice, shared by the fixed buses and the named ones: source, then each effect
    /// in order, then the parent. The chain must be empty on entry.
    ///
    /// An effect that fails to build, or that the backend lacks, is SKIPPED rather than breaking
    /// the chain, so it costs its own effect and nothing downstream of it.
    private void BuildEffectChain(AudioNodeId source, List<BusEffectNode> chain,
        AudioNodeId parent, List<AudioBusEffectDesc> effects)
    {
        IAudioOutput output = m_output!;
        AudioNodeId upstream = source;
        foreach (AudioBusEffectDesc desc in effects)
        {
            BusEffectNode effect = default;
            effect.Kind = desc.Kind;

            switch (desc.Kind)
            {
                case AudioBusEffectKind.Lowpass:
                case AudioBusEffectKind.Highpass:
                    if (!m_features.Filters)
                    {
                        Lacks(1 << 1, "filters (bus effects, the distance low-pass)");
                        continue;
                    }

                    effect.Node = output.CreateFilter((desc.Kind == AudioBusEffectKind.Lowpass)
                        ? AudioFilterKind.Lowpass
                        : AudioFilterKind.Highpass, desc.FrequencyHz);
                    break;

                case AudioBusEffectKind.Delay:
                    if (!m_features.Delay)
                    {
                        Lacks(1 << 2, "delay (a bus effect)");
                        continue;
                    }

                    effect.Node = output.CreateDelay(desc.DelaySeconds, desc.DelayDecay);
                    break;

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

            if (!effect.Node.IsValid)
            {
                continue;
            }

            _ = output.Connect(upstream, 0, effect.Node);
            upstream = effect.Node;
            chain.Add(effect);
        }

        _ = output.Connect(upstream, 0, parent);
    }
}
