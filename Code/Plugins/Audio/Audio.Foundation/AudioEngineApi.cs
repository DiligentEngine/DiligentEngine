using Diligent.Core;

using static Diligent.Core.Math;

namespace Diligent.Audio;

/// Music, scenes, runs and the listener.
public sealed unsafe partial class AudioEngine
{
    public uint ListenerCount => m_initialized ? m_output!.ListenerCount : 0;

    // ==================== music ====================

    /// Starts a track on the Music bus, cross fading the one already going.
    ///
    /// Music carries NO scene group, so it survives a scene swap; and it runs through the same
    /// graph as everything else rather than around it. Each run has its own music slot (run nought
    /// is the one outside every run), so two runs never cross fade each other's.
    public VoiceHandle PlayMusic(AudioClip? clip, float crossFadeSeconds = 1.0f,
        float volume = 1.0f, ulong runGroup = 0)
    {
        ulong fadeMs = (ulong)((Max(crossFadeSeconds, 0.0f) * 1000.0f) + 0.5f);
        RunGroupData? run = FindRun(runGroup);

        // The incumbent fades out over the SAME window the newcomer fades in.
        VoiceSlot? current = Resolve((run is not null) ? run.MusicVoice : m_musicVoice);
        if ((current is not null) && (current.State != VoiceState.Stopping))
        {
            m_output!.StopNode(current.Voice, fadeMs);
            current.State = VoiceState.Stopping;
        }

        SetMusicVoice(run, new VoiceHandle());

        AudioPlayParams parameters = new AudioPlayParams
        {
            Bus = AudioBus.Music,
            Loop = true,
            Volume = volume,

            // Replaying the same track RESTARTS it rather than merging into what is playing.
            AllowDedupe = false,
            RunGroup = (run is not null) ? runGroup : 0,
        };

        VoiceHandle handle = Play(clip, parameters);
        VoiceSlot? slot = Resolve(handle);
        if ((slot is not null) && (fadeMs > 0))
        {
            m_output!.FadeIn(slot.Voice, fadeMs);
        }

        SetMusicVoice(run, handle);
        return handle;
    }

    public void StopMusic(float fadeSeconds = 1.0f, ulong runGroup = 0)
    {
        RunGroupData? run = FindRun(runGroup);
        VoiceSlot? slot = Resolve((run is not null) ? run.MusicVoice : m_musicVoice);
        if ((slot is not null) && (slot.State != VoiceState.Stopping))
        {
            m_output!.StopNode(slot.Voice, (ulong)((Max(fadeSeconds, 0.0f) * 1000.0f) + 0.5f));
            slot.State = VoiceState.Stopping;
        }

        SetMusicVoice(run, new VoiceHandle());
    }

    /// The music voice of a run, or of the slot outside every run.
    public VoiceHandle MusicVoice(ulong runGroup = 0)
    {
        RunGroupData? run = FindRun(runGroup);
        return (run is not null) ? run.MusicVoice : m_musicVoice;
    }

    private void SetMusicVoice(RunGroupData? run, VoiceHandle handle)
    {
        if (run is not null)
        {
            run.MusicVoice = handle;
        }
        else
        {
            m_musicVoice = handle;
        }
    }

    // ==================== scenes ====================

    /// A scene's groups; a scene of a run nests under the run's groups.
    public ulong CreateSceneGroup(ulong runGroup = 0)
    {
        if (!m_initialized)
        {
            return 0;
        }

        ulong id = m_nextSceneGroupId++;
        SceneGroupData data = new SceneGroupData
        {
            RunGroup = (FindRun(runGroup) is not null) ? runGroup : 0,
        };
        m_sceneGroups[id] = data;
        return id;
    }

    /// Stops and frees every voice in the group at once, then drops the group.
    public void DestroySceneGroup(ulong sceneGroup)
    {
        if (sceneGroup != 0)
        {
            DestroySceneGroupData(sceneGroup);
        }
    }

    /// Fades the group's output and halts its voices in place; resuming fades them back.
    public void SetSceneGroupPaused(ulong sceneGroup, bool paused)
    {
        if (!m_sceneGroups.TryGetValue(sceneGroup, out SceneGroupData? data)
            || (data.Paused == paused))
        {
            return;
        }

        data.Paused = paused;
        for (int bus = 0; bus < AudioBusCount.Count; bus++)
        {
            AudioNodeId group = data.Groups[bus];
            if (!group.IsValid)
            {
                continue;
            }

            // The same fade then stop declick as a voice's: halting the group node freezes every
            // voice routed through it in place.
            SetGroupPaused(group, paused);
        }

        // Its children under the custom buses halt the same way: a voice on a named bus routes
        // through the scene's child of that bus.
        foreach (CustomBusData bus in m_customBuses)
        {
            if (bus.SceneChildren.TryGetValue(sceneGroup, out AudioNodeId child))
            {
                SetGroupPaused(child, paused);
            }
        }
    }

