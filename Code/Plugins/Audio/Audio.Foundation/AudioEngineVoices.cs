using System;
using System.Collections.Generic;
using Diligent.Core;

using static Diligent.Core.Math;

namespace Diligent.Audio;

/// Voices: starting one, and everything a caller does to one afterwards.
public sealed unsafe partial class AudioEngine
{
    /// Starts a voice.
    ///
    /// An invalid handle comes back when the clip has nothing to play or the pool is full of higher
    /// priority voices. A same clip play within the merge window answers the existing voice's
    /// handle rather than stacking a duplicate.
    public VoiceHandle Play(AudioClip? clip, AudioPlayParams parameters = default)
    {
        if (!m_initialized || (clip is null))
        {
            return new VoiceHandle();
        }

        if (!clip.Stream && (clip.EncodedData.Count == 0))
        {
            return new VoiceHandle();
        }

        if (clip.Stream && (clip.StreamSource is null))
        {
            return new VoiceHandle();
        }

        ulong clipKey = clip.InstanceId;
        clip.Played = true;

        // The recent play merge: a repeat inside the window folds into the voice already going. An
        // opt out play neither merges NOR arms the window, or a persistent source would swallow
        // the legitimate one shots that follow it.
        if (parameters.AllowDedupe
            && m_recentPlays.TryGetValue(clipKey, out DedupeEntry recent)
            && ((m_timeSeconds - recent.Time) < m_settings.DedupeWindowSeconds)
            && (Resolve(recent.Handle) is not null))
        {
            return recent.Handle;
        }

        // A streamed clip, and one kept compressed, decode ahead of the voice; the rest decode
        // whole before it plays.
        bool decodesAhead = clip.Stream || clip.KeepCompressed;
        bool spatial = parameters.Spatial && m_features.Spatial;
        if (parameters.Spatial && !m_features.Spatial)
        {
            Lacks(1 << 3, "3D voices");
        }

        bool wantMonoDownmix = spatial && (clip.Channels > 1) && !decodesAhead;
        if (spatial && (clip.Channels > 1))
        {
            WarnAboutSpatialMultichannel(decodesAhead);
        }

        // What the voice plays: a buffer of the decoded clip, or a stream decoding it ahead.
        AudioVoiceDesc desc = new AudioVoiceDesc { Spatial = spatial };
        EngineStream? stream = null;
        if (decodesAhead)
        {
            if (!m_features.Streams)
            {
                Lacks(1 << 4, "stream voices (streamed and compressed clips)");
                return new VoiceHandle();
            }

            stream = new EngineStream(clip);
            if (!stream.Stream.Open(clip))
            {
                stream.Dispose();
                Console.Error.WriteLine("Audio: a clip failed to decode, so it is not playable");
                return new VoiceHandle();
            }

            desc.Stream = stream.Stream;
        }
        else
        {
            RegisteredClip? registered = EnsureRegistered(clip, wantMonoDownmix);
            if (registered is null)
            {
                return new VoiceHandle();
            }

            desc.Buffer = (wantMonoDownmix && registered.MonoBuffer.IsValid)
                ? registered.MonoBuffer
                : registered.Buffer;
        }

        int slotIndex = AcquireSlot(clip.Stream, parameters.Priority);
        if (slotIndex < 0)
        {
            RetireStream(stream);
            return new VoiceHandle();
        }

        VoiceSlot slot = m_voices[slotIndex];

        // A scene group's voice belongs to the scene's run; a scene less voice to its own.
        ulong runGroup = parameters.RunGroup;
        if (parameters.SceneGroup != 0)
        {
            runGroup = m_sceneGroups.TryGetValue(parameters.SceneGroup,
                out SceneGroupData? sceneData) ? sceneData.RunGroup : 0;
        }

        // A known custom bus overrides the fixed one. An unknown name warns once and falls back: a
        // typo in content must never silence a game.
        AudioNodeId group = GroupFor(parameters.SceneGroup, runGroup, parameters.Bus);
        int customBusIndex = -1;
        string busName = parameters.BusName.IsEmpty ? string.Empty
            : new string(parameters.BusName.Span);
        if (busName.Length > 0)
        {
            customBusIndex = FindCustomBus(busName);
            if ((customBusIndex >= 0) && m_customBuses[customBusIndex].Group.IsValid)
            {
                group = CustomGroupFor(parameters.SceneGroup, runGroup, customBusIndex);
            }
            else
            {
                customBusIndex = -1;
                if (!m_warnedUnknownBusName)
                {
                    m_warnedUnknownBusName = true;
                    Console.Error.WriteLine($"Audio: a play addressed the unknown custom bus "
                        + $"'{busName}', so it used the fixed bus instead; further such warnings "
                        + "are suppressed");
                }
            }
        }

        IAudioOutput output = m_output!;
        slot.Voice = output.CreateVoice(desc);
        if (!slot.Voice.IsValid)
        {
            RetireStream(stream);
            Console.Error.WriteLine("Audio: a voice failed to start for a clip");
            return new VoiceHandle();
        }

        slot.Stream = stream;
        if (group.IsValid)
        {
            _ = output.Connect(slot.Voice, 0, group);
        }

        slot.State = parameters.StartPaused ? VoiceState.Paused : VoiceState.Playing;
        slot.Priority = parameters.Priority;
        slot.Started = ++m_playSerial;
        slot.Spatial = spatial;
        slot.Position = parameters.Position;
        slot.Volume = parameters.Volume;
        slot.Pitch = parameters.Pitch;
        slot.VolumeRamp = default;
        slot.PitchRamp = default;
        slot.Bus = parameters.Bus;
        slot.CustomBusName = (customBusIndex >= 0) ? busName : string.Empty;
        slot.SceneGroup = parameters.SceneGroup;
        slot.RunGroup = runGroup;
        slot.Clip = clip;
        slot.Looping = parameters.Loop || clip.Loop;

        if (spatial)
        {
            SpliceDistanceLowpass(slot, parameters, group);
        }

        SpliceReverbSend(slot, parameters, group);
        ApplyVoiceParams(slot, parameters, clip);
        if (parameters.StartSeconds > 0.0f)
        {
            SeekSlot(slot, parameters.StartSeconds);
        }

        // A stream's first blocks are decoded now, so the voice has them when it starts.
        if ((stream is not null) && !stream.Filling)
        {
            stream.Stream.Fill();
        }

        // A paused scene's or run's group is halted, so a voice started under it stays frozen until
        // it resumes, on a custom bus as on a fixed one.
        if (!parameters.StartPaused)
        {
            output.StartNode(slot.Voice, 0);
        }

        Handle<VoiceTag> made = m_handles.Allocate((uint)slotIndex);
        slot.Handle = new VoiceHandle(made.Index, made.Generation);
        VoiceHandle handle = slot.Handle;
        if (parameters.AllowDedupe)
        {
            m_recentPlays[clipKey] = new DedupeEntry { Time = m_timeSeconds, Handle = handle };
        }

        return handle;
    }

