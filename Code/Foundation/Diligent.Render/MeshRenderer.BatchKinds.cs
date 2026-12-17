using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Render;

/// MeshRenderer: the kinds of a mesh scene's batches.
///
/// Batches of one kind resolve to the same draws in a pass, but for the instances and the material
/// rows their records carry: the same mesh, drawn the same way, with materials that differ by their
/// values alone. Found once a frame, so a pass resolves its first batch of a kind and adds every
/// other's instances to what that one made. No kind: a material of it binds a set of its own, and
/// the batch is resolved by itself.
public sealed partial class MeshRenderer
{
    private const uint NoKind = 0xFFFFFFFF;

    /// Past this many material kinds they are found anew.
    private const int MaxMaterialKinds = 4096;

    /// The depth kinds below this bind no material.
    private const uint PlainDepthKinds = 256;

    /// The material kinds (MaterialKindOf), kept between frames, and the newest of each hash.
    private readonly List<MaterialKind> m_materialKinds = [];
    private readonly Dictionary<ulong, uint> m_materialKindByHash = [];

    /// This frame's batch kinds (BatchKindOf), their slots, and the newest of each hash.
    private readonly List<BatchKind> m_batchKinds = [];
    private readonly List<ulong> m_batchKindSlots = [];
    private readonly Dictionary<ulong, uint> m_batchKindByHash = [];

    /// The last kinds found for the forward and for depth: batches made together are mostly alike.
    private uint m_lastForwardKind = NoKind;
    private uint m_lastDepthKind = NoKind;

    /// The instances the last mesh prepared draws its slots with (PrepareMeshMaterials).
    private readonly List<MaterialInstance?> m_slotInstances = [];

    /// FindRunKinds' scratch.
    private readonly List<ulong> m_forwardSlots = [];
    private readonly List<ulong> m_depthSlots = [];

    /// What this pass has resolved of each kind: the first by kind, then linked.
    private readonly List<uint> m_kindDrawsOf = [];
    private readonly List<KindDraws> m_kindDrawsKept = [];
    private readonly List<KindDraw> m_kindDraws = [];

    /// A mesh scene's pass is resolving: what joins the merger is noted in m_kindDraws.
    private bool m_keepKindDraws;

    /// Starts this frame's kinds from nothing: what a mesh or a material draws with may have changed.
    private void BeginBatchKinds()
    {
        m_batchKinds.Clear();
        m_batchKindSlots.Clear();
        m_batchKindByHash.Clear();
        m_lastForwardKind = NoKind;
        m_lastDepthKind = NoKind;
        if (m_materialKinds.Count > MaxMaterialKinds)
        {
            m_materialKinds.Clear();
            m_materialKindByHash.Clear();
        }
    }

    /// Whether the material, in the table at `slot`, draws as the kind does.
    private static bool IsKind(in MaterialKind kind, Material material, in MaterialTableSlot slot) =>
        (kind.Textures == slot.Textures) && (kind.Depth == slot.Depth)
        && (kind.Effects == MaterialEffectFlags(material))
        && kind.Config.Equals(material.Pipeline)
        && string.Equals(kind.DepthShaderName, material.DepthShaderName, StringComparison.Ordinal);

    /// How a material draws, its values apart: an index into m_materialKinds, checked against the
    /// material each time, as its pipeline can change unannounced. NoKind outside the table.
    private uint MaterialKindOf(MaterialInstance instance)
    {
        if (!InTable(instance))
        {
            return NoKind;
        }

        ref MaterialTableSlot slot = ref instance.Table;
        Material material = instance.Material;
        Span<MaterialKind> kinds = CollectionsMarshal.AsSpan(m_materialKinds);
        if ((slot.Kind < (uint)kinds.Length) && IsKind(kinds[(int)slot.Kind], material, slot))
        {
            return slot.Kind;
        }

        ShaderFlags effects = MaterialEffectFlags(material);
        ReadOnlySpan<ulong> identity =
        [
            material.Pipeline.ContentHash, slot.Textures.Key, (ulong)effects,
            Hashing.HashText(material.DepthShaderName),
        ];
        ulong hash = Hashing.HashBytes(MemoryMarshal.AsBytes(identity));
        uint first = m_materialKindByHash.GetValueOrDefault(hash, NoKind);
        for (uint k = first; k != NoKind; k = kinds[(int)k].NextOfHash)
        {
            if (IsKind(kinds[(int)k], material, slot))
            {
                slot.Kind = k;
                return k;
            }
        }

        slot.Kind = (uint)kinds.Length;
        m_materialKinds.Add(new MaterialKind
        {
            Config = material.Pipeline,
            DepthShaderName = material.DepthShaderName,
            Effects = effects,
            Textures = slot.Textures,
            Depth = slot.Depth,
            DepthKind = DepthKindOf(material, slot.Kind, slot.Depth),
            NextOfHash = first,
        });
        m_materialKindByHash[hash] = slot.Kind;
        return slot.Kind;
    }

