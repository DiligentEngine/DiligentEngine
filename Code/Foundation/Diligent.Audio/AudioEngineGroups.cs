using System.Collections.Generic;
using MiniAudio;

using static MiniAudio.MiniAudioNative;

namespace Diligent.Audio;

/// Scene groups, run groups and the gains that flow down them.
public sealed unsafe partial class AudioEngine
{
    private static int BusIndex(AudioBus bus)
        => ((int)bus < AudioBusCount.Count) ? (int)bus : (int)AudioBus.Effects;

    /// The group a voice on this bus, in this scene or run, belongs to: the scene's child (under
    /// its run's child, or the bus outside a run), else the run's child, else the bus. The child
    /// groups are created LAZILY, so a scene or run that never plays on a bus never pays for one.
    private mab_sound_group* GroupFor(ulong sceneGroup, ulong runGroup, AudioBus bus)
    {
        int busIndex = BusIndex(bus);

        if ((sceneGroup != 0)
            && m_sceneGroups.TryGetValue(sceneGroup, out SceneGroupData? groups))
        {
            if (groups.Groups[busIndex] == 0)
            {
                mab_sound_group* parent = RunParentFor(groups.RunGroup, busIndex);
                if (parent is not null)
                {
                    groups.Groups[busIndex] = (nint)mab_sound_group_create(m_engine, 0,
                        mab_sound_group_get_node(parent));
                }

                // A group born into a paused scene starts halted, or it would play.
                if ((groups.Groups[busIndex] != 0) && groups.Paused)
                {
                    _ = mab_sound_group_stop((mab_sound_group*)groups.Groups[busIndex]);
                }
            }

            if (groups.Groups[busIndex] != 0)
            {
                return (mab_sound_group*)groups.Groups[busIndex];
            }
        }

        return RunParentFor(runGroup, busIndex);
    }

    // ==================== run groups ====================

    /// A run's effective gain on one of its bus groups: the run's gain for that bus times its
    /// Master gain (once, not twice, on the Master group itself), its volume and its mute ramp.
    private static float RunGroupGain(RunGroupData run, int busIndex)
    {
        int master = (int)AudioBus.Master;
        float masterGain = run.BusMuted[master] ? 0.0f : run.BusGain[master];
        if (busIndex == master)
        {
            return masterGain * run.Volume * run.MuteFactor;
        }

        float busGain = run.BusMuted[busIndex] ? 0.0f : run.BusGain[busIndex];
        return busGain * masterGain * run.Volume * run.MuteFactor;
    }

    /// The run wide part of every gain the run carries: its Master gain, volume and mute ramp.
    private static float RunVoiceGain(RunGroupData run)
    {
        int master = (int)AudioBus.Master;
        return (run.BusMuted[master] ? 0.0f : run.BusGain[master]) * run.Volume * run.MuteFactor;
    }

    private RunGroupData? FindRun(ulong runGroup)
    {
        if (runGroup == 0)
        {
            return null;
        }

        return m_runGroups.TryGetValue(runGroup, out RunGroupData? run) ? run : null;
    }

    /// The run's child group under a bus, made lazily, or the bus itself outside a run.
    private mab_sound_group* RunParentFor(ulong runGroup, int busIndex)
    {
        RunGroupData? run = FindRun(runGroup);
        if (run is not null)
        {
            if ((run.Groups[busIndex] == 0) && (m_busGroups[busIndex] is not null))
            {
                run.Groups[busIndex] = (nint)mab_sound_group_create(m_engine, 0,
                    mab_sound_group_get_node(m_busGroups[busIndex]));
                if (run.Groups[busIndex] != 0)
                {
                    mab_sound_group_set_volume((mab_sound_group*)run.Groups[busIndex],
                        RunGroupGain(run, busIndex));

                    // A group born into a paused run starts halted, or it would play.
                    if (run.Paused)
                    {
                        _ = mab_sound_group_stop((mab_sound_group*)run.Groups[busIndex]);
                    }
                }
            }

            if (run.Groups[busIndex] != 0)
            {
                return (mab_sound_group*)run.Groups[busIndex];
            }
        }

        return m_busGroups[busIndex];
    }

