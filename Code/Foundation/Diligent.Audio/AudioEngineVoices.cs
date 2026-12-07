using System;
using System.Collections.Generic;
using Diligent.Core;
using MiniAudio;

using static Diligent.Core.Math;
using static MiniAudio.MiniAudioNative;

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

        bool wantMonoDownmix = parameters.Spatial && (clip.Channels > 1) && !clip.Stream;
        if (parameters.Spatial && (clip.Channels > 1))
        {
            WarnAboutSpatialMultichannel(clip);
        }

        // The name the resource manager knows the payload by, which is the clip's own instance id
        // under a prefix saying which form of it this is.
        string name;
        if (clip.Stream)
        {
            m_streamClips[clipKey] = clip;
            name = StreamName(clipKey);
        }
        else
        {
            RegisteredClip? registered = EnsureRegistered(clip, wantMonoDownmix);
            if (registered is null)
            {
                return new VoiceHandle();
            }

            bool useMonoVariant = wantMonoDownmix && registered.MonoRegistered;
            name = (useMonoVariant ? "dclipm:" : "dclip:") + clipKey.ToString("X",
                System.Globalization.CultureInfo.InvariantCulture);
        }

        int slotIndex = AcquireSlot(clip.Stream, parameters.Priority);
        if (slotIndex < 0)
        {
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
        mab_sound_group* group = GroupFor(parameters.SceneGroup, runGroup, parameters.Bus);
        int customBusIndex = -1;
        string busName = parameters.BusName.IsEmpty ? string.Empty
            : new string(parameters.BusName.Span);
        if (busName.Length > 0)
        {
            customBusIndex = FindCustomBus(busName);
            if ((customBusIndex >= 0) && (m_customBuses[customBusIndex].Group is not null))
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

        uint flags = clip.Stream ? MAB_SOUND_FLAG_STREAM : 0;
        byte[] nameZ = NullTerminated(name);
        fixed (byte* namePtr = nameZ)
        {
            slot.Sound = mab_sound_create_from_file(m_engine, namePtr, flags, group);
        }

        if (slot.Sound is null)
        {
            Console.Error.WriteLine("Audio: a voice failed to start for a clip");
            return new VoiceHandle();
        }

        slot.State = parameters.StartPaused ? VoiceState.Paused : VoiceState.Playing;
        slot.Priority = parameters.Priority;
        slot.Started = ++m_playSerial;
        slot.Spatial = parameters.Spatial;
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

        SpliceDistanceLowpass(slot, parameters, group);
        SpliceReverbSend(slot, parameters, group);
        ApplyVoiceParams(slot, parameters, clip);
        if (parameters.StartSeconds > 0.0f)
        {
            _ = ma_sound_seek_to_second(slot.Sound, parameters.StartSeconds);
        }

        // A paused scene's or run's group is halted, so a voice started under it stays frozen until
        // it resumes, on a custom bus as on a fixed one.
        if (!parameters.StartPaused)
        {
            _ = mab_sound_start(slot.Sound);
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
    /// sources at that point, which images as nothing in particular. An in memory clip is
    /// downmixed for real; a streamed one plays as it is, since decoding it twice to fix an import
    /// is worse than the imaging.
    private void WarnAboutSpatialMultichannel(AudioClip clip)
    {
        if (clip.Stream)
        {
            if (!m_warnedStreamStereoSpatial)
            {
                m_warnedStreamStereoSpatial = true;
                Console.Error.WriteLine("Audio: a STREAMED multi channel clip is being "
                    + "spatialised; reimport it forced to mono for correct imaging; further such "
                    + "warnings are suppressed");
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

    /// Splices the distance filter between the sound and its group. It is wholly per voice; a floor
    /// of nought puts no node in the chain at all.
    private void SpliceDistanceLowpass(VoiceSlot slot, AudioPlayParams parameters,
        mab_sound_group* group)
    {
        if (!parameters.Spatial || (parameters.DistanceLowpassHz <= 0.0f) || (group is null))
        {
            return;
        }

        mab_node* node = mab_lpf_node_create(m_engine, OpenCutoffHz, LowpassOrder);
        if (node is null)
        {
            return;
        }

        mab_node* groupNode = mab_sound_group_get_node(group);
        if ((mab_node_attach_output_bus(node, 0, groupNode, 0) == 0)
            && (mab_node_attach_output_bus(mab_sound_get_node(slot.Sound), 0, node, 0) == 0))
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
            mab_lpf_node_destroy(node);
        }
    }

    /// Splices the send: a splitter at the end of the chain whose first output is the dry path and
    /// whose second feeds the scene's send reverb in PARALLEL.
    private void SpliceReverbSend(VoiceSlot slot, AudioPlayParams parameters,
        mab_sound_group* group)
    {
        if ((parameters.ReverbSend <= 0.0f) || (parameters.SceneGroup == 0) || (group is null))
        {
            return;
        }

        ReverbNode? sendReverb = EnsureSceneSendReverb(parameters.SceneGroup);
        if (sendReverb is null)
        {
            return;
        }

        float send = Clamp(parameters.ReverbSend, 0.0f, 1.0f);
        mab_node* splitter = mab_splitter_node_create(m_engine);
        if (splitter is null)
        {
            return;
        }

        // The chain's current end feeds the splitter, and the splitter feeds both paths.
        mab_node* tail = (slot.LowpassNode is not null)
            ? slot.LowpassNode
            : mab_sound_get_node(slot.Sound);
        mab_node* groupNode = mab_sound_group_get_node(group);

        if ((mab_node_attach_output_bus(splitter, 0, groupNode, 0) == 0)
            && (mab_node_attach_output_bus(splitter, 1, sendReverb.Node, 0) == 0)
            && (mab_node_attach_output_bus(tail, 0, splitter, 0) == 0))
        {
            _ = mab_node_set_output_bus_volume(splitter, 1, send);
            slot.SplitterNode = splitter;
            slot.ReverbSend = send;
        }
        else
        {
            mab_splitter_node_destroy(splitter);
        }
    }

    private static void ApplyVoiceParams(VoiceSlot slot, AudioPlayParams parameters,
        AudioClip clip)
    {
        mab_sound_set_volume(slot.Sound, parameters.Volume * clip.Gain);
        mab_sound_set_pitch(slot.Sound, parameters.Pitch);
        mab_sound_set_looping(slot.Sound, (byte)(slot.Looping ? 1 : 0));

        if (slot.Looping && ((clip.LoopStartFrame > 0) || (clip.LoopEndFrame > 0)))
        {
            ulong loopEnd = (clip.LoopEndFrame > 0) ? clip.LoopEndFrame : clip.FrameCount;
            _ = mab_sound_set_loop_point_frames(slot.Sound, clip.LoopStartFrame, loopEnd);
        }

        if (parameters.Spatial)
        {
            mab_sound_set_spatialization_enabled(slot.Sound, 1);
            mab_sound_set_positioning_absolute(slot.Sound);
            mab_sound_set_position(slot.Sound, parameters.Position.X, parameters.Position.Y,
                parameters.Position.Z);
            mab_sound_set_velocity(slot.Sound, parameters.Velocity.X, parameters.Velocity.Y,
                parameters.Velocity.Z);
            mab_sound_set_attenuation_model(slot.Sound, (uint)parameters.AttenuationModel);
            mab_sound_set_min_distance(slot.Sound, parameters.MinDistance);
            mab_sound_set_max_distance(slot.Sound, parameters.MaxDistance);
            mab_sound_set_rolloff(slot.Sound, parameters.Rolloff);
            mab_sound_set_doppler_factor(slot.Sound, parameters.DopplerFactor);
            if ((parameters.ConeInnerAngleDegrees < 360.0f)
                || (parameters.ConeOuterAngleDegrees < 360.0f))
            {
                mab_sound_set_cone(slot.Sound,
                    parameters.ConeInnerAngleDegrees * DegreesToRadians,
                    parameters.ConeOuterAngleDegrees * DegreesToRadians,
                    parameters.ConeOuterGain);
            }
        }
        else
        {
            mab_sound_set_spatialization_enabled(slot.Sound, 0);
            mab_sound_set_pan(slot.Sound, parameters.Pan);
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
            _ = mab_sound_stop_with_fade_ms(slot.Sound, fade);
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

            _ = mab_sound_stop_with_fade_ms(slot.Sound, FadeMilliseconds);
            slot.State = VoiceState.Paused;
            return;
        }

        if (slot.State != VoiceState.Paused)
        {
            return;
        }

        // The scheduled stop is cleared first, or starting again would run straight back into the
        // fade that was already in flight.
        mab_sound_reset_stop_time_and_fade(slot.Sound);
        mab_sound_set_fade_in_ms(slot.Sound, 0.0f, 1.0f, FadeMilliseconds);
        _ = mab_sound_start(slot.Sound);
        slot.State = VoiceState.Playing;
    }

    /// Moves the voice's cursor to `seconds` into its clip (a sequence keeping a sound on its
    /// playhead). A streamed clip may land at the nearest block its codec can seek to.
    public void SeekVoice(VoiceHandle handle, float seconds)
    {
        VoiceSlot? slot = Resolve(handle);
        if (slot is null)
        {
            return;
        }

        _ = ma_sound_seek_to_second(slot.Sound, System.Math.Max(0.0f, seconds));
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

        float cursor = 0.0f;
        if (mab_sound_get_cursor_seconds(slot.Sound, &cursor) == 0)
        {
            outStatus.CursorSeconds = cursor;
        }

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
        mab_sound_set_volume(slot.Sound,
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
        mab_sound_set_pitch(slot.Sound, target);
    }

    public void SetVoicePan(VoiceHandle handle, float pan)
    {
        VoiceSlot? slot = Resolve(handle);
        if (slot is null)
        {
            return;
        }

        mab_sound_set_pan(slot.Sound, pan);
    }

    public void SetVoiceLooping(VoiceHandle handle, bool loop)
    {
        VoiceSlot? slot = Resolve(handle);
        if (slot is null)
        {
            return;
        }

        slot.Looping = loop;
        mab_sound_set_looping(slot.Sound, (byte)(loop ? 1 : 0));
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
        mab_sound_set_position(slot.Sound, position.X, position.Y, position.Z);
        mab_sound_set_velocity(slot.Sound, velocity.X, velocity.Y, velocity.Z);
    }

    /// Scales the send live. A no op on a voice played without one: the splitter only splices at
    /// the play, the graph not being rewireable under a running voice for free.
    public void SetVoiceReverbSend(VoiceHandle handle, float send)
    {
        VoiceSlot? slot = Resolve(handle);
        if ((slot is null) || (slot.SplitterNode is null))
        {
            return;
        }

        slot.ReverbSend = Clamp(send, 0.0f, 1.0f);
        _ = mab_node_set_output_bus_volume(slot.SplitterNode, 1, slot.ReverbSend);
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

    /// A UTF-8, NUL terminated copy, which is what the backend's name taking entry points want.
    private static byte[] NullTerminated(string text)
    {
        byte[] bytes = new byte[System.Text.Encoding.UTF8.GetByteCount(text) + 1];
        _ = System.Text.Encoding.UTF8.GetBytes(text, bytes);
        return bytes;
    }
}
