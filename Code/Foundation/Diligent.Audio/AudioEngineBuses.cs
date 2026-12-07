using System;
using System.Collections.Generic;
using MiniAudio;

using static MiniAudio.MiniAudioNative;

namespace Diligent.Audio;

/// The buses: the fixed four, the named ones, and applying a whole layout.
public sealed unsafe partial class AudioEngine
{
    public float MasterVolume => m_masterVolume;

    public uint NamedBusCount => (uint)m_customBuses.Count;

    /// The engine's own output gain, above every bus.
    ///
    /// It is the editor's knob for auditioning at a comfortable level; a game reaches for the bus
    /// volumes instead.
    public void SetMasterVolume(float volume)
    {
        m_masterVolume = (volume < 0.0f) ? 0.0f : volume;
        if (m_initialized)
        {
            mab_engine_set_volume(m_engine, m_masterVolume);
        }
    }

    public void SetBusVolume(AudioBus bus, float volume)
    {
        int index = (int)bus;
        if (index >= AudioBusCount.Count)
        {
            return;
        }

        m_busVolume[index] = (volume < 0.0f) ? 0.0f : volume;

        // A muted bus keeps its volume as the level it will come back to.
        if ((m_busGroups[index] is not null) && !m_busMuted[index])
        {
            mab_sound_group_set_volume(m_busGroups[index], m_busVolume[index]);
        }
    }

    public float BusVolume(AudioBus bus)
    {
        int index = (int)bus;
        return (index < AudioBusCount.Count) ? m_busVolume[index] : 0.0f;
    }

    public void SetBusMuted(AudioBus bus, bool muted)
    {
        int index = (int)bus;
        if (index >= AudioBusCount.Count)
        {
            return;
        }

        m_busMuted[index] = muted;
        if (m_busGroups[index] is not null)
        {
            mab_sound_group_set_volume(m_busGroups[index], muted ? 0.0f : m_busVolume[index]);
        }
    }

    public bool BusMuted(AudioBus bus)
    {
        int index = (int)bus;
        return (index < AudioBusCount.Count) && m_busMuted[index];
    }

    /// Applies a whole layout: the fixed buses' tuning and chains, then the named ones.
    public void ApplyBusLayout(AudioBusLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);

        if (!m_initialized)
        {
            return;
        }

        for (int bus = 0; bus < AudioBusCount.Count; bus++)
        {
            AudioBusSettings settings = layout.Buses[bus];
            SetBusVolume((AudioBus)bus, settings.Volume);
            SetBusMuted((AudioBus)bus, settings.Muted);
            BuildBusEffects(bus, settings.Effects);
        }

