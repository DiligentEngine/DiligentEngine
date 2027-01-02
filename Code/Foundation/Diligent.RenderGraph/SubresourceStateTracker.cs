namespace Diligent.RenderGraph;

using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.RHI;

/// Tracks the resource state of every subresource of a texture, with a UNIFORM FAST PATH.
///
/// While every subresource agrees, one value is stored and nothing is allocated, which is the
/// overwhelmingly common case. The per subresource array is materialised only when the states
/// diverge, and collapsed back the moment they agree again: a shadow atlas whose cascades are
/// written one at a time diverges for the length of that pass and no longer.
public sealed class SubresourceStateTracker
{
    /// A count meaning everything remaining from the base.
    private const uint AllRemaining = 0xFFFFFFFF;

    private uint m_mipCount;
    private uint m_layerCount;

    /// Empty means uniform.
    private readonly List<ResourceState> m_states = [];
    private ResourceState m_uniformState;

    public SubresourceStateTracker(uint mipCount, uint layerCount, ResourceState initialState)
    {
        m_mipCount = Base.Max(mipCount, 1u);
        m_layerCount = Base.Max(layerCount, 1u);
        m_uniformState = initialState;
    }

    /// Makes this tracker a new one, as the constructor would, keeping its storage's capacity.
    internal void Begin(uint mipCount, uint layerCount, ResourceState initialState)
    {
        m_mipCount = Base.Max(mipCount, 1u);
        m_layerCount = Base.Max(layerCount, 1u);
        m_uniformState = initialState;
        m_states.Clear();
    }

    public uint MipCount => m_mipCount;

    public uint LayerCount => m_layerCount;

    public bool IsUniform => m_states.Count == 0;

    public ResourceState UniformState => m_uniformState;

    public ResourceState GetState(uint mip, uint layer)
    {
        if (m_states.Count == 0)
        {
            return m_uniformState;
        }

        int index = (int)(mip + (layer * m_mipCount));
        if (index >= m_states.Count)
        {
            return m_uniformState;
        }

        return m_states[index];
    }

    /// A count of zero, or of everything, means the rest from the base.
    public void SetState(uint baseMip, uint mipCount, uint baseLayer, uint layerCount,
        ResourceState state)
    {
        uint mipEnd = ResolveEnd(baseMip, mipCount, m_mipCount);
        uint layerEnd = ResolveEnd(baseLayer, layerCount, m_layerCount);

        // The whole resource, so it collapses to uniform whatever it was before.
        if ((baseMip == 0) && (mipEnd >= m_mipCount) && (baseLayer == 0)
            && (layerEnd >= m_layerCount))
        {
            m_uniformState = state;
            m_states.Clear();
            return;
        }

        // The per subresource storage appears on the FIRST divergence, and a write of the state
        // everything already has is not one.
        if (m_states.Count == 0)
        {
            if (state == m_uniformState)
            {
                return;
            }

            for (uint i = 0; i < m_mipCount * m_layerCount; i++)
            {
                m_states.Add(m_uniformState);
            }
        }

        for (uint layer = baseLayer; layer < layerEnd; layer++)
        {
            for (uint mip = baseMip; mip < mipEnd; mip++)
            {
                m_states[(int)(mip + (layer * m_mipCount))] = state;
            }
        }

        TryCollapseToUniform();
    }

    public void SetState(RGSubresourceRange range, ResourceState state)
    {
        uint mipCount = (range.MipLevelCount == 0) ? AllRemaining : range.MipLevelCount;
        uint layerCount = (range.ArrayLayerCount == 0) ? AllRemaining : range.ArrayLayerCount;
        SetState(range.BaseMipLevel, mipCount, range.BaseArrayLayer, layerCount, state);
    }

    public void SetAll(ResourceState state)
    {
        m_uniformState = state;
        m_states.Clear();
    }

    /// Copies the per subresource states out, leaving the list EMPTY when they are uniform: that
    /// is what a persistent resource stores between frames.
    public void CopyStates(List<ResourceState> outStates)
    {
        ArgumentNullException.ThrowIfNull(outStates);

        outStates.Clear();
        if (m_states.Count == 0)
        {
            return;
        }

        outStates.AddRange(m_states);
    }

    /// Restores from a snapshot. One that does not match this geometry falls back to the uniform
    /// state, because a mismatch means the resource was reallocated at a different size and the
    /// old states describe something that no longer exists.
    public void InitFromStates(List<ResourceState> states, ResourceState uniformFallback)
    {
        ArgumentNullException.ThrowIfNull(states);

        if (states.Count != (int)m_mipCount * (int)m_layerCount)
        {
            m_uniformState = uniformFallback;
            m_states.Clear();
            return;
        }

        m_states.Clear();
        m_states.AddRange(states);
        TryCollapseToUniform();
    }

    private static uint ResolveEnd(uint start, uint count, uint total)
    {
        if ((count == 0) || (count == AllRemaining))
        {
            return total;
        }

        return Base.Min(start + count, total);
    }

    /// Back to the one value the moment every subresource agrees again, so the divergence costs
    /// only as long as it lasts.
    private void TryCollapseToUniform()
    {
        if (m_states.Count == 0)
        {
            return;
        }

        ResourceState first = m_states[0];
        for (int i = 1; i < m_states.Count; i++)
        {
            if (m_states[i] != first)
            {
                return;
            }
        }

        m_uniformState = first;
        m_states.Clear();
    }
}
