using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Materials;
using Diligent.RHI;

namespace Diligent.Render;

/// The constants of many materials in ONE storage buffer, an entry each, with a bind group per set
/// of textures rather than per material.
///
/// A draw binds a group for its material's textures and each of its instances names its material's
/// entry (ShaderFlags.MaterialTable), so instances of materials that differ only in their values
/// share a draw. Plain storage and instancing: it asks nothing of a backend without bindless
/// textures, and a material with textures of its own still draws alone.
///
/// An entry belongs to a MaterialInstance, so an object's own property overrides have one too.
internal sealed class MaterialTable : IDisposable
{
    /// An entry's bytes: forward.ps.hlsl's MaterialConstants, its Material block.
    private const uint EntrySize = 64;

    private const uint FirstCapacity = 256;

    /// The maps forward.ps.hlsl declares, at t0 on; the table takes the register after them.
    private const uint TextureCount = 5;

    private readonly IDevice m_device;
    private readonly MaterialSystem m_materials;
    private readonly uint m_framesInFlight;
    private readonly Dictionary<MaterialInstance, Entry> m_entries = [];
    private readonly Dictionary<TextureSet, Group> m_groups = [];

    /// Entries given up, with the frame it happened in: a frame in flight may still read one.
    private readonly Queue<(uint Index, uint Frame)> m_free = [];

    private readonly List<BindGroupEntry> m_bindings = [];
    private readonly List<TextureSet> m_stale = [];

    /// What the buffer holds, kept to fill a larger one.
    private byte[] m_values = [];
    private BufferHandle m_buffer = BufferHandle.Invalid;
    private BindGroupLayoutHandle m_layout = BindGroupLayoutHandle.Invalid;
    private uint m_capacity;
    private uint m_used;

    /// The bytes written since the last Flush.
    private int m_dirtyFirst = int.MaxValue;
    private int m_dirtyEnd;

    public MaterialTable(IDevice device, MaterialSystem materials, uint framesInFlight)
    {
        m_device = device;
        m_materials = materials;
        m_framesInFlight = framesInFlight;
    }

    /// Changes when the buffer grew, which let go of every group handed out before.
    public uint Generation { get; private set; }

    /// Set two's layout for a draw from the table.
    public BindGroupLayoutHandle Layout => m_layout;

    /// Whether the forward draw of `material` under `config` can read the table: the engine's PBR
    /// program over the block and maps it declares, with no effect group's buffer beside them.
    public static bool Serves(Material material, in PipelineConfig config)
    {
        if (!string.Equals(config.ShaderName, "forward", StringComparison.Ordinal)
            || (material.EffectGroupCount != 0)
            || (((material.UniformDataSize + 15u) & ~15u) != EntrySize))
        {
            return false;
        }

        uint textures = 0;
        uint samplers = 0;
        foreach (MaterialPropertyDef property in material.Properties)
        {
            if (property.Type == MaterialPropertyType.Texture2D)
            {
                textures++;
            }
            else if (property.IsSampler)
            {
                samplers++;
            }
            else if (property.IsTexture)
            {
                return false;
            }
        }

        return (textures == TextureCount) && (samplers == 1);
    }

    /// Makes room for `more` new entries, so that none of the TryUse calls for them has to grow
    /// the buffer, which lets go of every group handed out before.
    public void Reserve(uint more)
    {
        uint wanted = (uint)m_entries.Count + (uint)m_free.Count + more;
        if (m_buffer.IsValid && (wanted <= m_capacity))
        {
            return;
        }

        uint capacity = System.Math.Max(FirstCapacity, m_capacity);
        while (capacity < wanted)
        {
            capacity *= 2;
        }

        BufferDesc desc = new BufferDesc
        {
            Size = capacity * (ulong)EntrySize,
            Usage = BufferUsage.StorageRead | BufferUsage.CopyDst,
            Memory = MemoryLocation.CpuToGpu,
            Label = "material.table",
        };

        if (!m_device.CreateBuffer(desc).TryGetValue(out BufferHandle buffer))
        {
            return;
        }

        // The device keeps the old buffer and its groups while a frame in flight uses them.
        DestroyGroups();
        if (m_buffer.IsValid)
        {
            m_device.DestroyBuffer(ref m_buffer);
        }

        m_buffer = buffer;
        m_capacity = capacity;
        Generation++;
        Array.Resize(ref m_values, (int)(capacity * EntrySize));
        MarkDirty(0, (int)(m_used * EntrySize));
    }