        RebuildCustomBuses(layout.CustomBuses);
    }

    /// The live effect count on a fixed bus, which is what a test and a diagnostic read.
    public uint BusEffectCount(AudioBus bus)
    {
        int index = (int)bus;
        return (index < AudioBusCount.Count) ? (uint)m_busEffects[index].Count : 0;
    }

    // ==================== named buses ====================

    public bool HasNamedBus(string name) => FindCustomBus(name) >= 0;

    public void SetNamedBusVolume(string name, float volume)
    {
        int index = FindCustomBus(name);
        if (index < 0)
        {
            return;
        }

        CustomBusData bus = m_customBuses[index];
        bus.Volume = (volume < 0.0f) ? 0.0f : volume;
        if ((bus.Group is not null) && !bus.Muted)
        {
            mab_sound_group_set_volume(bus.Group, bus.Volume);
        }
    }

    /// Nought when the name is not one of ours, which is also a silent bus's answer: the caller
    /// that must tell them apart asks whether the bus exists.
    public float NamedBusVolume(string name)
    {
        int index = FindCustomBus(name);
        return (index >= 0) ? m_customBuses[index].Volume : 0.0f;
    }

    public void SetNamedBusMuted(string name, bool muted)
    {
        int index = FindCustomBus(name);
        if (index < 0)
        {
            return;
        }

        CustomBusData bus = m_customBuses[index];
        bus.Muted = muted;
        if (bus.Group is not null)
        {
            mab_sound_group_set_volume(bus.Group, muted ? 0.0f : bus.Volume);
        }
    }

    public bool NamedBusMuted(string name)
    {
        int index = FindCustomBus(name);
        return (index >= 0) && m_customBuses[index].Muted;
    }

    public uint NamedBusEffectCount(string name)
    {
        int index = FindCustomBus(name);
        return (index >= 0) ? (uint)m_customBuses[index].Effects.Count : 0;
    }

    // ==================== named custom buses ====================

    private int FindCustomBus(string name)
    {
        for (int i = 0; i < m_customBuses.Count; i++)
        {
            if (m_customBuses[i].Name == name)
            {
                return i;
            }
        }

        return -1;
    }

    private mab_node* CustomBusParentNode(CustomBusData bus)
    {
        if ((bus.ParentCustom >= 0) && (bus.ParentCustom < m_customBuses.Count)
            && (m_customBuses[bus.ParentCustom].Group is not null))
        {
            return mab_sound_group_get_node(m_customBuses[bus.ParentCustom].Group);
        }

        int fixedIndex = (int)bus.FixedParent;
        return (m_busGroups[fixedIndex] is not null)
            ? mab_sound_group_get_node(m_busGroups[fixedIndex])
            : BusParentNode((int)AudioBus.Master);
    }

    /// A removed bus hands its live voices back to their fixed fallback: a voice SURVIVES a layout
    /// rebuild, and only its routing changes.
    private void DetachVoicesFromCustomBus(CustomBusData bus)
    {
        foreach (VoiceSlot slot in m_voices)
        {
            if ((slot.State == VoiceState.Free) || (slot.CustomBusName != bus.Name))
            {
                continue;
            }

            mab_sound_group* fallback = GroupFor(slot.SceneGroup, slot.RunGroup, slot.Bus);
            if (fallback is not null)
            {
                _ = mab_node_attach_output_bus(VoiceOutputNode(slot), 0,
                    mab_sound_group_get_node(fallback), 0);
            }

            slot.CustomBusName = string.Empty;
        }
    }

    private void DestroyCustomBus(CustomBusData bus)
    {
        DetachVoicesFromCustomBus(bus);

        // The scenes' children first, which may hang under the runs', then the runs'.
        foreach (nint child in bus.SceneChildren.Values)
        {
            mab_sound_group_destroy((mab_sound_group*)child);
        }

        bus.SceneChildren.Clear();
        foreach (nint child in bus.RunChildren.Values)
        {
            mab_sound_group_destroy((mab_sound_group*)child);
        }

        bus.RunChildren.Clear();
        ClearEffectChain(bus.Effects);
        if (bus.Group is not null)
        {
            mab_sound_group_destroy(bus.Group);
            bus.Group = null;
        }
    }

    /// Reconciles the live set with the layout BY NAME: a kept bus updates in place and its voices
    /// keep playing, a removed one falls its voices back, a new one splices in.
    ///
    /// A parent cycle is defused to Master. The cooker rejects one, so this is the runtime's
    /// backstop rather than its first line.
    private void RebuildCustomBuses(List<AudioNamedBus> desired)
    {
        // The filter: named, and the first occurrence of a name wins.
        List<AudioNamedBus> wanted = [];
        foreach (AudioNamedBus named in desired)
        {
            if (named.Name.Length == 0)
            {
                continue;
            }

            bool duplicate = false;
            foreach (AudioNamedBus seen in wanted)
            {
                if (seen.Name == named.Name)
                {
                    duplicate = true;
                    break;
                }
            }

            if (duplicate)
            {
                Console.Error.WriteLine($"Audio: the bus layout names the custom bus "
                    + $"'{named.Name}' twice, so the repeat is ignored");
                continue;
            }

            if (AudioBusNames.TryParse(named.Name, out _))
            {
                Console.Error.WriteLine($"Audio: the custom bus '{named.Name}' shadows a fixed "
                    + "bus, so it is ignored");
                continue;
            }

            wanted.Add(named);
        }

        // The buses the layout no longer names.
        for (int i = m_customBuses.Count - 1; i >= 0; i--)
        {
            bool keep = false;
            foreach (AudioNamedBus named in wanted)
            {
                if (named.Name == m_customBuses[i].Name)
                {
                    keep = true;
                    break;
                }
            }

            if (!keep)
            {
                DestroyCustomBus(m_customBuses[i]);
                m_customBuses.RemoveAt(i);
            }
        }

        // The missing groups, parented to Master and re-parented below.
        foreach (AudioNamedBus named in wanted)
        {
            if (FindCustomBus(named.Name) >= 0)
            {
                continue;
            }

            CustomBusData bus = new CustomBusData
            {
                Name = named.Name,
                Group = mab_sound_group_create(m_engine, 0,
                    mab_sound_group_get_node(m_busGroups[(int)AudioBus.Master])),
            };
            m_customBuses.Add(bus);
        }

        // The parents: a fixed bus name, another custom bus's name, or nothing, which is Master.
        foreach (AudioNamedBus named in wanted)
        {
            int index = FindCustomBus(named.Name);
            if (index < 0)
            {
                continue;
            }

            CustomBusData bus = m_customBuses[index];
            bus.FixedParent = AudioBus.Master;
            bus.ParentCustom = -1;
            if (named.Parent.Length == 0)
            {
                continue;
            }

            if (AudioBusNames.TryParse(named.Parent, out AudioBus fixedBus))
            {
                bus.FixedParent = fixedBus;
            }
            else
            {
                int parent = FindCustomBus(named.Parent);
                if ((parent >= 0) && (parent != index))
                {
                    bus.ParentCustom = parent;
                }
                else
                {
                    Console.Error.WriteLine($"Audio: the custom bus '{named.Name}' names the "
                        + $"unknown parent '{named.Parent}', so it is parented to Master");
                }
            }
        }

        // The cycles, each broken at the first member that sees itself.
        for (int i = 0; i < m_customBuses.Count; i++)
        {
            int cursor = m_customBuses[i].ParentCustom;
            int steps = 0;
            while ((cursor >= 0) && (steps <= m_customBuses.Count))
            {
                if (cursor == i)
                {
                    Console.Error.WriteLine($"Audio: the custom bus '{m_customBuses[i].Name}' is "
                        + "part of a parent CYCLE, so it is parented to Master");
                    m_customBuses[i].ParentCustom = -1;
                    m_customBuses[i].FixedParent = AudioBus.Master;
                    break;
                }

                cursor = m_customBuses[cursor].ParentCustom;
                steps++;
            }
        }

        // The settings, and each bus's chain into its parent.
        foreach (AudioNamedBus named in wanted)
        {
            int index = FindCustomBus(named.Name);
            if (index < 0)
            {
                continue;
            }

            CustomBusData bus = m_customBuses[index];
            bus.Volume = (named.Settings.Volume < 0.0f) ? 0.0f : named.Settings.Volume;
            bus.Muted = named.Settings.Muted;
            if (bus.Group is null)
            {
                continue;
            }

            mab_sound_group_set_volume(bus.Group, bus.Muted ? 0.0f : bus.Volume);
            mab_node* groupNode = mab_sound_group_get_node(bus.Group);
            _ = mab_node_attach_output_bus(groupNode, 0, CustomBusParentNode(bus), 0);
            ClearEffectChain(bus.Effects);
            BuildEffectChain(groupNode, bus.Effects, CustomBusParentNode(bus),
                named.Settings.Effects);
        }

        // A re-parented bus changes each run's gain down its chain: they are applied again.
        foreach (KeyValuePair<ulong, RunGroupData> entry in m_runGroups)
        {
            ApplyRunGains(entry.Key, entry.Value);
        }
    }
}
