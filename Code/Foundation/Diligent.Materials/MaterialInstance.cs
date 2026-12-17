using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;

namespace Diligent.Materials;

/// A per use copy of a material's properties, with overrides and dirty tracking.
///
/// A setter writes into the override buffer and flips a dirty flag, so the system's per frame work
/// is proportional to what actually changed rather than to how many instances exist.
///
/// DISPOSE IT. The Beef told its sink in a destructor; a C# finalizer runs on another thread at an
/// unspecified time and may not touch other managed objects, so telling the sink from one would be
/// a race against the system's own lists. The instance is IDisposable and its owner disposes it,
/// which is the same rule decision 14 set for every other type whose death does something.
///
/// THE MATERIAL IS BORROWED, and the Beef's note here listed two things a reference counted
/// material would have given for free. One of them now comes for free and one still does not.
///
/// - The material cannot be freed under the instance. This field is a strong reference, so a
///   material reloaded away stays alive while any instance still points at it. That half is the
///   collector's and needs nothing.
/// - The GPU side is still owed. A reload mints a new uid, so comparing a cached uid against the
///   handle's current product is the stale signal; and the manager must not free the old product
///   until the frame's prune has run DetachBindGroup AND DetachUniformBuffer and handed both to
///   deferred retirement. Detaching only the bind group leaves the buffer's memory bound, which
///   is what a validating backend reports on every material hot reload. The collector has no
///   opinion about GPU memory, so this part is unchanged.
///
/// Nothing consumes this yet, so nothing is wrong today. It is written down because the
/// alternative is finding it out when the renderer lands.
public sealed class MaterialInstance : IDisposable
{
    private readonly Material m_material;
    private readonly List<byte> m_uniformData = [];
    private readonly Dictionary<int, TextureViewHandle> m_textures = [];
    private readonly Dictionary<int, SamplerHandle> m_samplers = [];

    /// The values per effect group this instance draws with (its overrides over the material's).
    private readonly List<List<byte>> m_effectData = [];

    private IMaterialInstanceSink? m_sink;
    private PropertyOverrideMask m_overrides;
    private BindGroupLayoutHandle m_bindGroupLayout;
    private bool m_disposed;

    // Both start dirty: an instance that has never been prepared has nothing on the GPU, which is
    // exactly what dirty means.
    private bool m_uniformDirty = true;
    private bool m_bindGroupDirty = true;
    private MaterialTableSlot m_table = new MaterialTableSlot();

    public MaterialInstance(Material material)
    {
        ArgumentNullException.ThrowIfNull(material);

        m_material = material;

        // Each effect group's values, which this instance may override apart from the shader's
        // buffer (`Wind.Strength`).
        foreach (MaterialEffectGroup group in material.EffectGroups)
        {
            m_effectData.Add([.. group.Defaults]);
        }

        if (material.UniformDataSize == 0)
        {
            return;
        }

        // Seeded from the material's defaults, so an instance that overrides nothing still draws
        // what the material says it should.
        ReadOnlySpan<byte> defaults = material.DefaultUniformData;
        for (int i = 0; i < (int)material.UniformDataSize; i++)
        {
            m_uniformData.Add((i < defaults.Length) ? defaults[i] : (byte)0);
        }
    }

    public Material Material => m_material;

    /// The instance's own buffer, or the material's defaults when it has none: a material with no
    /// uniforms gives every instance an empty one, and there is nothing to copy.
    public Span<byte> UniformData =>
        (m_uniformData.Count != 0)
            ? CollectionsMarshal.AsSpan(m_uniformData)
            : m_material.DefaultUniformData;

    public bool IsUniformDirty => m_uniformDirty;

    public bool IsBindGroupDirty => m_bindGroupDirty;

    /// Moves with every change of a value, texture or sampler: what was made from the instance is
    /// out of date when its revision is not this one.
    public uint Revision { get; private set; } = 1;

    /// The layout the system inferred, which pipeline creation needs.
    public BindGroupLayoutHandle BindGroupLayout => m_bindGroupLayout;

    // ---- setters ----

    public void SetFloat(string name, float value) => WriteUniform(name, value);

    public void SetFloat2(string name, Float2 value) => WriteUniform(name, value);

    public void SetFloat3(string name, Float3 value) => WriteUniform(name, value);

    public void SetFloat4(string name, Float4 value) => WriteUniform(name, value);

    public void SetColor(string name, Float4 color) => SetFloat4(name, color);

    public void SetTexture(string name, TextureViewHandle texture)
    {
        int index = m_material.GetPropertyIndex(name);
        if ((index < 0) || !m_material.GetProperty(index).IsTexture)
        {
            return;
        }

        m_textures[index] = texture;
        m_overrides.Set(index);
        MarkBindGroupDirty();
    }

    public void SetSampler(string name, SamplerHandle sampler)
    {
        int index = m_material.GetPropertyIndex(name);
        if ((index < 0) || !m_material.GetProperty(index).IsSampler)
        {
            return;
        }

        m_samplers[index] = sampler;
        m_overrides.Set(index);
        MarkBindGroupDirty();
    }

    // ---- effective values: the override, else the material's default ----

    public TextureViewHandle GetTexture(int propertyIndex) =>
        (m_overrides.IsSet(propertyIndex)
            && m_textures.TryGetValue(propertyIndex, out TextureViewHandle texture))
            ? texture
            : m_material.GetDefaultTexture(propertyIndex);