    /// A spatial play of a multi channel clip is a mistake worth naming once.
    ///
    /// Three dimensional imaging wants ONE channel: a stereo source placed at a point is two
    /// sources at that point, which images as nothing in particular. A clip decoded whole is
    /// downmixed for real; one decoded ahead (streamed, or kept compressed) plays as it is, since
    /// decoding it twice to fix an import is worse than the imaging.
    private void WarnAboutSpatialMultichannel(bool decodesAhead)
    {
        if (decodesAhead)
        {
            if (!m_warnedStreamStereoSpatial)
            {
                m_warnedStreamStereoSpatial = true;
                Console.Error.WriteLine("Audio: a STREAMED or compressed multi channel clip is "
                    + "being spatialised; reimport it forced to mono for correct imaging; further "
                    + "such warnings are suppressed");
            }
        }
        else if (!m_warnedMonoDownmix)
        {
            m_warnedMonoDownmix = true;
            Console.Error.WriteLine("Audio: a multi channel clip is being spatialised, so it is "
                + "downmixed to mono at play; reimport it forced to mono to avoid the cost; "
                + "further such warnings are suppressed");
        }
    }

    /// Splices the distance filter between the voice and its group. It is wholly per voice; a floor
    /// of nought puts no node in the chain at all.
    private void SpliceDistanceLowpass(VoiceSlot slot, AudioPlayParams parameters,
        AudioNodeId group)
    {
        if ((parameters.DistanceLowpassHz <= 0.0f) || !group.IsValid)
        {
            return;
        }

        if (!m_features.Filters)
        {
            Lacks(1 << 1, "filters (bus effects, the distance low-pass)");
            return;
        }

        IAudioOutput output = m_output!;
        AudioNodeId node = output.CreateFilter(AudioFilterKind.Lowpass, OpenCutoffHz);
        if (!node.IsValid)
        {
            return;
        }

        if (output.Connect(node, 0, group) && output.Connect(slot.Voice, 0, node))
        {
            slot.LowpassNode = node;
            slot.LowpassFloorHz = parameters.DistanceLowpassHz;
            slot.LowpassMinDistance = parameters.MinDistance;
            slot.LowpassMaxDistance = parameters.MaxDistance;

            // Nought forces the first mapping to land rather than being read as unchanged.
            slot.LowpassCutoffHz = 0.0f;
        }
        else
        {
            output.DestroyNode(node);
            _ = output.Connect(slot.Voice, 0, group);
        }
    }

