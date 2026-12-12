using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Audio.Pipeline;

namespace Diligent.Editor.Audio;

// The rules a bus layout's page edits by, apart from the page: the four fixed buses (Master, and
// Effects, Music and UI under it), a custom bus a named slot under a fixed bus or another custom
// one, the tree they make, and the edits that keep it one: a bus added in the first empty slot, one
// taken out (its children moving to Master), one renamed (its children following the name), one
// moved under another (never under itself or its own children: a cycle fails the cook). Pure
// functions over the asset, which the page's tests and its edits share.

/// One bus of the layout: a fixed one by its index (0 Master, 1 Effects, 2 Music, 3 UI) or a custom
/// one by its slot.
public readonly struct BusRef : IEquatable<BusRef>
{
    public BusRef(int fixedIndex, int slot)
    {
        Fixed = fixedIndex;
        Slot = slot;
    }

    public static BusRef Master => new BusRef(0, -1);

    public int Fixed { get; }

    public int Slot { get; }

    public bool IsFixed => Fixed >= 0;

    public bool IsValid => (Fixed >= 0) || (Slot >= 0);

    public static BusRef OfSlot(int slot) => new BusRef(-1, slot);

    public static bool operator ==(BusRef a, BusRef b) => a.Equals(b);

    public static bool operator !=(BusRef a, BusRef b) => !a.Equals(b);

    public bool Equals(BusRef other) => (Fixed == other.Fixed) && (Slot == other.Slot);

    public override bool Equals(object? obj) => (obj is BusRef bus) && Equals(bus);

    public override int GetHashCode() => HashCode.Combine(Fixed, Slot);
}

/// A row of the bus tree: which bus, how deep, in the order the tree shows them.
public sealed class BusRow
{
    public BusRow(BusRef bus, int depth, string name)
    {
        Bus = bus;
        Depth = depth;
        Name = name;
    }

    public BusRef Bus { get; }

    public int Depth { get; }

    public string Name { get; }
}

public static class BusLayoutModel
{
    /// The fixed buses, in the tree's order: Master first, the others under it.
    public static readonly string[] FixedNames = ["Master", "Effects", "Music", "UI"];