    public SamplerHandle GetSampler(int propertyIndex) =>
        (m_overrides.IsSet(propertyIndex)
            && m_samplers.TryGetValue(propertyIndex, out SamplerHandle sampler))
            ? sampler
            : m_material.GetDefaultSampler(propertyIndex);

    public bool IsOverridden(int propertyIndex) => m_overrides.IsSet(propertyIndex);

    /// The values of the material's effect group groupIndex this instance draws with (its
    /// overrides over the material's).
    public Span<byte> EffectData(int groupIndex)
    {
        if (groupIndex < m_effectData.Count)
        {
            return CollectionsMarshal.AsSpan(m_effectData[groupIndex]);
        }

        if (groupIndex < m_material.EffectGroupCount)
        {
            return CollectionsMarshal.AsSpan(m_material.GetEffectGroup(groupIndex).Defaults);
        }

        return default;
    }

    /// Every effect group back to the material's values.
    public void ResetEffects()
    {
        bool changed = false;
        for (int g = 0; (g < m_effectData.Count) && (g < m_material.EffectGroupCount); g++)
        {
            ReadOnlySpan<byte> defaults =
                CollectionsMarshal.AsSpan(m_material.GetEffectGroup(g).Defaults);
            Span<byte> target = CollectionsMarshal.AsSpan(m_effectData[g]);
            if ((target.Length == defaults.Length) && (defaults.Length > 0))
            {
                defaults.CopyTo(target);
                changed = true;
            }
        }

        if (changed)
        {
            MarkUniformDirty();
        }
    }

    /// Drops one override, so the property reads the material's default again.
    public void ResetProperty(string name)
    {
        if (m_material.FindEffectProperty(name, out MaterialPropertyDef effect, out int group))
        {
            ReadOnlySpan<byte> defaults =
                CollectionsMarshal.AsSpan(m_material.GetEffectGroup(group).Defaults);
            int end = (int)(effect.Offset + effect.Size);
            if (group < m_effectData.Count)
            {
                Span<byte> target = CollectionsMarshal.AsSpan(m_effectData[group]);
                if ((end <= target.Length) && (end <= defaults.Length))
                {
                    defaults.Slice((int)effect.Offset, (int)effect.Size)
                        .CopyTo(target[(int)effect.Offset..]);
                    MarkUniformDirty();
                }
            }

            return;
        }

        int index = m_material.GetPropertyIndex(name);
        if (index < 0)
        {
            return;
        }

        MaterialPropertyDef def = m_material.GetProperty(index);
        int extent = (int)(def.Offset + def.Size);
        if (def.IsUniform && (m_uniformData.Count >= extent))
        {
            ReadOnlySpan<byte> defaults = m_material.DefaultUniformData;
            if (defaults.Length >= extent)
            {
                defaults.Slice((int)def.Offset, (int)def.Size)
                    .CopyTo(CollectionsMarshal.AsSpan(m_uniformData)[(int)def.Offset..]);
            }

            MarkUniformDirty();
        }
        else if (def.IsTexture)
        {
            _ = m_textures.Remove(index);
            MarkBindGroupDirty();
        }
        else if (def.IsSampler)
        {
            _ = m_samplers.Remove(index);
            MarkBindGroupDirty();
        }

        m_overrides.Clear(index);
    }

    // ---- dirty state, driven by the material system ----

    public void ClearUniformDirty() => m_uniformDirty = false;

    public void ClearBindGroupDirty() => m_bindGroupDirty = false;

    public void MarkUniformDirty()
    {
        Revision++;
        m_uniformDirty = true;
    }

    public void MarkBindGroupDirty()
    {
        Revision++;
        m_bindGroupDirty = true;
    }

    // ---- wiring, used only by the renderer that draws with the instance ----

    public ref MaterialTableSlot Table => ref m_table;

    // ---- wiring, used only by the material system ----

    public void SetSink(IMaterialInstanceSink? sink) => m_sink = sink;

    public void SetBindGroupLayout(BindGroupLayoutHandle layout) => m_bindGroupLayout = layout;

    /// Tells the sink to drop this instance, which is what the Beef's destructor did.
    ///
    /// Disposing twice is nothing: the sink hears once, so a system that disposes its instances
    /// and an owner that disposes the same one do not fight.
    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;
        m_sink?.ReleaseInstance(this);
        m_sink = null;
    }

    private void WriteUniform<T>(string name, T value)
        where T : unmanaged
    {
        int size = Unsafe.SizeOf<T>();

        // `Effect.Property`: a value of an effect group, in its own buffer.
        if (m_material.FindEffectProperty(name, out MaterialPropertyDef effect, out int group))
        {
            if ((group < m_effectData.Count) && ((uint)size <= effect.Size))
            {
                Span<byte> values = CollectionsMarshal.AsSpan(m_effectData[group]);
                if (((int)effect.Offset + size) <= values.Length)
                {
                    MemoryMarshal.Write(values[(int)effect.Offset..], in value);
                    MarkUniformDirty();
                }
            }

            return;
        }

        int index = m_material.GetPropertyIndex(name);
        if (index < 0)
        {
            return;
        }

        MaterialPropertyDef def = m_material.GetProperty(index);

        // Never wider than the property: a Float4 written to a float would spill into the next.
        if (!def.IsUniform || ((uint)size > def.Size)
            || (m_uniformData.Count < ((int)def.Offset + size)))
        {
            return;
        }

        MemoryMarshal.Write(CollectionsMarshal.AsSpan(m_uniformData)[(int)def.Offset..],
            in value);
        m_overrides.Set(index);
        MarkUniformDirty();
    }
}
