using Diligent.RHI;

namespace Diligent.Render;

/// What one encoder has bound so far, so a run of draws sets only what differs from the last.
///
/// It belongs to ONE encoder and starts at default with it: a bundle inherits no bindings, so a
/// state carried over from another encoder would skip a bind the new one needs. Being a local of
/// the recording loop, it keeps emission free of shared state.
public struct DrawEmitState
{
    internal RenderPipelineHandle Pso;
    internal bool HasPipeline;

    internal BoundGroup ViewGroup;
    internal BoundGroup DrawGroup;
    internal BoundGroup MaterialGroup;
    internal BoundGroup ClusterGroup;

    internal bool HasAlphaThreshold;
    internal float AlphaThreshold;

    internal BoundBuffer Vertex0;
    internal BoundBuffer Vertex1;
    internal BoundBuffer Index;
    internal IndexFormat IndexFormat;

    /// Takes the pipeline, returning whether it has to be set.
    ///
    /// A new pipeline forgets EVERYTHING else. Its layout may differ, which can disturb the groups
    /// and constants bound under the last one, and a backend may read the vertex stride from it.
    internal bool TakePipeline(RenderPipelineHandle pipeline)
    {
        if (HasPipeline && (Pso == pipeline))
        {
            return false;
        }

        this = default;
        Pso = pipeline;
        HasPipeline = true;
        return true;
    }

    internal bool TakeAlphaThreshold(float threshold)
    {
        if (HasAlphaThreshold && (AlphaThreshold == threshold))
        {
            return false;
        }

        HasAlphaThreshold = true;
        AlphaThreshold = threshold;
        return true;
    }

    internal bool TakeIndexBuffer(BufferHandle buffer, ulong offset, IndexFormat format)
    {
        bool changed = Index.Take(buffer, offset) || (IndexFormat != format);
        IndexFormat = format;
        return changed;
    }

    /// A bind group with the dynamic offset it was bound at.
    internal struct BoundGroup
    {
        private BindGroupHandle m_group;
        private uint m_offset;
        private bool m_dynamic;
        private bool m_bound;

        internal bool Take(BindGroupHandle group, bool dynamic, uint offset)
        {
            if (m_bound && (m_group == group) && (m_dynamic == dynamic)
                && (!dynamic || (m_offset == offset)))
            {
                return false;
            }

            m_group = group;
            m_offset = offset;
            m_dynamic = dynamic;
            m_bound = true;
            return true;
        }
    }

    /// A buffer with the offset it was bound at.
    internal struct BoundBuffer
    {
        private BufferHandle m_buffer;
        private ulong m_offset;
        private bool m_bound;

        internal bool Take(BufferHandle buffer, ulong offset)
        {
            if (m_bound && (m_buffer == buffer) && (m_offset == offset))
            {
                return false;
            }

            m_buffer = buffer;
            m_offset = offset;
            m_bound = true;
            return true;
        }
    }
}
