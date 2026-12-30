using System;
using System.Collections.Generic;
using Diligent.RHI;

namespace Diligent.RenderGraph;

/// Keeps GPU textures alive between frames so the transient resources can reuse them.
///
/// A graph rebuilt every frame would otherwise create and destroy the same handful of targets
/// forever, which thrashes the allocator for no reason. Matching is by the EXACT descriptor, since
/// a target that differs in any of it is a different target, and an entry nothing has asked for in
/// a few frames is let go.
///
/// IDisposable where the Beef had a destructor: the pool holds GPU textures nothing else knows
/// about, and the graph that owns it disposes it.
public sealed class TransientTexturePool : IDisposable
{
    private readonly IDevice m_device;
    private readonly List<PooledTexture> m_pool = [];

    public TransientTexturePool(IDevice device)
    {
        m_device = device;
    }

    /// How long an unwanted entry is kept. A few frames, because a resolution or a quality change
    /// makes several targets briefly unwanted and then wanted again.
    public int MaxUnusedFrames { get; set; } = 4;

    public int Count => m_pool.Count;

    /// Takes a matching texture out of the pool.
    ///
    /// The GENERATION comes back with it, which is the physical texture's identity: a consumer
    /// caching anything over the view keys on that rather than on the view's address, since a
    /// freed address comes back attached to something else.
    public bool TryAcquire(TextureDesc desc, out TextureHandle outTexture,
        out TextureViewHandle outView, out ulong outGeneration)
    {
        for (int i = 0; i < m_pool.Count; i++)
        {
            if (!DescriptorsMatch(m_pool[i].Desc, desc))
            {
                continue;
            }

            outTexture = m_pool[i].Texture;
            outView = m_pool[i].View;
            outGeneration = m_pool[i].Generation;
            m_pool.RemoveAt(i);
            return true;
        }

        outTexture = TextureHandle.Invalid;
        outView = TextureViewHandle.Invalid;
        outGeneration = 0;
        return false;
    }

    public void ReturnToPool(TextureDesc desc, TextureHandle texture, TextureViewHandle view,
        ulong generation) =>
        m_pool.Add(new PooledTexture(desc, texture, view, generation));

    /// Ages the pool, freeing whatever has gone unwanted for too long.
    public void EndFrame()
    {
        for (int i = m_pool.Count - 1; i >= 0; i--)
        {
            PooledTexture entry = m_pool[i];
            entry.UnusedFrames++;
            m_pool[i] = entry;

            if (entry.UnusedFrames <= MaxUnusedFrames)
            {
                continue;
            }

            Destroy(entry);
            m_pool.RemoveAt(i);
        }
    }

    public void DestroyAll()
    {
        foreach (PooledTexture entry in m_pool)
        {
            Destroy(entry);
        }

        m_pool.Clear();
    }

    public void Dispose() => DestroyAll();

    /// EXACT: anything that differs is a different target, and handing back a near miss silently
    /// gives a pass a target of the wrong shape.
    private static bool DescriptorsMatch(TextureDesc a, TextureDesc b) =>
        (a.Dimension == b.Dimension) && (a.Format == b.Format) && (a.Width == b.Width)
        && (a.Height == b.Height) && (a.Depth == b.Depth)
        && (a.ArrayLayerCount == b.ArrayLayerCount) && (a.MipLevelCount == b.MipLevelCount)
        && (a.SampleCount == b.SampleCount) && (a.Usage == b.Usage)
        && (a.AlternateViewFormat == b.AlternateViewFormat);

    private void Destroy(PooledTexture entry)
    {
        TextureViewHandle view = entry.View;
        TextureHandle texture = entry.Texture;
        if (view.IsValid)
        {
            m_device.DestroyTextureView(ref view);
        }

        if (texture.IsValid)
        {
            m_device.DestroyTexture(ref texture);
        }
    }
}