    /// A run's gain on its child under custom bus `index`: its own gains down the bus's chain
    /// (each custom ancestor's by name, then the fixed bus the chain roots in) under its Master
    /// gain, volume and mute ramp, which is what its children under the fixed buses carry.
    private float RunCustomGain(RunGroupData run, int index)
    {
        float gain = 1.0f;
        AudioBus root = AudioBus.Master;
        int cursor = index;
        int steps = 0;
        while ((cursor >= 0) && (cursor < m_customBuses.Count) && (steps++ <= m_customBuses.Count))
        {
            CustomBusData bus = m_customBuses[cursor];
            RunGroupData.NamedGain? named = run.FindNamed(bus.Name);
            if (named is not null)
            {
                gain *= named.Muted ? 0.0f : named.Gain;
            }

            root = bus.FixedParent;
            cursor = bus.ParentCustom;
        }

        if (root != AudioBus.Master)
        {
            gain *= run.BusMuted[(int)root] ? 0.0f : run.BusGain[(int)root];
        }

        return gain * RunVoiceGain(run);
    }

    private void ApplyRunGains(ulong runGroup, RunGroupData run)
    {
        for (int bus = 0; bus < AudioBusCount.Count; bus++)
        {
            if (run.Groups[bus] != 0)
            {
                mab_sound_group_set_volume((mab_sound_group*)run.Groups[bus],
                    RunGroupGain(run, bus));
            }
        }

        for (int i = 0; i < m_customBuses.Count; i++)
        {
            if (m_customBuses[i].RunChildren.TryGetValue(runGroup, out nint child))
            {
                mab_sound_group_set_volume((mab_sound_group*)child, RunCustomGain(run, i));
            }
        }
    }

    /// The run's child under custom bus `index`, made lazily; the bus itself outside a run.
    private mab_sound_group* CustomRunChild(ulong runGroup, int index)
    {
        CustomBusData bus = m_customBuses[index];
        RunGroupData? run = FindRun(runGroup);
        if ((run is null) || (bus.Group is null))
        {
            return bus.Group;
        }

        if (bus.RunChildren.TryGetValue(runGroup, out nint found))
        {
            return (mab_sound_group*)found;
        }

        mab_sound_group* child = mab_sound_group_create(m_engine, 0,
            mab_sound_group_get_node(bus.Group));
        if (child is null)
        {
            return bus.Group;
        }

        mab_sound_group_set_volume(child, RunCustomGain(run, index));
        if (run.Paused)
        {
            _ = mab_sound_group_stop(child);
        }

        bus.RunChildren[runGroup] = (nint)child;
        return child;
    }

    /// The group a voice on custom bus `index` attaches to: its scene's child (under its run's
    /// child, or the bus outside a run), else its run's child, else the bus itself.
    private mab_sound_group* CustomGroupFor(ulong sceneGroup, ulong runGroup, int index)
    {
        CustomBusData bus = m_customBuses[index];
        if (bus.Group is null)
        {
            return null;
        }

        mab_sound_group* runParent = CustomRunChild(runGroup, index);
        if ((sceneGroup == 0)
            || !m_sceneGroups.TryGetValue(sceneGroup, out SceneGroupData? sceneData))
        {
            return runParent;
        }

        if (bus.SceneChildren.TryGetValue(sceneGroup, out nint found))
        {
            return (mab_sound_group*)found;
        }

        mab_sound_group* child = mab_sound_group_create(m_engine, 0,
            mab_sound_group_get_node(runParent));
        if (child is null)
        {
            return runParent;
        }

        if (sceneData.Paused)
        {
            _ = mab_sound_group_stop(child);
        }

        bus.SceneChildren[sceneGroup] = (nint)child;
        return child;
    }

