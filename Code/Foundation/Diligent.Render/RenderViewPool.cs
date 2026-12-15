using System.Collections.Generic;

namespace Diligent.Render;

/// A per frame pool of views.
///
/// Beginning rewinds it, KEEPING the views and their draw list buffers; acquiring hands out the next
/// one. A view stays valid until the next begin.
///
/// The views are separate objects rather than elements of a list, so growing the pool never
/// invalidates a view somebody has already acquired. The Beef said "the addresses are STABLE"; in
/// C# a reference is stable by construction, and the property the Beef wanted is the same one.
public sealed class RenderViewPool
{
    private readonly List<RenderView> m_views = [];
    private int m_count;

    public int ActiveCount => m_count;

    /// Rewinds the pool, and each view lets go of what it was bound to: a view this frame does
    /// not acquire would otherwise keep last frame's scene alive (its key and debug lists), a
    /// scene gone since among them.
    public void Begin()
    {
        for (int i = 0; i < m_count; i++)
        {
            m_views[i].Unbind();
        }

        m_count = 0;
    }

    /// BORROWED: the pool owns what comes back.
    public RenderView Acquire()
    {
        if (m_count == m_views.Count)
        {
            m_views.Add(new RenderView());
        }

        return m_views[m_count++];
    }

    public RenderView At(int index) => m_views[index];
}