    /// The entry of `instance`, brought up to date, and the group for its textures. False when the
    /// table cannot take it: it draws with its own group then.
    public bool TryUse(MaterialInstance instance, uint frame, out uint index,
        out BindGroupHandle group)
    {
        index = 0;
        group = BindGroupHandle.Invalid;
        if (!m_buffer.IsValid || !EnsureLayout())
        {
            return false;
        }

        if (!m_entries.TryGetValue(instance, out Entry? entry))
        {
            if (!TakeIndex(frame, out uint taken))
            {
                return false;
            }

            entry = new Entry { Index = taken };
            m_entries[instance] = entry;
        }

        if (!entry.Written || (entry.UniformVersion != instance.UniformVersion))
        {
            int at = (int)(entry.Index * EntrySize);
            MaterialUniforms.EncodeForGpu(instance.Material.Properties, instance.UniformData,
                m_values.AsSpan(at, (int)EntrySize));
            MarkDirty(at, at + (int)EntrySize);
            entry.UniformVersion = instance.UniformVersion;
            entry.Written = true;
        }

        if ((entry.Group == null) || !entry.Group.Handle.IsValid
            || (entry.BindingVersion != instance.BindingVersion))
        {
            entry.Group = GroupFor(instance);
            entry.BindingVersion = instance.BindingVersion;
            if (entry.Group == null)
            {
                return false;
            }
        }

        entry.Group.LastFrame = frame;
        index = entry.Index;
        group = entry.Group.Handle;
        return true;
    }

    /// Sends what TryUse wrote to the buffer, before anything that reads it is submitted.
    public unsafe void Flush()
    {
        if ((m_dirtyFirst >= m_dirtyEnd) || !m_buffer.IsValid)
        {
            return;
        }

        byte* mapped = (byte*)m_device.Map(m_buffer);
        if (mapped == null)
        {
            return;
        }

        int length = m_dirtyEnd - m_dirtyFirst;
        m_values.AsSpan(m_dirtyFirst, length)
            .CopyTo(new Span<byte>(mapped + m_dirtyFirst, length));
        m_device.FlushRange(m_buffer, (ulong)m_dirtyFirst, (ulong)length);
        m_device.Unmap(m_buffer);
        m_dirtyFirst = int.MaxValue;
        m_dirtyEnd = 0;
    }

    /// Gives up an instance's entry: the instance is going.
    public void Forget(MaterialInstance instance, uint frame)
    {
        if (m_entries.Remove(instance, out Entry? entry))
        {
            m_free.Enqueue((entry.Index, frame));
        }
    }

    /// Destroys the groups no draw has used for `keepFrames`, which would otherwise hold their
    /// textures' views for good.
    public void Prune(uint frame, uint keepFrames)
    {
        m_stale.Clear();
        foreach (KeyValuePair<TextureSet, Group> pair in m_groups)
        {
            if ((frame - pair.Value.LastFrame) > keepFrames)
            {
                m_stale.Add(pair.Key);
            }
        }

        foreach (TextureSet key in m_stale)
        {
            m_device.DestroyBindGroup(ref m_groups[key].Handle);
            _ = m_groups.Remove(key);
        }
    }

