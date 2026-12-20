using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Materials;

/// What a material instance calls back into, which in practice is the material system.
///
/// An INTERFACE so the edge runs one way: the instance knows nothing about the system, and the
/// system depends on the instance. Without it the two would depend on each other, which is a
/// cycle that has to be broken somewhere and this is the honest place.
public interface IMaterialInstanceSink
{
    /// The instance is going away and must be dropped from every list holding it.
    void ReleaseInstance(MaterialInstance instance);
}

/// The shared, immutable material TEMPLATE: a shader, a property list, a pipeline config and the
/// default values.
///
/// It is DATA. The material system reads the property list to infer the GPU bind group layout,
/// which is what lets a new material with a new shader need no renderer change at all. Per use
/// overrides live in a MaterialInstance rather than here, so one template serves every object that
/// shares it.
public sealed class Material
{
    private static long s_nextUid;

    private readonly List<MaterialPropertyDef> m_properties = [];
    private readonly List<byte> m_defaultUniformData = [];
    private readonly List<MaterialEffectGroup> m_effectGroups = [];
    private readonly Dictionary<int, TextureViewHandle> m_defaultTextures = [];
    private readonly Dictionary<int, SamplerHandle> m_defaultSamplers = [];

    /// What keeps each default texture's owner loaded.
    ///
    /// The Beef held a SharedObject per slot and took a reference of its own, released when the
    /// property was set again or the material went. RefCounted and SharedObject were never
    /// ported, because what the count existed for is memory and the collector owns that: holding
    /// the reference here IS keeping the owner loaded, and dropping it from the dictionary is the
    /// release. The third site in the port to retire the count and the third to need nothing in
    /// its place.
    private readonly Dictionary<int, object> m_defaultTextureOwners = [];

    private uint m_uniformDataSize;

    /// Unique per OBJECT.
    ///
    /// A renderer's caches key on THIS, never on the reference: a reloaded material is replaced,
    /// and a cache keyed by identity would otherwise serve the dead material's textures.
    public ulong Uid { get; } = (ulong)Interlocked.Increment(ref s_nextUid);

    public string Name { get; set; } = string.Empty;

    public string ShaderName { get; set; } = string.Empty;

    /// The shader's own programs for the depth like passes (the camera depth prepass, the shadow
    /// maps, the editor's pick), when it has them (a surface shader that moves its vertices or
    /// cuts out with its own alpha); empty is the built-in `shadow_depth` and `pick_ids`.
    public string DepthShaderName { get; set; } = string.Empty;

    public string PickShaderName { get; set; } = string.Empty;

    public ShaderFlags ShaderFlags { get; set; }

    public PipelineConfig Pipeline = new PipelineConfig();

    /// The address modes for this material's texture slots, which the importer wires from the
    /// source asset's sampler. The material system resolves the actual sampler from these when it
    /// builds an instance's bind group.
    public AddressMode SamplerU { get; set; } = AddressMode.Repeat;

    public AddressMode SamplerV { get; set; } = AddressMode.Repeat;

    /// A material with no shader cannot draw anything, which is the one thing that makes it
    /// unusable rather than merely empty.
    public bool IsValid => ShaderName.Length != 0;

    public int PropertyCount => m_properties.Count;

    public uint UniformDataSize => m_uniformDataSize;

    /// The declared properties.
    ///
    /// The Beef handed back a mutable Span over its own list. A def is a value and nothing writes
    /// one back through this, so it is read only here and a caller that wants to change a
    /// declaration goes through AddProperty.
    public ReadOnlySpan<MaterialPropertyDef> Properties =>
        CollectionsMarshal.AsSpan(m_properties);

    public Span<byte> DefaultUniformData => CollectionsMarshal.AsSpan(m_defaultUniformData);

    public int EffectGroupCount => m_effectGroups.Count;

    public ReadOnlySpan<MaterialEffectGroup> EffectGroups =>
        CollectionsMarshal.AsSpan(m_effectGroups);