    /// Whether two bus names are one, ignoring case (the cook takes a fixed bus's name in any case:
    /// "music" is Music).
    public static bool NamesMatch(string a, string b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    public static bool IsFixedBusName(string name)
    {
        foreach (string fixedName in FixedNames)
        {
            if (NamesMatch(name, fixedName))
            {
                return true;
            }
        }

        return false;
    }

    /// The custom slot named `name`, or -1 (a fixed name, an unknown one, an empty one).
    public static int FindBusSlot(AudioBusLayoutAsset asset, string name)
    {
        ArgumentNullException.ThrowIfNull(asset);

        if ((name.Length == 0) || IsFixedBusName(name))
        {
            return -1;
        }

        for (int i = 0; i < asset.Custom.Count; i++)
        {
            if ((asset.Custom[i].Name.Length != 0) && (asset.Custom[i].Name == name))
            {
                return i;
            }
        }

        return -1;
    }

    /// True when moving custom slot `slot` under `parent` would make a cycle among the custom buses
    /// (a fixed parent never can).
    public static bool WouldCycle(AudioBusLayoutAsset asset, int slot, string parent)
    {
        ArgumentNullException.ThrowIfNull(asset);

        if ((slot < 0) || (slot >= asset.Custom.Count))
        {
            return false;
        }

        int walk = FindBusSlot(asset, parent);
        for (int guard = 0; (walk >= 0) && (guard <= asset.Custom.Count); guard++)
        {
            if (walk == slot)
            {
                return true;
            }

            walk = FindBusSlot(asset, asset.Custom[walk].Parent);
        }

        return false;
    }

    /// A bus's name as the tree and the parents show it.
    public static string BusName(AudioBusLayoutAsset asset, BusRef bus)
    {
        ArgumentNullException.ThrowIfNull(asset);

        if (bus.IsFixed)
        {
            return (bus.Fixed < FixedNames.Length) ? FixedNames[bus.Fixed] : string.Empty;
        }

        return ((bus.Slot >= 0) && (bus.Slot < asset.Custom.Count))
            ? asset.Custom[bus.Slot].Name
            : string.Empty;
    }

    /// The layout's settings of `bus` (null: no such bus).
    public static AudioBusAuthoring? BusSettings(AudioBusLayoutAsset asset, BusRef bus)
    {
        ArgumentNullException.ThrowIfNull(asset);

        switch (bus.Fixed)
        {
            case 0:
                return asset.Master;

            case 1:
                return asset.Effects;

            case 2:
                return asset.Music;

            case 3:
                return asset.UI;

            default:
                break;
        }

        return ((bus.Slot >= 0) && (bus.Slot < asset.Custom.Count)
            && (asset.Custom[bus.Slot].Name.Length != 0))
            ? asset.Custom[bus.Slot].Bus
            : null;
    }

    /// The bus tree in order, into `outRows`: Master, the fixed buses under it, each bus's custom
    /// children under it (an empty or unknown parent is Master, as the cook takes it).
    public static void BusTree(AudioBusLayoutAsset asset, List<BusRow> outRows)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(outRows);

        outRows.Add(new BusRow(BusRef.Master, 0, FixedNames[0]));
        for (int f = 1; f < FixedNames.Length; f++)
        {
            outRows.Add(new BusRow(new BusRef(f, -1), 1, FixedNames[f]));
            Children(asset, FixedNames[f], 2, outRows);
        }

        Children(asset, FixedNames[0], 1, outRows);

        // Buses in a cycle (each under another of them) are reached from no fixed bus: shown under
        // Master all the same, to be moved out of it (the cook fails until they are).
        for (int i = 0; i < asset.Custom.Count; i++)
        {
            if (asset.Custom[i].Name.Length == 0)
            {
                continue;
            }

            bool shown = false;
            foreach (BusRow row in outRows)
            {
                shown = shown || (row.Bus.Slot == i);
            }

            if (!shown)
            {
                outRows.Add(new BusRow(BusRef.OfSlot(i), 1, asset.Custom[i].Name));
            }
        }
    }

    /// Whether some custom buses are under each other in a cycle (the cook fails on it).
    public static bool HasBusCycle(AudioBusLayoutAsset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);

        for (int i = 0; i < asset.Custom.Count; i++)
        {
            if ((asset.Custom[i].Name.Length != 0)
                && WouldCycle(asset, i, asset.Custom[i].Parent))
            {
                return true;
            }
        }