    public void Dispose()
    {
        DestroyGroups();
        m_entries.Clear();
        m_free.Clear();
        m_capacity = 0;
        m_used = 0;
        if (m_buffer.IsValid)
        {
            m_device.DestroyBuffer(ref m_buffer);
        }

        if (m_layout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_layout);
        }
    }

    private bool TakeIndex(uint frame, out uint index)
    {
        if (m_free.TryPeek(out (uint Index, uint Frame) free)
            && ((frame - free.Frame) > m_framesInFlight))
        {
            _ = m_free.Dequeue();
            index = free.Index;
            return true;
        }

        index = m_used;
        if (m_used >= m_capacity)
        {
            return false;
        }

        m_used++;
        return true;
    }

    private void MarkDirty(int first, int end)
    {
        m_dirtyFirst = System.Math.Min(m_dirtyFirst, first);
        m_dirtyEnd = System.Math.Max(m_dirtyEnd, end);
    }

    private bool EnsureLayout()
    {
        if (m_layout.IsValid)
        {
            return true;
        }

        BindGroupLayoutEntry[] entries = new BindGroupLayoutEntry[TextureCount + 2];
        for (uint t = 0; t < TextureCount; t++)
        {
            entries[t] = BindGroupLayoutEntry.SampledTexture(t, ShaderStage.Fragment);
        }

        entries[TextureCount] = BindGroupLayoutEntry.StorageBuffer(TextureCount,
            ShaderStage.Fragment, true, EntrySize);
        entries[TextureCount + 1] = BindGroupLayoutEntry.Sampler(0, ShaderStage.Fragment);

        BindGroupLayoutDesc desc = new BindGroupLayoutDesc { Entries = entries };
        return m_device.CreateBindGroupLayout(desc).TryGetValue(out m_layout);
    }

    private Group? GroupFor(MaterialInstance instance)
    {
        m_bindings.Clear();
        m_materials.AppendTextureEntries(instance, m_bindings);
        if (m_bindings.Count != (int)TextureCount + 1)
        {
            return null;
        }

        // The maps in their registers' order, then the sampler, wherever it was declared.
        Span<ulong> maps = stackalloc ulong[(int)TextureCount];
        BindGroupEntry[] entries = new BindGroupEntry[TextureCount + 2];
        int at = 0;
        foreach (BindGroupEntry binding in m_bindings)
        {
            if (binding.Sampler.IsValid)
            {
                entries[TextureCount + 1] = binding;
                continue;
            }

            if (at == (int)TextureCount)
            {
                return null;
            }

            maps[at] = binding.TextureView.Key;
            entries[at++] = binding;
        }

        TextureSet key = new TextureSet(maps[0], maps[1], maps[2], maps[3], maps[4],
            entries[TextureCount + 1].Sampler.Key);
        if (m_groups.TryGetValue(key, out Group? existing))
        {
            return existing;
        }

        entries[TextureCount] = BindGroupEntry.BufferEntry(m_buffer, 0,
            m_capacity * (ulong)EntrySize);
        BindGroupDesc desc = new BindGroupDesc { Layout = m_layout, Entries = entries };
        if (!m_device.CreateBindGroup(desc).TryGetValue(out BindGroupHandle handle))
        {
            return null;
        }

        Group group = new Group { Handle = handle };
        m_groups[key] = group;
        return group;
    }

    private void DestroyGroups()
    {
        foreach (Group group in m_groups.Values)
        {
            // An entry that holds it sees the handle gone and asks for another.
            m_device.DestroyBindGroup(ref group.Handle);
        }

        m_groups.Clear();
    }

    private readonly record struct TextureSet(ulong Map0, ulong Map1, ulong Map2, ulong Map3,
        ulong Map4, ulong Sampler);

    private sealed class Entry
    {
        public uint Index;
        public uint UniformVersion;
        public uint BindingVersion;
        public bool Written;
        public Group? Group;
    }

    private sealed class Group
    {
        public BindGroupHandle Handle = BindGroupHandle.Invalid;
        public uint LastFrame;
    }
}
