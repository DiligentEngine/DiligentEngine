using System;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Lod;

namespace Diligent.Render;

/// MeshRenderer: the per view level of detail choice and its hysteresis.
public sealed partial class MeshRenderer
{
    /// This view's level for an item: the projected coverage of its bounds against this
    /// camera, pinned by a forced level, and steadied by the hysteresis remembered per view and
    /// item, so a view's prepass and forward always agree within a frame.
    private uint SelectLod(RenderRecordContext context, MeshRenderData md)
    {
        LodChoice choice = ChooseLod(context, new LodSubject(md.Mesh, md.WorldCenter,
            md.WorldRadius, md.LodBias, md.ForceLod, md.EntityId));
        if (choice.Remember)
        {
            RememberLod(choice.Key, choice.Level);
        }

        return choice.Level;
    }

    /// SelectLod's first half, so many threads can choose while one remembers (RememberLod): it
    /// only READS the hysteresis memory, and touches nothing else of the renderer's.
    private LodChoice ChooseLod(RenderRecordContext context, in LodSubject subject)
    {
        StaticMesh? mesh = subject.Mesh;
        if ((mesh == null) || (mesh.LodCount <= 1))
        {
            return new LodChoice(0);
        }

        uint maxLod = (uint)(mesh.LodCount - 1);
        if (subject.ForceLod >= 0)
        {
            return new LodChoice(((uint)subject.ForceLod < maxLod)
                ? (uint)subject.ForceLod : maxLod);
        }

        if (context.View == null)
        {
            // A camera independent pass, which is what a local shadow tile is: the COARSEST
            // level, since a shadow is never finer than anything a view shows. A cascade passes
            // its owning view instead and shares that view's memory.
            return new LodChoice(maxLod);
        }

        float coverage = MeshLod.LodCoverageFor(context.View.Camera, subject.WorldCenter,
            subject.WorldRadius, subject.LodBias);
        uint selection = MeshLod.PickLodLevel(mesh, coverage);

        // Keyed per view and item: the entity where there is one, else the mesh's own identity,
        // which covers a preview with no entity behind it.
        LodKey key = new LodKey(context.View,
            (subject.EntityId != 0) ? subject.EntityId : mesh.Uid);

        if (m_lodLast.TryGetValue(key, out uint last))
        {
            selection = MeshLod.ApplyLodHysteresis(mesh, coverage, selection, last);
        }

        return new LodChoice(selection, key, true);
    }

    /// SelectLod's second half: remembers a level ChooseLod chose under its key. One thread at a
    /// time, and none choosing meanwhile.
    private void RememberLod(LodKey key, uint level)
    {
        // Bounded memory: at worst one frame of unsmoothed selection.
        if (m_lodLast.Count > 65536)
        {
            m_lodLast.Clear();
        }

        m_lodLast[key] = level;
    }

    /// What a level is chosen for: an item, or a mesh scene's member.
    private readonly record struct LodSubject(StaticMesh? Mesh, Float3 WorldCenter,
        float WorldRadius, float LodBias, int ForceLod, ulong EntityId);

    /// What a remembered level is kept under: the view and the item.
    ///
    /// The Beef mixed the view's ADDRESS and the item's id into one hash. A managed reference has
    /// no address to mix, and an identity hash would let two views share one entry, so the pair
    /// itself is the key and the dictionary hashes it.
    private readonly struct LodKey : IEquatable<LodKey>
    {
        private readonly object? m_view;
        private readonly ulong m_item;

        public LodKey(object? view, ulong item)
        {
            m_view = view;
            m_item = item;
        }

        public bool Equals(LodKey other) =>
            ReferenceEquals(m_view, other.m_view) && (m_item == other.m_item);

        public override bool Equals(object? obj) => (obj is LodKey other) && Equals(other);

        public override int GetHashCode() =>
            HashCode.Combine(
                (m_view != null) ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(
                    m_view) : 0,
                m_item);
    }

    /// SelectLod's choice: the level and, when hysteresis applies, the key to remember it under.
    private readonly struct LodChoice
    {
        public LodChoice(uint level, LodKey key = default, bool remember = false)
        {
            Level = level;
            Key = key;
            Remember = remember;
        }

        public uint Level { get; }

        public LodKey Key { get; }

        public bool Remember { get; }
    }
}