    public bool IsSceneGroupPaused(ulong sceneGroup)
        => m_sceneGroups.TryGetValue(sceneGroup, out SceneGroupData? data) && data.Paused;

    /// Fade stops every voice in the group; they reap as their fades land.
    public void StopSceneGroup(ulong sceneGroup)
    {
        if (sceneGroup == 0)
        {
            return;
        }

        for (int i = 0; i < m_voices.Count; i++)
        {
            if ((m_voices[i].State != VoiceState.Free)
                && (m_voices[i].SceneGroup == sceneGroup))
            {
                Stop(m_voices[i].Handle);
            }
        }
    }

    /// The scene's zone reverb, spliced on its Effects child group.
    ///
    /// A wet of nought before anything is built stays a bypass: the node is only created when there
    /// is something to hear, and once created it STAYS spliced and its parameters update live
    /// rather than being torn down and rebuilt.
    public void SetSceneReverb(ulong sceneGroup, AudioReverbParams parameters)
    {
        if (!m_sceneGroups.TryGetValue(sceneGroup, out SceneGroupData? data))
        {
            return;
        }

        if (data.Reverb is null)
        {
            if (parameters.Wet <= 0.0f)
            {
                data.ReverbWet = 0.0f;
                return;
            }

            // The splice is on the scene's own child group: group, reverb, then the bus.
            AudioNodeId group = GroupFor(sceneGroup, 0, AudioBus.Effects);
            if (!group.IsValid || (group == m_busGroups[(int)AudioBus.Effects]))
            {
                return;
            }

            data.Reverb = CreateReverbNode(parameters);
            if (data.Reverb is null)
            {
                return;
            }

            AudioNodeId effectsNode = m_busGroups[(int)AudioBus.Effects];
            _ = m_output!.Connect(data.Reverb.Node, 0, effectsNode);
            _ = m_output.Connect(group, 0, data.Reverb.Node);
        }

        data.ReverbWet = Clamp(parameters.Wet, 0.0f, 1.0f);
        AudioReverbParams applied = new AudioReverbParams
        {
            RoomSize = parameters.RoomSize,
            Damping = parameters.Damping,
            Dry = parameters.Dry,
            Wet = data.ReverbWet,
        };
        data.Reverb.State.SetParams(applied);

        // The send reverb shares the room's character but stays wet only and fully open: the send
        // level lives on each voice's own splitter.
        if (data.SendReverb is not null)
        {
            AudioReverbParams sendParams = new AudioReverbParams
            {
                RoomSize = parameters.RoomSize,
                Damping = parameters.Damping,
                Wet = 1.0f,
                Dry = 0.0f,
            };
            data.SendReverb.State.SetParams(sendParams);
        }
    }

    public float SceneReverbWet(ulong sceneGroup)
        => m_sceneGroups.TryGetValue(sceneGroup, out SceneGroupData? data) ? data.ReverbWet : 0.0f;

    // ==================== runs ====================
    //
    // Everything one running game plays (an application run: the player's, each play in editor
    // Game tab's), one level above its scenes' groups. A run has its own child group under each
    // bus, carrying the run's own bus gains (a game's volume sliders never touch the editor's or
    // another run's buses), its music slot, and stop, pause, mute and volume for the whole run.

    public ulong CreateRunGroup()
    {
        if (!m_initialized)
        {
            return 0;
        }

        ulong id = m_nextRunGroupId++;
        m_runGroups[id] = new RunGroupData();
        return id;
    }

    /// Stops and frees every voice of the run and its scene groups at once, then drops it.
    public void DestroyRunGroup(ulong runGroup)
    {
        if (runGroup != 0)
        {
            DestroyRunGroupData(runGroup);
        }
    }

    /// Fade stops every voice of the run, its scenes' and its music included.
    public void StopRunGroup(ulong runGroup, float fadeSeconds = 0.1f)
    {
        RunGroupData? run = FindRun(runGroup);
        if (run is null)
        {
            return;
        }

        ulong fadeMs = (ulong)((Max(fadeSeconds, 0.0f) * 1000.0f) + 0.5f);
        foreach (VoiceSlot slot in m_voices)
        {
            if ((slot.State == VoiceState.Free) || (slot.RunGroup != runGroup))
            {
                continue;
            }

            if (slot.State == VoiceState.Paused)
            {
                ReleaseSlot(slot); // silent already
            }
            else if (slot.State != VoiceState.Stopping)
            {
                m_output!.StopNode(slot.Voice, fadeMs);
                slot.State = VoiceState.Stopping;
            }
        }

        run.MusicVoice = new VoiceHandle();

        // A paused run's group nodes are halted, so its voices' fades would never land: the groups
        // resume (silently, since the voices are fading) so the reap can finish.
        if (run.Paused)
        {
            SetRunGroupPaused(runGroup, false);
        }
    }

