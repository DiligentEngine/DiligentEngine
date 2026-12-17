using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;

namespace Diligent.Render;

/// The persistent instance table: one GPU only buffer of every drawn mesh's per object record
/// (world, last frame's world, tint), kept across frames. A frame writes each mesh's record once,
/// before any pass, and only when it changed; passes read the records by slot. The CPU keeps a
/// mirror of every record, which is also the motion history: a record's previous world is the
/// mirror's world before this frame wrote it.
public sealed class InstanceTable : IDisposable
{
    /// A slot no record holds.
    public const uint NoSlot = 0xFFFFFFFF;

    /// A scene not extracted for this many frames drops its slots (an editor page closed, a run's
    /// scene gone); one extracted again later starts over, its first frame without motion.
    public const uint SceneDropFrames = 120;

    /// Above this many runs of changed slots, one copy covers them all, from the first to the last:
    /// scattered changes would otherwise record a copy each.
    public const uint MaxCopyRuns = GpuRecordBuffer<MeshInstanceData>.MaxCopyRuns;

    public const uint InitialSlots = GpuRecordBuffer<MeshInstanceData>.InitialSlots;

    /// The table the passes bind.
    private readonly GpuRecordBuffer<MeshInstanceData> m_gpu;

    /// Every slot's record, as the table holds it after Upload.
    private readonly List<MeshInstanceData> m_mirror = [];

    /// By slot: the frame that last wrote it (nought: never).
    private readonly List<ulong> m_changedFrame = [];

    /// By slot: whether its previous world equals its world, so it needs no write until it moves.
    private readonly List<bool> m_settled = [];

    private readonly List<uint> m_freeSlots = [];

    /// This frame's slots for items with no entity.
    private readonly List<uint> m_frameSlots = [];

    /// The slots this frame wrote, in the order it wrote them.
    private readonly List<uint> m_changed = [];

    /// By scene serial.
    private readonly Dictionary<ulong, SceneSlots> m_scenes = [];

    /// Slots ever handed out; the free ones are in m_freeSlots.
    private uint m_used;
    private uint m_frameIndex;
    private ulong m_frame;

    /// The scene the last Write found, kept for the next.
    private ulong m_lastScene = ulong.MaxValue;
    private SceneSlots? m_lastSceneSlots;
    private InstanceTableFrameStats m_stats = new InstanceTableFrameStats();

    public InstanceTable(IDevice device, uint framesInFlight) =>
        m_gpu = new GpuRecordBuffer<MeshInstanceData>(device, framesInFlight, "mesh.instances");

    /// The table the passes bind (whole, as `Instances`); made again when it grows.
    public BufferHandle Buffer => m_gpu.Buffer;

    /// Moves each time the table is made again, so a bind group over it is made again too.
    public uint Generation => m_gpu.Generation;

    public uint Capacity => m_gpu.Capacity;

    /// Slots handed out and not freed.
    public uint LiveSlots => m_used - (uint)m_freeSlots.Count;

    public InstanceTableFrameStats FrameStats => m_stats;

    /// A frame begins: the slots last frame gave items with no entity are free again.
    public void BeginFrame(uint frameIndex)
    {
        m_frame++;
        m_frameIndex = frameIndex;
        foreach (uint slot in m_frameSlots)
        {
            FreeSlot(slot);
        }

        m_frameSlots.Clear();
        m_changed.Clear();
        m_stats = new InstanceTableFrameStats();
    }

    /// The slot of the item's entity in `scene`: a new one when the entity has none or another
    /// entity held its index, written at once with no motion on its first frame. An item with no
    /// entity (`entityId` nought) takes a slot for this frame alone. Serial: it hands out slots.
    public Claimed Claim(ulong scene, ulong entityId, Float4x4 world, Color tint)
    {
        if (entityId == 0)
        {
            uint fresh = AllocateSlot();
            m_frameSlots.Add(fresh);
            Set(fresh, new MeshInstanceData(world, world, tint), true);
            MarkChanged(fresh);
            return new Claimed(fresh, false);
        }

        SceneSlots slots = SceneOf(scene);

        // The identifier is a generation and an index; the index is the low half.
        int index = (int)(uint)entityId;
        uint generation = (uint)(entityId >> 32);
        while (slots.Entries.Count <= index)
        {
            slots.Entries.Add(new Entry());
        }

        ref Entry entry = ref CollectionsMarshal.AsSpan(slots.Entries)[index];
        if ((entry.Slot != NoSlot) && (entry.Generation == generation)
            && (entry.SeenFrame == m_frame))
        {
            return new Claimed(entry.Slot, false);
        }

        entry.SeenFrame = m_frame;
        if ((entry.Slot == NoSlot) || (entry.Generation != generation))
        {
            if (entry.Slot != NoSlot)
            {
                // Another entity held this index.
                FreeSlot(entry.Slot);
            }

            entry.Slot = AllocateSlot();
            entry.Generation = generation;

            // No motion on its first frame.
            Set(entry.Slot, new MeshInstanceData(world, world, tint), true);
            MarkChanged(entry.Slot);
            return new Claimed(entry.Slot, false);
        }

        return new Claimed(entry.Slot, true);
    }

