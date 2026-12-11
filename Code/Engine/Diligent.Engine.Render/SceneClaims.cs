using System.Collections.Generic;

namespace Diligent.Engine.Render;

/// Claims on something one per scene that several holders may want at once (the view's camera,
/// its fade), each a value. Of the claims held, the highest order wins (a sequence's play begun
/// last), and of equal orders the one claimed last (the shot cut to); when it lets go the next
/// wins. A holder claiming again changes its value and keeps its place. Runtime state only:
/// never saved with the scene.
public sealed class SceneClaims<T>
    where T : struct
{
    private readonly List<Entry> m_entries = [];

    private ulong m_nextSerial = 1;

    /// The winning claim's value; false when none is held.
    public bool Winning(out T value)
    {
        int best = -1;
        for (int i = 0; i < m_entries.Count; i++)
        {
            Entry entry = m_entries[i];
            if ((best < 0)
                || (entry.Order > m_entries[best].Order)
                || ((entry.Order == m_entries[best].Order)
                    && (entry.Serial > m_entries[best].Serial)))
            {
                best = i;
            }
        }

        value = (best >= 0) ? m_entries[best].Value : default;
        return best >= 0;
    }

    public void Claim(object holder, ulong order, T value)
    {
        // Read, modify, WRITE BACK: the Beef walked the list by reference and edited in place,
        // which a C# List does not hand out.
        for (int i = 0; i < m_entries.Count; i++)
        {
            if (m_entries[i].Holder == holder)
            {
                Entry held = m_entries[i];
                held.Order = order;
                held.Value = value;
                m_entries[i] = held;
                return;
            }
        }

        m_entries.Add(new Entry
        {
            Holder = holder,
            Order = order,
            Serial = m_nextSerial++,
            Value = value,
        });
    }

    public void Release(object holder)
    {
        for (int i = 0; i < m_entries.Count; i++)
        {
            if (m_entries[i].Holder == holder)
            {
                m_entries.RemoveAt(i);
                return;
            }
        }
    }

    private struct Entry
    {
        /// Compared, never dereferenced.
        public object? Holder;

        public ulong Order;

        /// When it was claimed.
        public ulong Serial;

        public T Value;
    }
}
