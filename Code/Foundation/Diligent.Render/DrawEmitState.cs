using Diligent.RHI;

namespace Diligent.Render;

/// What one encoder has bound so far, so a run of draws records only what differs from the draw
/// before it: the pipeline, each bind group with its dynamic offset, the cut-out push, the streams.
///
/// It belongs to ONE encoder and starts empty with it: a render bundle inherits no bindings, so a
/// state carried over from another encoder would skip a bind the new one needs. A local of the
/// recording loop, it keeps emission free of shared state, so bundles still record in parallel.
public struct DrawEmitState
{
    internal Group View;
    internal Group Draw;
    internal Group Material;
    internal Group Cluster;
    internal Stream Vertex0;
    internal Stream Vertex1;

    private RenderPipelineHandle m_pipeline;
    private bool m_hasPipeline;
    private float m_alphaThreshold;
    private bool m_hasAlphaThreshold;
    private Stream m_index;
    private IndexFormat m_indexFormat;

    /// Takes the pipeline, answering whether it has to be set. A new pipeline forgets EVERYTHING
    /// else: its layout may differ, which can disturb the groups and constants bound under the last
    /// one, and a backend may take the vertex stride from it.
    internal bool TakePipeline(RenderPipelineHandle pipeline)
    {
        if (m_hasPipeline && (m_pipeline == pipeline))
        {
            return false;
        }

        this = default;
        m_pipeline = pipeline;
        m_hasPipeline = true;
        return true;
    }

    internal bool TakeAlphaThreshold(float threshold)
    {
        if (m_hasAlphaThreshold && (m_alphaThreshold == threshold))
        {
            return false;
        }

        m_alphaThreshold = threshold;
        m_hasAlphaThreshold = true;
        return true;
    }

    internal bool TakeIndex(BufferHandle buffer, ulong offset, IndexFormat format)
    {
        bool changed = m_index.Take(buffer, offset) || (m_indexFormat != format);
        m_indexFormat = format;
        return changed;
    }

    internal struct Group
    {
        private BindGroupHandle m_group;
        private uint m_offset;
        private bool m_dynamic;
        private bool m_bound;

        /// Takes the group, answering whether it has to be set.
        internal bool Take(BindGroupHandle group, bool dynamic, uint offset)
        {
            if (m_bound && (m_group == group) && (m_dynamic == dynamic)
                && (!dynamic || (m_offset == offset)))
            {
                return false;
            }

            m_group = group;
            m_dynamic = dynamic;
            m_offset = offset;
            m_bound = true;
            return true;
        }
    }

    internal struct Stream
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
