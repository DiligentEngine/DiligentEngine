using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Core.Serialization;

namespace Diligent.Editor.Scene;

/// What an inspector source showed at its last look, as the bytes its data serializes to. A source
/// the inspector looks at every frame (its data may change under it: an undo, a simulation) tells
/// the grid only when Take finds the bytes moved, so a frame where nothing moved costs the grid no
/// layout.
public sealed class ShownState
{
    private readonly List<byte> m_seen = [];
    private bool m_looked;

    /// Whether what `write` serializes differs from the last look, remembering it. The first look
    /// returns true.
    public bool Take(Action<ISerializer> write)
    {
        ArgumentNullException.ThrowIfNull(write);

        MemoryStream buffer = new MemoryStream();
        BinarySerializer ar = new BinarySerializer(buffer, SerializeMode.Write);
        write(ar);

        ReadOnlySpan<byte> now = buffer.Bytes;
        bool same = m_looked && (now.Length == m_seen.Count);
        for (int i = 0; same && (i < now.Length); i++)
        {
            same = now[i] == m_seen[i];
        }

        if (same)
        {
            return false;
        }

        m_seen.Clear();
        m_seen.AddRange(now);
        m_looked = true;
        return true;
    }
}