    /// Brings a claimed slot's record up to date: written when its world or tint moved, or once
    /// more as its previous world catches up; true when it was written (MarkChanged it, in item
    /// order). A mesh at rest costs one compare of what it carries, and nothing is built. Touches
    /// only that slot's record, so distinct slots refresh on any threads at once.
    ///
    /// The Beef compared the bytes with MemCmp through pointers; the matrix and the colour both
    /// carry structural equality here, which is the same comparison without the unsafe block.
    public bool Refresh(uint slot, Float4x4 world, Color tint)
    {
        MeshInstanceData kept = m_mirror[(int)slot];
        bool sameWorld = kept.World.Equals(world);
        if (sameWorld && kept.Tint.Equals(tint))
        {
            if (m_settled[(int)slot])
            {
                return false;
            }

            Set(slot, new MeshInstanceData(world, world, tint), true);
            return true;
        }

        Set(slot, new MeshInstanceData(world, kept.World, tint), sameWorld);
        return true;
    }

    /// Adds a written slot to this frame's copy, once. Serial; the order given is the order the
    /// slots are copied in, so items in slot order make few runs.
    public void MarkChanged(uint slot)
    {
        if (m_changedFrame[(int)slot] == m_frame)
        {
            return;
        }

        m_changedFrame[(int)slot] = m_frame;
        m_changed.Add(slot);
        m_stats.Written++;
    }

    /// Claim, Refresh and MarkChanged in one, for one item at a time.
    public uint Write(ulong scene, ulong entityId, Float4x4 world, Color tint)
    {
        Claimed claimed = Claim(scene, entityId, world, tint);
        if (claimed.Refresh && Refresh(claimed.Slot, world, tint))
        {
            MarkChanged(claimed.Slot);
        }

        return claimed.Slot;
    }

    /// Once every scene of the frame is written: frees the slots of entities a written scene no
    /// longer drew (destroyed, hidden, inactive), and drops the scenes not written for
    /// SceneDropFrames. A scene not written this frame (a hidden editor page) keeps its slots.
    public void EndScenes()
    {
        List<ulong> dropped = [];
        foreach (KeyValuePair<ulong, SceneSlots> pair in m_scenes)
        {
            SceneSlots slots = pair.Value;
            if (slots.WrittenFrame == m_frame)
            {
                Span<Entry> entries = CollectionsMarshal.AsSpan(slots.Entries);
                for (int i = 0; i < entries.Length; i++)
                {
                    if ((entries[i].Slot != NoSlot) && (entries[i].SeenFrame != m_frame))
                    {
                        FreeSlot(entries[i].Slot);
                        entries[i] = new Entry();
                    }
                }
            }
            else if ((m_frame - slots.WrittenFrame) > SceneDropFrames)
            {
                foreach (Entry entry in slots.Entries)
                {
                    if (entry.Slot != NoSlot)
                    {
                        FreeSlot(entry.Slot);
                    }
                }

                dropped.Add(pair.Key);
            }
        }

        foreach (ulong scene in dropped)
        {
            _ = m_scenes.Remove(scene);
        }

        m_lastScene = ulong.MaxValue;
        m_lastSceneSlots = null;
    }

    /// Copies this frame's changed records into the table through the staging ring, between a
    /// transition from shader reads to the copy and back: the table is one region every frame
    /// writes, and an earlier frame's passes may still be reading it on the GPU. A frame with
    /// nothing changed records nothing. A table outgrown is made again, larger, and filled whole.
    public void Upload(ICommandEncoder encoder) =>
        m_gpu.Upload(encoder, m_frameIndex,
            CollectionsMarshal.AsSpan(m_mirror)[..(int)m_used],
            CollectionsMarshal.AsSpan(m_changed), ref m_stats);

    /// The record a slot holds, as the mirror has it (what the table holds after Upload).
    public MeshInstanceData Record(uint slot) => m_mirror[(int)slot];

    public void Dispose() => m_gpu.Dispose();

    private SceneSlots SceneOf(ulong scene)
    {
        if ((scene != m_lastScene) || (m_lastSceneSlots == null))
        {
            if (!m_scenes.TryGetValue(scene, out m_lastSceneSlots))
            {
                m_lastSceneSlots = new SceneSlots();
                m_scenes[scene] = m_lastSceneSlots;
            }

            m_lastScene = scene;
        }

        m_lastSceneSlots.WrittenFrame = m_frame;
        return m_lastSceneSlots;
    }

    private uint AllocateSlot()
    {
        if (m_freeSlots.Count != 0)
        {
            uint reused = m_freeSlots[^1];
            m_freeSlots.RemoveAt(m_freeSlots.Count - 1);
            return reused;
        }

        uint slot = m_used++;
        m_mirror.Add(new MeshInstanceData());
        m_changedFrame.Add(0);
        m_settled.Add(false);
        return slot;
    }

    private void FreeSlot(uint slot) => m_freeSlots.Add(slot);

    /// A record into the mirror. `settled`: its previous world equals its world, so it needs no
    /// write until it moves again.
    private void Set(uint slot, MeshInstanceData record, bool settled)
    {
        m_mirror[(int)slot] = record;
        m_settled[(int)slot] = settled;
    }

    /// What Claim found for an item: its slot, and whether its record is still to be brought up to
    /// date (Refresh). A new slot's record is written by Claim; an entity met already this frame (a
    /// mesh split into items by category) keeps what its first item made.
    public struct Claimed
    {
        public uint Slot;
        public bool Refresh;

        public Claimed(uint slot, bool refresh)
        {
            Slot = slot;
            Refresh = refresh;
        }
    }

    private struct Entry
    {
        public uint Slot = NoSlot;

        /// The entity's, so another entity that takes its index gets its own slot.
        public uint Generation = 0;

        /// The frame that last wrote it.
        public ulong SeenFrame = 0;

        public Entry()
        {
        }
    }

    private sealed class SceneSlots
    {
        /// By entity index.
        public List<Entry> Entries { get; } = [];

        public ulong WrittenFrame { get; set; }
    }
}