    /// Splices the send: a splitter at the end of the chain whose first output is the dry path and
    /// whose second feeds the scene's send reverb in PARALLEL.
    private void SpliceReverbSend(VoiceSlot slot, AudioPlayParams parameters, AudioNodeId group)
    {
        if ((parameters.ReverbSend <= 0.0f) || (parameters.SceneGroup == 0) || !group.IsValid)
        {
            return;
        }

        if (!m_features.Splitters)
        {
            Lacks(1 << 5, "splitters (the reverb send)");
            return;
        }

        ReverbNode? sendReverb = EnsureSceneSendReverb(parameters.SceneGroup);
        if (sendReverb is null)
        {
            return;
        }

        IAudioOutput output = m_output!;
        float send = Clamp(parameters.ReverbSend, 0.0f, 1.0f);
        AudioNodeId splitter = output.CreateSplitter();
        if (!splitter.IsValid)
        {
            return;
        }

        // The chain's current end feeds the splitter, and the splitter feeds both paths.
        AudioNodeId tail = slot.LowpassNode.IsValid ? slot.LowpassNode : slot.Voice;
        if (output.Connect(splitter, 0, group) && output.Connect(splitter, 1, sendReverb.Node)
            && output.Connect(tail, 0, splitter))
        {
            output.SetOutputGain(splitter, 1, send);
            slot.SplitterNode = splitter;
            slot.ReverbSend = send;
        }
        else
        {
            output.DestroyNode(splitter);
            _ = output.Connect(tail, 0, group);
        }
    }

    private void ApplyVoiceParams(VoiceSlot slot, AudioPlayParams parameters, AudioClip clip)
    {
        IAudioOutput output = m_output!;
        output.SetVolume(slot.Voice, parameters.Volume * clip.Gain);
        output.SetPitch(slot.Voice, parameters.Pitch);

        ulong loopEnd = (clip.LoopEndFrame > 0) ? clip.LoopEndFrame : 0;
        if (slot.Stream is not null)
        {
            // A stream's loop is its writer's: it wraps the decoder.
            slot.Stream.Stream.SetLooping(slot.Looping);
            slot.Stream.Stream.SetLoopPoints(clip.LoopStartFrame, loopEnd);
        }
        else
        {
            output.SetLooping(slot.Voice, slot.Looping);
            if (slot.Looping && ((clip.LoopStartFrame > 0) || (clip.LoopEndFrame > 0)))
            {
                output.SetLoopPoints(slot.Voice, clip.LoopStartFrame, loopEnd);
            }
        }

        if (slot.Spatial)
        {
            AudioSpatialParams spatial = new AudioSpatialParams
            {
                AttenuationModel = parameters.AttenuationModel,
                MinDistance = parameters.MinDistance,
                MaxDistance = parameters.MaxDistance,
                Rolloff = parameters.Rolloff,
                DopplerFactor = parameters.DopplerFactor,
            };
            if ((parameters.ConeInnerAngleDegrees < 360.0f)
                || (parameters.ConeOuterAngleDegrees < 360.0f))
            {
                spatial.ConeInnerRadians = parameters.ConeInnerAngleDegrees * DegreesToRadians;
                spatial.ConeOuterRadians = parameters.ConeOuterAngleDegrees * DegreesToRadians;
                spatial.ConeOuterGain = parameters.ConeOuterGain;
            }

            output.SetSpatialParams(slot.Voice, spatial);
            output.SetPosition(slot.Voice, parameters.Position, parameters.Velocity);
        }
        else
        {
            output.SetPan(slot.Voice, parameters.Pan);
        }
    }