    /// Halts the run in place (its voices freeze with their cursors); resuming fades it back.
    public void SetRunGroupPaused(ulong runGroup, bool paused)
    {
        RunGroupData? run = FindRun(runGroup);
        if ((run is null) || (run.Paused == paused))
        {
            return;
        }

        run.Paused = paused;

        // Halting the run's group node freezes every voice beneath it in place, its scenes'
        // included, with the same declick as a scene group's pause.
        for (int bus = 0; bus < AudioBusCount.Count; bus++)
        {
            if (run.Groups[bus].IsValid)
            {
                SetGroupPaused(run.Groups[bus], paused);
            }
        }

        // Its children under the custom buses halt the same way.
        foreach (CustomBusData bus in m_customBuses)
        {
            if (bus.RunChildren.TryGetValue(runGroup, out AudioNodeId child))
            {
                SetGroupPaused(child, paused);
            }
        }
    }

    public bool IsRunGroupPaused(ulong runGroup) => FindRun(runGroup)?.Paused ?? false;

    /// Silences the run while its voices keep advancing (an unfocused Game tab); muting and
    /// unmuting ramp over a short cross fade, advanced by Update.
    public void SetRunGroupMuted(ulong runGroup, bool muted)
    {
        RunGroupData? run = FindRun(runGroup);
        if (run is not null)
        {
            run.Muted = muted;
        }
    }

    public bool IsRunGroupMuted(ulong runGroup) => FindRun(runGroup)?.Muted ?? false;

    public void SetRunGroupVolume(ulong runGroup, float volume)
    {
        RunGroupData? run = FindRun(runGroup);
        if (run is not null)
        {
            run.Volume = Max(volume, 0.0f);
            ApplyRunGains(runGroup, run);
        }
    }

    /// The run's own gain for a bus; its Master gain scales every bus of the run.
    public void SetRunBusVolume(ulong runGroup, AudioBus bus, float volume)
    {
        RunGroupData? run = FindRun(runGroup);
        if ((run is null) || ((int)bus >= AudioBusCount.Count))
        {
            return;
        }

        run.BusGain[(int)bus] = Max(volume, 0.0f);
        ApplyRunGains(runGroup, run);
    }

    /// One when the run is unknown.
    public float RunBusVolume(ulong runGroup, AudioBus bus)
    {
        RunGroupData? run = FindRun(runGroup);
        return ((run is null) || ((int)bus >= AudioBusCount.Count))
            ? 1.0f
            : run.BusGain[(int)bus];
    }

    public void SetRunBusMuted(ulong runGroup, AudioBus bus, bool muted)
    {
        RunGroupData? run = FindRun(runGroup);
        if ((run is null) || ((int)bus >= AudioBusCount.Count))
        {
            return;
        }

        run.BusMuted[(int)bus] = muted;
        ApplyRunGains(runGroup, run);
    }

    public bool RunBusMuted(ulong runGroup, AudioBus bus)
    {
        RunGroupData? run = FindRun(runGroup);
        return (run is not null) && ((int)bus < AudioBusCount.Count) && run.BusMuted[(int)bus];
    }

    /// The run's own gain for a layout's custom bus, by name: kept across a layout rebuild, and
    /// folded into the run's gains for the bus's descendants.
    public void SetRunNamedBusVolume(ulong runGroup, string name, float volume)
    {
        RunGroupData? run = FindRun(runGroup);
        if (run is not null)
        {
            run.EnsureNamed(name).Gain = Max(volume, 0.0f);
            ApplyRunGains(runGroup, run);
        }
    }

    public float RunNamedBusVolume(ulong runGroup, string name)
        => FindRun(runGroup)?.FindNamed(name)?.Gain ?? 1.0f;

    public void SetRunNamedBusMuted(ulong runGroup, string name, bool muted)
    {
        RunGroupData? run = FindRun(runGroup);
        if (run is not null)
        {
            run.EnsureNamed(name).Muted = muted;
            ApplyRunGains(runGroup, run);
        }
    }

    public bool RunNamedBusMuted(ulong runGroup, string name)
        => FindRun(runGroup)?.FindNamed(name)?.Muted ?? false;

    // ==================== the listener ====================

    public void SetListenerTransform(Float3 position, Float3 forward, Float3 up, Float3 velocity)
        => SetListenerTransformIndexed(0, position, forward, up, velocity);

    /// Moves one listener, for split screen. A spatial voice attenuates and pans against the
    /// CLOSEST enabled listener.
    public void SetListenerTransformIndexed(uint index, Float3 position, Float3 forward,
        Float3 up, Float3 velocity)
    {
        if (!m_initialized || (index >= m_output!.ListenerCount))
        {
            return;
        }

        // The steal heuristic and the distance filter both track listener nought.
        if (index == 0)
        {
            m_listenerPosition = position;
        }

        m_output.SetListener(index, position, forward, up, velocity);
    }

    public void SetListenerEnabled(uint index, bool enabled)
    {
        if (!m_initialized || (index >= m_output!.ListenerCount))
        {
            return;
        }

        m_output.SetListenerEnabled(index, enabled);
    }
}