    /// Likewise in a depth or shadow pass, where a plain opaque material binds nothing.
    private static uint DepthKindOf(Material material, uint materialKind, bool depthProgramReads)
    {
        bool plain = (material.Pipeline.BlendMode != BlendMode.Masked)
            && string.IsNullOrEmpty(material.DepthShaderName)
            && (MaterialEffectFlags(material) == ShaderFlags.None);
        if (plain)
        {
            // The built-in program over no material (DepthLikeFor): its faces are all it takes from
            // one. The blend mode is in the kind for a split mesh, whose blended slots do not draw.
            return (uint)material.Pipeline.CullMode | ((uint)material.Pipeline.BlendMode << 4);
        }

        return ((materialKind != NoKind) && depthProgramReads)
            ? PlainDepthKinds + materialKind
            : NoKind;
    }

    /// The kind of batches of one mesh, flags and slots, a new one when none is alike. `last` is the
    /// one found before it, compared first.
    private uint BatchKindOf(ulong mesh, uint flags, ReadOnlySpan<ulong> slots, ref uint last)
    {
        if ((last != NoKind) && SameBatchKind(last, mesh, flags, slots))
        {
            return last;
        }

        ReadOnlySpan<ulong> identity =
            [mesh, flags, Hashing.HashBytes(MemoryMarshal.AsBytes(slots))];
        ulong hash = Hashing.HashBytes(MemoryMarshal.AsBytes(identity));
        uint first = m_batchKindByHash.GetValueOrDefault(hash, NoKind);
        for (uint k = first; k != NoKind; k = m_batchKinds[(int)k].NextOfHash)
        {
            if (SameBatchKind(k, mesh, flags, slots))
            {
                last = k;
                return k;
            }
        }

        last = (uint)m_batchKinds.Count;
        m_batchKinds.Add(new BatchKind
        {
            Mesh = mesh,
            Flags = flags,
            FirstSlot = m_batchKindSlots.Count,
            SlotCount = slots.Length,
            NextOfHash = first,
        });
        m_batchKindSlots.AddRange(slots);
        m_batchKindByHash[hash] = last;
        return last;
    }

    private bool SameBatchKind(uint kind, ulong mesh, uint flags, ReadOnlySpan<ulong> slots)
    {
        ref readonly BatchKind found = ref CollectionsMarshal.AsSpan(m_batchKinds)[(int)kind];
        return (found.Mesh == mesh) && (found.Flags == flags)
            && CollectionsMarshal.AsSpan(m_batchKindSlots)
                .Slice(found.FirstSlot, found.SlotCount).SequenceEqual(slots);
    }

    /// Finds the kinds of a run of `batches`, whose materials PrepareMeshMaterials has just prepared.
    private void FindRunKinds(MeshSceneBatches batches, int run, MeshBatchView batch)
    {
        const uint depthFlag = 1u << 19;

        // A slot that draws as the first.
        const uint unresolved = NoKind - 1;

        ref RunKind found = ref CollectionsMarshal.AsSpan(batches.Kinds)[run];
        found.FirstValue = batches.SlotValues.Count;
        uint flags = batch.Category | (batch.Skinned ? 1u << 16 : 0) | (batch.Faded ? 1u << 17 : 0)
            | (MeshScene.BatchSplitsCategories(batch) ? 1u << 18 : 0);
        m_forwardSlots.Clear();
        m_depthSlots.Clear();
        bool forward = true;
        bool depth = true;
        for (int i = 0; i < m_slotInstances.Count; i++)
        {
            SlotValue value = default;
            uint kind = unresolved;
            uint depthKind = unresolved;
            int firstSame = i;
            if (m_slotInstances[i] is MaterialInstance instance)
            {
                Material material = instance.Material;
                kind = MaterialKindOf(instance);

                // A depth pass draws with the shared material, whatever this object overrides.
                depthKind = (kind != NoKind)
                    ? m_materialKinds[(int)kind].DepthKind
                    : DepthKindOf(material, NoKind, false);
                if (batch.Alone && (depthKind >= PlainDepthKinds))
                {
                    depthKind = NoKind;
                }

                value = new SlotValue
                {
                    Row = instance.Table.ConstantsRow,
                    Cutoff = instance.Table.Cutoff,
                };
                for (int k = 0; k < firstSame; k++)
                {
                    if (ReferenceEquals(m_slotInstances[k]?.Material, material))
                    {
                        firstSame = k;
                    }
                }
            }

            forward = forward && (kind != NoKind);
            depth = depth && (depthKind != NoKind);

            // With the first slot of the same material: a depth pass draws a mesh of one whole.
            ulong place = (ulong)firstSame << 32;
            m_forwardSlots.Add(place | kind);
            m_depthSlots.Add(place | depthKind);
            batches.SlotValues.Add(value);
        }

        ulong mesh = batch.Mesh!.Uid;
        if (forward)
        {
            found.Forward = BatchKindOf(mesh, flags, CollectionsMarshal.AsSpan(m_forwardSlots),
                ref m_lastForwardKind);
        }

        if (depth)
        {
            found.Depth = BatchKindOf(mesh, flags | depthFlag,
                CollectionsMarshal.AsSpan(m_depthSlots), ref m_lastDepthKind);
        }
    }