    /// Pauses or resumes a group with the declick a scene group's pause uses.
    private void SetGroupPaused(mab_sound_group* group, bool paused)
    {
        if (paused)
        {
            _ = mab_sound_group_stop_with_fade_ms(group, FadeMilliseconds);
        }
        else
        {
            mab_sound_group_reset_stop_time_and_fade(group);
            mab_sound_group_set_fade_in_ms(group, 0.0f, 1.0f, FadeMilliseconds);
            _ = mab_sound_group_start(group);
        }
    }

    private void DestroyRunGroupData(ulong runGroup)
    {
        if (!m_runGroups.TryGetValue(runGroup, out RunGroupData? run))
        {
            return;
        }

        // Its scenes' groups first: they are children of the run's.
        List<ulong> scenes = [];
        foreach (KeyValuePair<ulong, SceneGroupData> entry in m_sceneGroups)
        {
            if (entry.Value.RunGroup == runGroup)
            {
                scenes.Add(entry.Key);
            }
        }

        foreach (ulong id in scenes)
        {
            DestroySceneGroupData(id);
        }

        foreach (VoiceSlot slot in m_voices)
        {
            if ((slot.State != VoiceState.Free) && (slot.RunGroup == runGroup))
            {
                ReleaseSlot(slot);
            }
        }

        foreach (CustomBusData bus in m_customBuses)
        {
            if (bus.RunChildren.Remove(runGroup, out nint child))
            {
                mab_sound_group_destroy((mab_sound_group*)child);
            }
        }

        for (int bus = 0; bus < AudioBusCount.Count; bus++)
        {
            if (run.Groups[bus] != 0)
            {
                mab_sound_group_destroy((mab_sound_group*)run.Groups[bus]);
                run.Groups[bus] = 0;
            }
        }

        _ = m_runGroups.Remove(runGroup);
    }

    private void DestroySceneGroupData(ulong sceneGroup)
    {
        if (!m_sceneGroups.TryGetValue(sceneGroup, out SceneGroupData? data))
        {
            return;
        }

        foreach (VoiceSlot slot in m_voices)
        {
            if ((slot.State != VoiceState.Free) && (slot.SceneGroup == sceneGroup))
            {
                ReleaseSlot(slot);
            }
        }

        foreach (CustomBusData bus in m_customBuses)
        {
            if (bus.SceneChildren.Remove(sceneGroup, out nint child))
            {
                mab_sound_group_destroy((mab_sound_group*)child);
            }
        }

        DestroyReverbNode(data.Reverb);
        DestroyReverbNode(data.SendReverb);
        for (int bus = 0; bus < AudioBusCount.Count; bus++)
        {
            if (data.Groups[bus] != 0)
            {
                mab_sound_group_destroy((mab_sound_group*)data.Groups[bus]);
                data.Groups[bus] = 0;
            }
        }

        _ = m_sceneGroups.Remove(sceneGroup);
    }

    /// The scene's send target, created on first use: a WET ONLY reverb straight into the Effects
    /// bus, fed by the voices' own splitters.
    private ReverbNode? EnsureSceneSendReverb(ulong sceneGroup)
    {
        if (!m_sceneGroups.TryGetValue(sceneGroup, out SceneGroupData? data))
        {
            return null;
        }

        if (data.SendReverb is null)
        {
            // A full tail, because the SEND level is the voice's own knob; and no dry at all,
            // because the dry path already reaches the bus.
            AudioReverbParams parameters = new AudioReverbParams { Wet = 1.0f, Dry = 0.0f };
            data.SendReverb = CreateReverbNode(parameters);
            if ((data.SendReverb is not null)
                && (m_busGroups[(int)AudioBus.Effects] is not null))
            {
                _ = mab_node_attach_output_bus(data.SendReverb.Node, 0,
                    mab_sound_group_get_node(m_busGroups[(int)AudioBus.Effects]), 0);
            }
        }

        return data.SendReverb;
    }
}