    /// Fades out over the stop window and then reaps. Safe on a stale handle.
    public void Stop(VoiceHandle handle) => Stop(handle, 0.0f);

    /// The same, fading out over `fadeSeconds`, at least the click free stop window.
    public void Stop(VoiceHandle handle, float fadeSeconds)
    {
        VoiceSlot? slot = Resolve(handle);
        if (slot is null)
        {
            return;
        }

        // A paused voice is silent already, so there is nothing to fade out of.
        if (slot.State == VoiceState.Paused)
        {
            ReleaseSlot(slot);
            return;
        }

        if (slot.State != VoiceState.Stopping)
        {
            ulong fade = System.Math.Max(
                (ulong)((System.Math.Max(fadeSeconds, 0.0f) * 1000.0f) + 0.5f),
                FadeMilliseconds);
            m_output!.StopNode(slot.Voice, fade);
            slot.State = VoiceState.Stopping;
        }
    }

    public void StopAll()
    {
        for (int i = 0; i < m_voices.Count; i++)
        {
            if (m_voices[i].State != VoiceState.Free)
            {
                Stop(m_voices[i].Handle);
            }
        }
    }

    /// Pausing fades out but KEEPS the cursor; resuming fades back in.
    public void SetPaused(VoiceHandle handle, bool paused)
    {
        VoiceSlot? slot = Resolve(handle);
        if ((slot is null) || (slot.State == VoiceState.Stopping))
        {
            return;
        }

        if (paused)
        {
            if (slot.State == VoiceState.Paused)
            {
                return;
            }

            m_output!.StopNode(slot.Voice, FadeMilliseconds);
            slot.State = VoiceState.Paused;
            return;
        }

        if (slot.State != VoiceState.Paused)
        {
            return;
        }

        m_output!.StartNode(slot.Voice, FadeMilliseconds);
        slot.State = VoiceState.Playing;
    }

    /// Moves the voice's cursor to `seconds` into its clip (a sequence keeping a sound on its
    /// playhead). A stream decodes on from there, its cursor told at once.
    public void SeekVoice(VoiceHandle handle, float seconds)
    {
        VoiceSlot? slot = Resolve(handle);
        if (slot is null)
        {
            return;
        }

        SeekSlot(slot, seconds);
    }

    private void SeekSlot(VoiceSlot slot, float seconds)
    {
        float at = System.Math.Max(0.0f, seconds);
        if (slot.Stream is not null)
        {
            AudioPcmStream pcm = slot.Stream.Stream;
            pcm.Seek((ulong)((double)at * pcm.SampleRate));
            ScheduleFill(slot.Stream);
        }
        else if (slot.Voice.IsValid)
        {
            m_output!.Seek(slot.Voice, at);
        }
    }

    public bool IsPlaying(VoiceHandle handle)
    {
        VoiceSlot? slot = Resolve(handle);
        return (slot is not null) && (slot.State == VoiceState.Playing);
    }

    public bool IsValidHandle(VoiceHandle handle) => Resolve(handle) is not null;