        return false;
    }

    /// The parents custom slot `slot` may move under, into `outChoices`: the fixed buses, then the
    /// other custom ones that would not make a cycle.
    public static void BusParentChoices(AudioBusLayoutAsset asset, int slot,
        List<string> outChoices)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(outChoices);

        outChoices.AddRange(FixedNames);
        for (int i = 0; i < asset.Custom.Count; i++)
        {
            if ((i != slot) && (asset.Custom[i].Name.Length != 0)
                && !WouldCycle(asset, slot, asset.Custom[i].Name))
            {
                outChoices.Add(asset.Custom[i].Name);
            }
        }
    }

    /// A custom bus in the first empty slot, named "Bus N" (the first N free) under Master; its
    /// slot, or -1 when every slot is in use.
    public static int AddBus(AudioBusLayoutAsset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);

        for (int i = 0; i < asset.Custom.Count; i++)
        {
            if (asset.Custom[i].Name.Length != 0)
            {
                continue;
            }

            string name = string.Empty;
            for (int n = 1; ; n++)
            {
                name = string.Create(CultureInfo.InvariantCulture, $"Bus {n}");
                if (FindBusSlot(asset, name) < 0)
                {
                    break;
                }
            }

            asset.Custom[i].Name = name;
            asset.Custom[i].Parent = FixedNames[0];
            ResetBus(asset.Custom[i].Bus);
            return i;
        }

        return -1;
    }

    /// Takes custom slot `slot` out; its children move to Master.
    public static void RemoveBus(AudioBusLayoutAsset asset, int slot)
    {
        ArgumentNullException.ThrowIfNull(asset);

        if ((slot < 0) || (slot >= asset.Custom.Count)
            || (asset.Custom[slot].Name.Length == 0))
        {
            return;
        }

        string name = asset.Custom[slot].Name;
        foreach (AudioCustomBusSlot other in asset.Custom)
        {
            if ((other.Name.Length != 0) && (other.Parent == name))
            {
                other.Parent = FixedNames[0];
            }
        }

        asset.Custom[slot].Name = string.Empty;
        asset.Custom[slot].Parent = string.Empty;
        ResetBus(asset.Custom[slot].Bus);
    }

    /// Renames custom slot `slot`, its children following the name; false (nothing changed) for an
    /// empty name, a fixed bus's or another bus's.
    public static bool RenameBus(AudioBusLayoutAsset asset, int slot, string name)
    {
        ArgumentNullException.ThrowIfNull(asset);

        if ((slot < 0) || (slot >= asset.Custom.Count)
            || (asset.Custom[slot].Name.Length == 0))
        {
            return false;
        }

        if ((name.Length == 0) || IsFixedBusName(name))
        {
            return false;
        }

        int owner = FindBusSlot(asset, name);
        if ((owner >= 0) && (owner != slot))
        {
            return false;
        }

        string old = asset.Custom[slot].Name;
        foreach (AudioCustomBusSlot other in asset.Custom)
        {
            if ((other.Name.Length != 0) && (other.Parent == old))
            {
                other.Parent = name;
            }
        }

        asset.Custom[slot].Name = name;
        return true;
    }

    /// Moves custom slot `slot` under `parent`; false (nothing changed) when that would make a
    /// cycle or names no bus.
    public static bool ReparentBus(AudioBusLayoutAsset asset, int slot, string parent)
    {
        ArgumentNullException.ThrowIfNull(asset);

        if ((slot < 0) || (slot >= asset.Custom.Count)
            || (asset.Custom[slot].Name.Length == 0))
        {
            return false;
        }

        if (!IsFixedBusName(parent))
        {
            int found = FindBusSlot(asset, parent);
            if ((found < 0) || (found == slot))
            {
                return false;
            }
        }

        if (WouldCycle(asset, slot, parent))
        {
            return false;
        }

        asset.Custom[slot].Parent = parent;
        return true;
    }

    /// A bus's settings back to a new bus's.
    public static void ResetBus(AudioBusAuthoring bus)
    {
        ArgumentNullException.ThrowIfNull(bus);

        AudioBusAuthoring fresh = new AudioBusAuthoring();
        bus.Volume = fresh.Volume;
        bus.Muted = fresh.Muted;
        bus.LowpassHz = fresh.LowpassHz;
        bus.HighpassHz = fresh.HighpassHz;
        bus.DelaySeconds = fresh.DelaySeconds;
        bus.DelayDecay = fresh.DelayDecay;
        bus.ReverbWet = fresh.ReverbWet;
        bus.ReverbRoomSize = fresh.ReverbRoomSize;
        bus.ReverbDamping = fresh.ReverbDamping;
    }

    // The custom slots whose parent is `parent` (by name), under it at `depth`, each followed by its
    // own children.
    private static void Children(AudioBusLayoutAsset asset, string parent, int depth,
        List<BusRow> outRows)
    {
        for (int i = 0; i < asset.Custom.Count; i++)
        {
            AudioCustomBusSlot slot = asset.Custom[i];
            if (slot.Name.Length == 0)
            {
                continue;
            }

            bool underMaster = (slot.Parent.Length == 0)
                || (!IsFixedBusName(slot.Parent) && (FindBusSlot(asset, slot.Parent) < 0));
            bool under;
            if (NamesMatch(parent, FixedNames[0]))
            {
                under = underMaster || NamesMatch(slot.Parent, parent);
            }
            else if (IsFixedBusName(parent))
            {
                under = NamesMatch(slot.Parent, parent);
            }
            else
            {
                under = slot.Parent == parent;
            }

            if (!under)
            {
                continue;
            }

            outRows.Add(new BusRow(BusRef.OfSlot(i), depth, slot.Name));
            Children(asset, slot.Name, depth + 1, outRows);
        }
    }
}
