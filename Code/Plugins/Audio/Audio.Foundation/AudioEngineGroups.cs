using System.Collections.Generic;

namespace Diligent.Audio;

/// Scene groups, run groups and the gains that flow down them.
public sealed unsafe partial class AudioEngine
{
    private static int BusIndex(AudioBus bus)
        => ((int)bus < AudioBusCount.Count) ? (int)bus : (int)AudioBus.Effects;

    /// The group a voice on this bus, in this scene or run, belongs to: the scene's child (under
    /// its run's child, or the bus outside a run), else the run's child, else the bus. The child
    /// groups are created LAZILY, so a scene or run that never plays on a bus never pays for one.
    private AudioNodeId GroupFor(ulong sceneGroup, ulong runGroup, AudioBus bus)
    {
        int busIndex = BusIndex(bus);

        if ((sceneGroup != 0)
            && m_sceneGroups.TryGetValue(sceneGroup, out SceneGroupData? groups))
        {
            if (!groups.Groups[busIndex].IsValid)
            {
                AudioNodeId parent = RunParentFor(groups.RunGroup, busIndex);
                if (parent.IsValid)
                {
                    groups.Groups[busIndex] = MakeGroup(parent);
                }

                // A group born into a paused scene starts halted, or it would play.
                if (groups.Groups[busIndex].IsValid && groups.Paused)
                {
                    m_output!.StopNode(groups.Groups[busIndex], 0);
                }
            }

            if (groups.Groups[busIndex].IsValid)
            {
                return groups.Groups[busIndex];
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
    private AudioNodeId RunParentFor(ulong runGroup, int busIndex)
    {
        RunGroupData? run = FindRun(runGroup);
        if (run is not null)
        {
            if (!run.Groups[busIndex].IsValid && m_busGroups[busIndex].IsValid)
            {
                run.Groups[busIndex] = MakeGroup(m_busGroups[busIndex]);
                if (run.Groups[busIndex].IsValid)
                {
                    m_output!.SetVolume(run.Groups[busIndex], RunGroupGain(run, busIndex));

                    // A group born into a paused run starts halted, or it would play.
                    if (run.Paused)
                    {
                        m_output.StopNode(run.Groups[busIndex], 0);
                    }
                }
            }

            if (run.Groups[busIndex].IsValid)
            {
                return run.Groups[busIndex];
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
            if (run.Groups[bus].IsValid)
            {
                m_output!.SetVolume(run.Groups[bus], RunGroupGain(run, bus));
            }
        }

        for (int i = 0; i < m_customBuses.Count; i++)
        {
            if (m_customBuses[i].RunChildren.TryGetValue(runGroup, out AudioNodeId child))
            {
                m_output!.SetVolume(child, RunCustomGain(run, i));
            }
        }
    }

    /// The run's child under custom bus `index`, made lazily; the bus itself outside a run.
    private AudioNodeId CustomRunChild(ulong runGroup, int index)
    {
        CustomBusData bus = m_customBuses[index];
        RunGroupData? run = FindRun(runGroup);
        if ((run is null) || !bus.Group.IsValid)
        {
            return bus.Group;
        }

        if (bus.RunChildren.TryGetValue(runGroup, out AudioNodeId found))
        {
            return found;
        }

        AudioNodeId child = MakeGroup(bus.Group);
        if (!child.IsValid)
        {
            return bus.Group;
        }

        m_output!.SetVolume(child, RunCustomGain(run, index));
        if (run.Paused)
        {
            m_output.StopNode(child, 0);
        }

        bus.RunChildren[runGroup] = child;
        return child;
    }

    /// The group a voice on custom bus `index` attaches to: its scene's child (under its run's
    /// child, or the bus outside a run), else its run's child, else the bus itself.
    private AudioNodeId CustomGroupFor(ulong sceneGroup, ulong runGroup, int index)
    {
        CustomBusData bus = m_customBuses[index];
        if (!bus.Group.IsValid)
        {
            return new AudioNodeId();
        }

        AudioNodeId runParent = CustomRunChild(runGroup, index);
        if ((sceneGroup == 0)
            || !m_sceneGroups.TryGetValue(sceneGroup, out SceneGroupData? sceneData))
        {
            return runParent;
        }

        if (bus.SceneChildren.TryGetValue(sceneGroup, out AudioNodeId found))
        {
            return found;
        }

        AudioNodeId child = MakeGroup(runParent);
        if (!child.IsValid)
        {
            return runParent;
        }

        if (sceneData.Paused)
        {
            m_output!.StopNode(child, 0);
        }

        bus.SceneChildren[sceneGroup] = child;
        return child;
    }

    /// Pauses or resumes a group with the declick a scene group's pause uses.
    private void SetGroupPaused(AudioNodeId group, bool paused)
    {
        if (paused)
        {
            m_output!.StopNode(group, FadeMilliseconds);
        }
        else
        {
            m_output!.StartNode(group, FadeMilliseconds);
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
            if (bus.RunChildren.Remove(runGroup, out AudioNodeId child))
            {
                FreeNode(child);
            }
        }

        for (int bus = 0; bus < AudioBusCount.Count; bus++)
        {
            FreeNode(run.Groups[bus]);
            run.Groups[bus] = new AudioNodeId();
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
            if (bus.SceneChildren.Remove(sceneGroup, out AudioNodeId child))
            {
                FreeNode(child);
            }
        }

        DestroyReverbNode(data.Reverb);
        DestroyReverbNode(data.SendReverb);
        for (int bus = 0; bus < AudioBusCount.Count; bus++)
        {
            FreeNode(data.Groups[bus]);
            data.Groups[bus] = new AudioNodeId();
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
            if ((data.SendReverb is not null) && m_busGroups[(int)AudioBus.Effects].IsValid)
            {
                _ = m_output!.Connect(data.SendReverb.Node, 0,
                    m_busGroups[(int)AudioBus.Effects]);
            }
        }

        return data.SendReverb;
    }
}