    public bool GetVoiceStatus(VoiceHandle handle, out VoiceStatus outStatus)
    {
        outStatus = new VoiceStatus();
        VoiceSlot? slot = Resolve(handle);
        if (slot is null)
        {
            return false;
        }

        outStatus.Active = true;
        outStatus.Playing = slot.State == VoiceState.Playing;
        outStatus.Paused = slot.State == VoiceState.Paused;
        outStatus.Stopping = slot.State == VoiceState.Stopping;
        outStatus.Spatial = slot.Spatial;
        outStatus.Volume = slot.Volume;
        outStatus.Pitch = slot.Pitch;
        outStatus.Bus = slot.Bus;
        outStatus.BusName = slot.CustomBusName.AsMemory();
        outStatus.Priority = slot.Priority;
        outStatus.Position = slot.Position;
        outStatus.LowpassCutoffHz = slot.LowpassCutoffHz;
        outStatus.ReverbSend = slot.ReverbSend;

        outStatus.CursorSeconds = (slot.Stream is not null)
            ? slot.Stream.Stream.CursorSeconds
            : m_output!.CursorSeconds(slot.Voice);

        return true;
    }

    /// The volume at once, or eased there over `seconds` (Update advances it; a later set
    /// retargets from where it is).
    public void SetVoiceVolume(VoiceHandle handle, float volume, float seconds = 0.0f)
    {
        VoiceSlot? slot = Resolve(handle);
        if (slot is null)
        {
            return;
        }

        float target = System.Math.Max(volume, 0.0f);
        if (seconds > 0.0f)
        {
            slot.VolumeRamp.Start(slot.Volume, target, seconds);
            return;
        }

        slot.VolumeRamp = default;
        slot.Volume = target;
        m_output!.SetVolume(slot.Voice,
            target * ((slot.Clip is not null) ? slot.Clip.Gain : 1.0f));
    }

    /// The pitch, the playback rate (1.2 plays twenty percent faster and higher), at once or eased
    /// there over `seconds`.
    public void SetVoicePitch(VoiceHandle handle, float pitch, float seconds = 0.0f)
    {
        VoiceSlot? slot = Resolve(handle);
        if (slot is null)
        {
            return;
        }

        // A rate of nought would stall the voice for good.
        float target = System.Math.Max(pitch, 0.01f);
        if (seconds > 0.0f)
        {
            slot.PitchRamp.Start(slot.Pitch, target, seconds);
            return;
        }

        slot.PitchRamp = default;
        slot.Pitch = target;
        m_output!.SetPitch(slot.Voice, target);
    }

    public void SetVoicePan(VoiceHandle handle, float pan)
    {
        VoiceSlot? slot = Resolve(handle);
        if (slot is null)
        {
            return;
        }

        m_output!.SetPan(slot.Voice, pan);
    }

    public void SetVoiceLooping(VoiceHandle handle, bool loop)
    {
        VoiceSlot? slot = Resolve(handle);
        if (slot is null)
        {
            return;
        }

        slot.Looping = loop;
        if (slot.Stream is not null)
        {
            slot.Stream.Stream.SetLooping(loop);
        }
        else
        {
            m_output!.SetLooping(slot.Voice, loop);
        }
    }

    /// The per frame spatial sync. The velocity is what shifts the pitch of something moving.
    public void SetVoicePosition(VoiceHandle handle, Float3 position, Float3 velocity)
    {
        VoiceSlot? slot = Resolve(handle);
        if (slot is null)
        {
            return;
        }

        slot.Position = position;
        m_output!.SetPosition(slot.Voice, position, velocity);
    }

    /// Scales the send live. A no op on a voice played without one: the splitter only splices at
    /// the play, the graph not being rewireable under a running voice for free.
    public void SetVoiceReverbSend(VoiceHandle handle, float send)
    {
        VoiceSlot? slot = Resolve(handle);
        if ((slot is null) || !slot.SplitterNode.IsValid)
        {
            return;
        }

        slot.ReverbSend = Clamp(send, 0.0f, 1.0f);
        m_output!.SetOutputGain(slot.SplitterNode, 1, slot.ReverbSend);
    }

    /// The addressable voices now, appended to `outVoices` (what a debugger lists, or a test that
    /// did not start the voice itself looks for).
    public void ActiveVoices(List<VoiceHandle> outVoices)
    {
        ArgumentNullException.ThrowIfNull(outVoices);

        for (int i = 0; i < m_voices.Count; i++)
        {
            if (m_voices[i].State != VoiceState.Free)
            {
                outVoices.Add(m_voices[i].Handle);
            }
        }
    }
}
