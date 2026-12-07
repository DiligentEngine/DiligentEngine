using System;
using System.Collections.Generic;
using Diligent.RHI;

namespace Diligent.Render;

/// Bind groups keyed by the view that selects one (a history texture, an input stable per size),
/// each remembering the inputs it was built from. A hit needs the key to be the same view (a handle
/// never repeats) and every input to match.
///
/// NOT GENERIC, where the Beef took its slot count as a const generic parameter: the count rides on
/// BindGroupInputs instead, and the reason is written up there.
public sealed class BindGroupCache
{
    private readonly Dictionary<TextureViewHandle, Entry> m_entries = [];

    public int Count => m_entries.Count;

    /// The group built for `key` from exactly `inputs`, or invalid. A group built for `key` from
    /// anything else is forgotten and handed back in `stale` for the caller to destroy (the device
    /// keeps it while a frame in flight uses it).
    public BindGroupHandle Find(TextureViewHandle key, BindGroupInputs inputs,
        out BindGroupHandle stale)
    {
        stale = BindGroupHandle.Invalid;
        if (!key.IsValid)
        {
            return BindGroupHandle.Invalid;
        }

        if (!m_entries.TryGetValue(key, out Entry entry))
        {
            return BindGroupHandle.Invalid;
        }

        if (entry.BindGroup.IsValid && entry.Inputs.Matches(inputs))
        {
            return entry.BindGroup;
        }

        stale = entry.BindGroup;
        _ = m_entries.Remove(key);
        return BindGroupHandle.Invalid;
    }

    public void Store(TextureViewHandle key, BindGroupInputs inputs, BindGroupHandle bindGroup) =>
        m_entries[key] = new Entry { BindGroup = bindGroup, Inputs = inputs };

    /// Every group still held, handed to `destroy`, and the cache emptied.
    public void Release(Action<BindGroupHandle> destroy)
    {
        ArgumentNullException.ThrowIfNull(destroy);

        foreach (Entry entry in m_entries.Values)
        {
            if (entry.BindGroup.IsValid)
            {
                destroy(entry.BindGroup);
            }
        }

        m_entries.Clear();
    }

    private struct Entry
    {
        public BindGroupHandle BindGroup;
        public BindGroupInputs Inputs;
    }
}