    public MaterialPropertyDef GetProperty(int index) => m_properties[index];

    /// The index of the named property, or -1.
    public int GetPropertyIndex(string name)
    {
        for (int i = 0; i < m_properties.Count; i++)
        {
            if (string.Equals(m_properties[i].Name, name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    public bool FindProperty(string name, out MaterialPropertyDef property)
    {
        int index = GetPropertyIndex(name);
        if (index < 0)
        {
            property = new MaterialPropertyDef();
            return false;
        }

        property = m_properties[index];
        return true;
    }

    /// Declares a property.
    ///
    /// The Beef CLONED the name into stable backing, because a def's Name was a view and the
    /// caller's string need not have outlived the material. A C# string is a reference, so there
    /// is nothing to clone and no backing list to keep.
    public void AddProperty(MaterialPropertyDef property)
    {
        m_properties.Add(property);

        if (!property.IsUniform)
        {
            return;
        }

        uint end = property.Offset + property.Size;
        if (end <= m_uniformDataSize)
        {
            return;
        }

        // Rounded to constant buffer alignment. The shader side struct is padded to sixteen bytes
        // on every API, and WebGPU VALIDATES the bound range against the struct's size: a sixty
        // byte range under a sixty four byte buffer is rejected outright. The buffer and the
        // binding both use this size, so they agree.
        m_uniformDataSize = CbufferRowSize(end);
    }

    /// Grows the default uniform buffer to fit the declared properties, KEEPING whatever has
    /// already been written: defaults are commonly set between declarations.
    public void AllocateDefaultUniformData()
    {
        if ((m_uniformDataSize == 0) || (m_defaultUniformData.Count >= (int)m_uniformDataSize))
        {
            return;
        }

        // A List grown this way zero fills, where the Beef's Resize left the new bytes undefined
        // and the loop after it cleared them.
        while (m_defaultUniformData.Count < (int)m_uniformDataSize)
        {
            m_defaultUniformData.Add(0);
        }
    }

    public void SetDefaultFloat(string name, float value) => WriteUniform(name, value);

    public void SetDefaultFloat2(string name, Float2 value) => WriteUniform(name, value);

    public void SetDefaultFloat3(string name, Float3 value) => WriteUniform(name, value);

    public void SetDefaultFloat4(string name, Float4 value) => WriteUniform(name, value);

    /// A colour IS a Float4; the name exists so a call site reads as what it means.
    public void SetDefaultColor(string name, Float4 color) => SetDefaultFloat4(name, color);

    /// The texture a property draws with by default. The view belongs to something else (a
    /// texture resource): owner, when given, keeps that loaded while this material draws with it,
    /// and is let go when the property is set again or the material goes. Without one, the caller
    /// keeps the view alive.
    public void SetDefaultTexture(string name, TextureViewHandle texture, object? owner = null)
    {
        int index = GetPropertyIndex(name);
        if ((index < 0) || !m_properties[index].IsTexture)
        {
            return;
        }

        m_defaultTextures[index] = texture;
        _ = m_defaultTextureOwners.Remove(index);
        if (owner != null)
        {
            m_defaultTextureOwners[index] = owner;
        }
    }

    public void SetDefaultSampler(string name, SamplerHandle sampler)
    {
        int index = GetPropertyIndex(name);
        if ((index >= 0) && m_properties[index].IsSampler)
        {
            m_defaultSamplers[index] = sampler;
        }
    }

    public TextureViewHandle GetDefaultTexture(int propertyIndex) =>
        m_defaultTextures.TryGetValue(propertyIndex, out TextureViewHandle texture)
            ? texture
            : TextureViewHandle.Invalid;

    public SamplerHandle GetDefaultSampler(int propertyIndex) =>
        m_defaultSamplers.TryGetValue(propertyIndex, out SamplerHandle sampler)
            ? sampler
            : SamplerHandle.Invalid;

    /// Overlays a raw blob of authored defaults, which is how the resource factory restores what
    /// was cooked. A SHORT blob fills what it can and leaves the rest alone rather than
    /// truncating the buffer.
    public void SetRawDefaultUniformData(ReadOnlySpan<byte> data)
    {
        AllocateDefaultUniformData();
        Span<byte> target = CollectionsMarshal.AsSpan(m_defaultUniformData);
        int count = int.Min(data.Length, target.Length);
        if (count > 0)
        {
            data[..count].CopyTo(target);
        }
    }

    // ---- effect groups ----

    public MaterialEffectGroup GetEffectGroup(int index) => m_effectGroups[index];

    /// The index of the named effect's group, or -1.
    public int FindEffectGroup(string effectName)
    {
        for (int i = 0; i < m_effectGroups.Count; i++)
        {
            if (string.Equals(m_effectGroups[i].Name, effectName, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// Splits `Effect.Property` at its dot. False for a name without one (a shader property's:
    /// HLSL identifiers have no dot, so the dot alone says which set a name addresses).
    public static bool SplitEffectPropertyName(string qualified, out string effect,
        out string property)
    {
        ArgumentNullException.ThrowIfNull(qualified);

        int dot = qualified.IndexOf('.', StringComparison.Ordinal);
        if (dot < 0)
        {
            effect = string.Empty;
            property = string.Empty;
            return false;
        }

        effect = qualified[..dot];
        property = qualified[(dot + 1)..];
        return true;
    }

    /// The parameter `Effect.Property` names, and its group's index; false when the material
    /// carries no such group or the group no such parameter.
    public bool FindEffectProperty(string qualified, out MaterialPropertyDef property,
        out int group)
    {
        property = new MaterialPropertyDef();
        group = -1;
        if (!SplitEffectPropertyName(qualified, out string effect, out string name))
        {
            return false;
        }

        int index = FindEffectGroup(effect);
        if ((index < 0) || !m_effectGroups[index].FindProperty(name, out property))
        {
            return false;
        }

        group = index;
        return true;
    }

    /// Adds an effect's group (replacing one of the same name): its parameters' names, types and
    /// offsets in the effect's buffer, the gate's index and the buffer's size, and the values
    /// (uniformSize bytes; shorter is zero filled). What a material from an asset restores from
    /// its source.
    public void SetEffectGroup(string effectName, ShaderFlags flag, uint gateIndex,
        uint uniformSize, ReadOnlySpan<MaterialPropertyDef> properties, ReadOnlySpan<byte> values)
    {
        MaterialEffectGroup group = new MaterialEffectGroup
        {
            Name = effectName,
            Flag = flag,
            GateIndex = gateIndex,
            UniformSize = CbufferRowSize(uniformSize),
        };

        foreach (MaterialPropertyDef def in properties)
        {
            group.AddProperty(def);
            group.UniformSize = uint.Max(group.UniformSize,
                CbufferRowSize(def.Offset + def.Size));
        }

        for (int i = 0; i < (int)group.UniformSize; i++)
        {
            group.Defaults.Add(0);
        }

        Span<byte> target = CollectionsMarshal.AsSpan(group.Defaults);
        int count = int.Min(values.Length, target.Length);
        if (count > 0)
        {
            values[..count].CopyTo(target);
        }

        int existing = FindEffectGroup(effectName);
        if (existing >= 0)
        {
            m_effectGroups[existing] = group;
        }
        else
        {
            m_effectGroups.Add(group);
        }
    }

    /// Adds an effect's group from the effect's table (the shader system's, from the effect
    /// block), at the effect's defaults: what a material built in code takes from whoever holds
    /// the shader system. An effect takes uniforms only, so every parameter is one.
    public void AddEffectGroup(ShaderEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);

        List<MaterialPropertyDef> defs = [];
        byte[] values = new byte[effect.UniformSize];

        for (int i = 0; i < effect.Properties.Count; i++)
        {
            ShaderProperty property = effect.Properties[i];
            MaterialPropertyDef def = new MaterialPropertyDef
            {
                Name = property.Name,
                Type = MaterialPropertyTypes.Of(property.Type),
                Binding = (uint)i,
                Offset = property.Offset,
                Size = property.Size,
            };

            defs.Add(def);
            if ((property.Size == 0)
                || (((int)property.Offset + (int)property.Size) > values.Length))
            {
                continue;
            }

            if (property.Type == ShaderPropertyType.Int)
            {
                // An int as the shader reads it.
                MemoryMarshal.Write(values.AsSpan((int)property.Offset), (int)property.Value.X);
            }
            else
            {
                Span<float> components =
                [
                    property.Value.X, property.Value.Y, property.Value.Z, property.Value.W,
                ];
                ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(components);
                bytes[..int.Min((int)property.Size, bytes.Length)]
                    .CopyTo(values.AsSpan((int)property.Offset));
            }
        }

        SetEffectGroup(effect.Name, effect.Flag, effect.GateIndex, effect.UniformSize,
            CollectionsMarshal.AsSpan(defs), values);
    }

    /// Adds the group of every effect in effects whose flag vertexVariants declares (the variants
    /// line of the material's shader's vertex stage), and drops any group whose effect the shader
    /// no longer declares. A group already carried keeps the values whose name, type and size
    /// still fit (an effect's table may have grown since it was saved).
    public void AdoptDeclaredEffects(ReadOnlySpan<ShaderEffect> effects,
        ShaderFlags vertexVariants)
    {
        List<MaterialEffectGroup> kept = [];
        foreach (ShaderEffect effect in effects)
        {
            if (!vertexVariants.HasFlag(effect.Flag))
            {
                continue;
            }

            MaterialEffectGroup? previous = null;
            int old = FindEffectGroup(effect.Name);
            if (old >= 0)
            {
                previous = m_effectGroups[old];
                m_effectGroups.RemoveAt(old);
            }

            AddEffectGroup(effect);
            MaterialEffectGroup fresh = m_effectGroups[^1];
            m_effectGroups.RemoveAt(m_effectGroups.Count - 1);

            if (previous != null)
            {
                Span<byte> target = CollectionsMarshal.AsSpan(fresh.Defaults);
                ReadOnlySpan<byte> source = CollectionsMarshal.AsSpan(previous.Defaults);
                foreach (MaterialPropertyDef def in fresh.Properties)
                {
                    if (previous.FindProperty(def.Name, out MaterialPropertyDef was)
                        && (was.Type == def.Type) && (was.Size == def.Size)
                        && (((int)was.Offset + (int)was.Size) <= source.Length)
                        && (((int)def.Offset + (int)def.Size) <= target.Length))
                    {
                        source.Slice((int)was.Offset, (int)def.Size)
                            .CopyTo(target[(int)def.Offset..]);
                    }
                }
            }

            kept.Add(fresh);
        }

        m_effectGroups.Clear();
        m_effectGroups.AddRange(kept);
    }

    /// A copy of this material, with its own uid: its shader, pipeline state, properties, values,
    /// effect groups, textures and samplers (the views and samplers shared, borrowed as the
    /// original's are). For a caller that draws a variant without touching the shared material
    /// (the import preview drawing it without a texture the import leaves out).
    public Material Clone()
    {
        Material copy = new Material
        {
            SamplerU = SamplerU,
            SamplerV = SamplerV,
            Name = Name,
            ShaderName = ShaderName,
            DepthShaderName = DepthShaderName,
            PickShaderName = PickShaderName,
            ShaderFlags = ShaderFlags,
            Pipeline = Pipeline,
        };

        // The Beef re-pointed the copy's pipeline shader name here, comparing the two views'
        // POINTERS to see whether the config was naming this material's own name storage, which
        // the copy would outlive. A C# string is a reference the collector keeps alive, so the
        // copied config already names a string that lives as long as anything holds it and there
        // is nothing to repair.
        foreach (MaterialPropertyDef property in m_properties)
        {
            copy.AddProperty(property);
        }

        copy.AllocateDefaultUniformData();
        copy.SetRawDefaultUniformData(CollectionsMarshal.AsSpan(m_defaultUniformData));

        foreach (MaterialEffectGroup group in m_effectGroups)
        {
            copy.SetEffectGroup(group.Name, group.Flag, group.GateIndex, group.UniformSize,
                CollectionsMarshal.AsSpan((List<MaterialPropertyDef>)group.Properties),
                CollectionsMarshal.AsSpan(group.Defaults));
        }

        foreach (KeyValuePair<int, TextureViewHandle> entry in m_defaultTextures)
        {
            copy.m_defaultTextures[entry.Key] = entry.Value;
        }

        // The copy draws with the same views, so it holds their owners too.
        foreach (KeyValuePair<int, object> entry in m_defaultTextureOwners)
        {
            copy.m_defaultTextureOwners[entry.Key] = entry.Value;
        }

        foreach (KeyValuePair<int, SamplerHandle> entry in m_defaultSamplers)
        {
            copy.m_defaultSamplers[entry.Key] = entry.Value;
        }

        return copy;
    }

    public void ClearEffectGroups() => m_effectGroups.Clear();

    private static uint CbufferRowSize(uint bytes) => (bytes + 15) & ~15u;

    /// Writes into the default buffer, and does NOTHING when the property is unknown, is not a
    /// uniform, or would not fit. Silence is right here: defaults are set by importers walking
    /// whatever a source file happened to declare, and a property the shader does not have is a
    /// source file being generous, not an error. An `Effect.Property` name writes its group's
    /// values.
    /// A uniform property's declaration and its default value, by name as the material editor
    /// shows it (`Roughness`, an effect's `Wind.Strength`). The value fills `value` from x, the
    /// rest left zero (a float in x, a Float2 in x and y). False for a name the material does not
    /// have, a texture or a sampler, or a default not written yet.
    public bool FindUniformDefault(string name, out MaterialPropertyDef property, out Float4 value)
    {
        value = default;
        ReadOnlySpan<byte> source;
        if (FindEffectProperty(name, out property, out int group))
        {
            source = CollectionsMarshal.AsSpan(m_effectGroups[group].Defaults);
        }
        else if (FindProperty(name, out property) && property.IsUniform)
        {
            source = CollectionsMarshal.AsSpan(m_defaultUniformData);
        }
        else
        {
            return false;
        }

        int size = System.Math.Min((int)property.Size, Unsafe.SizeOf<Float4>());
        if (((int)property.Offset + size) > source.Length)
        {
            return false;
        }

        Span<byte> bytes = MemoryMarshal.AsBytes(new Span<Float4>(ref value));
        source.Slice((int)property.Offset, size).CopyTo(bytes);
        return true;
    }

    private void WriteUniform<T>(string name, T value)
        where T : unmanaged
    {
        int size = Unsafe.SizeOf<T>();

        if (FindEffectProperty(name, out MaterialPropertyDef effect, out int group))
        {
            Span<byte> values = CollectionsMarshal.AsSpan(m_effectGroups[group].Defaults);
            if ((size <= (int)effect.Size) && (((int)effect.Offset + size) <= values.Length))
            {
                MemoryMarshal.Write(values[(int)effect.Offset..], in value);
            }

            return;
        }

        int index = GetPropertyIndex(name);
        if (index < 0)
        {
            return;
        }

        MaterialPropertyDef def = m_properties[index];
        Span<byte> target = CollectionsMarshal.AsSpan(m_defaultUniformData);
        if (!def.IsUniform || (((int)def.Offset + size) > target.Length))
        {
            return;
        }

        MemoryMarshal.Write(target[(int)def.Offset..], in value);
    }
}
