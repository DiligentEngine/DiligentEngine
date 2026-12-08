using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.Render;

/// The registered renderers, in registration order.
///
/// Each renderer has a dispatch id, its slot here, which producers stamp onto their render data:
/// that is what routes a draw to the renderer that understands its concrete type, even where two
/// renderers share a category. A removed renderer's slot empties and the next registration takes
/// it, so the others keep their ids.
public sealed class RendererRegistry
{
    private readonly List<Renderer> m_unique = [];

    /// By dispatch id; null where a renderer was removed.
    private readonly List<Renderer?> m_byId = [];

    public ReadOnlySpan<Renderer> Unique => CollectionsMarshal.AsSpan(m_unique);

    public int Count => m_unique.Count;

    /// BORROWED: the caller owns the renderer's lifetime.
    public void Register(Renderer? renderer)
    {
        if (renderer == null)
        {
            return;
        }

        foreach (Renderer existing in m_unique)
        {
            if (ReferenceEquals(existing, renderer))
            {
                return;
            }
        }

        int id = m_byId.Count;
        for (int i = 0; i < m_byId.Count; i++)
        {
            if (m_byId[i] == null)
            {
                id = i;
                break;
            }
        }

        if (id == m_byId.Count)
        {
            m_byId.Add(renderer);
        }
        else
        {
            m_byId[id] = renderer;
        }

        renderer.RendererId = (ushort)id;
        m_unique.Add(renderer);
    }

    /// Removes `renderer` (a plugin's, as it unloads). The other renderers keep their ids, so render
    /// data already stamped with them still routes; data stamped with this one's id finds no
    /// renderer until the id is reused.
    public void Unregister(Renderer renderer)
    {
        ArgumentNullException.ThrowIfNull(renderer);

        int index = m_unique.IndexOf(renderer);
        if (index < 0)
        {
            return;
        }

        m_unique.RemoveAt(index);
        m_byId[renderer.RendererId] = null;
    }

    public Renderer? ById(ushort id) => (id < m_byId.Count) ? m_byId[id] : null;
}