    /// Until EndKindDraws, what a pass resolves is kept for its other batches of the kind.
    private void BeginKindDraws()
    {
        CollectionsMarshal.SetCount(m_kindDrawsOf, m_batchKinds.Count);
        CollectionsMarshal.AsSpan(m_kindDrawsOf).Fill(NoKind);
        m_kindDrawsKept.Clear();
        m_kindDraws.Clear();
        m_keepKindDraws = true;
    }

    private void EndKindDraws() => m_keepKindDraws = false;

    /// The draws the pass resolved of a kind at the draw's level, category and skinning, if it has.
    private bool FindKindDraws(uint kind, in SceneBatchDraw draw, out ReadOnlySpan<KindDraw> draws)
    {
        Span<KindDraws> kept = CollectionsMarshal.AsSpan(m_kindDrawsKept);
        for (uint k = (kind != NoKind) ? m_kindDrawsOf[(int)kind] : NoKind; k != NoKind;
            k = kept[(int)k].Next)
        {
            ref readonly KindDraws found = ref kept[(int)k];
            if ((found.Level == draw.Level) && (found.Category == draw.Category)
                && (found.Skinned == draw.Skinned))
            {
                draws = CollectionsMarshal.AsSpan(m_kindDraws).Slice(found.First, found.Count);
                return true;
            }
        }

        draws = default;
        return false;
    }

    /// Keeps what was resolved since `firstDraw` as the kind's, or forgets it for no kind.
    private void KeepKindDraws(uint kind, in SceneBatchDraw draw, int firstDraw)
    {
        int count = m_kindDraws.Count - firstDraw;
        if (kind == NoKind)
        {
            m_kindDraws.RemoveRange(firstDraw, count);
            return;
        }

        m_kindDrawsKept.Add(new KindDraws
        {
            Level = draw.Level,
            Category = draw.Category,
            Skinned = draw.Skinned,
            First = firstDraw,
            Count = count,
            Next = m_kindDrawsOf[(int)kind],
        });
        m_kindDrawsOf[(int)kind] = (uint)m_kindDrawsKept.Count - 1;
    }

    /// A draw joined the merger: noted while a mesh scene's pass resolves.
    private void NoteKindDraw(int group, uint slot, bool table)
    {
        if (m_keepKindDraws)
        {
            m_kindDraws.Add(new KindDraw { Group = group, Slot = slot, Table = table });
        }
    }

    private struct MaterialKind
    {
        public PipelineConfig Config;
        public string DepthShaderName;
        public ShaderFlags Effects;
        public BindGroupHandle Textures;

        /// Its depth program reads the table.
        public bool Depth;

        /// DepthKindOf a material of this kind.
        public uint DepthKind;

        public uint NextOfHash;
    }

    /// A mesh, how it is drawn, and each slot's material kind with the first slot of the same
    /// material. The mesh by its Uid, so that a kind keeps none alive.
    private struct BatchKind
    {
        public ulong Mesh;
        public uint Flags;

        /// Into m_batchKindSlots.
        public int FirstSlot;
        public int SlotCount;

        public uint NextOfHash;
    }

    /// A run's kinds, and where its slots' values are in MeshSceneBatches.SlotValues: what its draws
    /// differ by from another's of its kind.
    private struct RunKind
    {
        public uint Forward = NoKind;
        public uint Depth = NoKind;
        public int FirstValue = 0;

        public RunKind()
        {
        }
    }

    /// A slot's material in the material table.
    private struct SlotValue
    {
        public uint Row;
        public float Cutoff;
    }

    /// One draw of a resolved kind: its group in the merger, and the slot whose material it reads
    /// from the table (`Table` false: from none).
    private struct KindDraw
    {
        public int Group;
        public uint Slot;
        public bool Table;
    }

    /// What a pass's first batch of a kind resolved to at a level of detail.
    private struct KindDraws
    {
        public uint Level;
        public ushort Category;
        public bool Skinned;

        /// Into m_kindDraws.
        public int First;
        public int Count;

        /// The kind's draws at another level, or NoKind.
        public uint Next;
    }
}
