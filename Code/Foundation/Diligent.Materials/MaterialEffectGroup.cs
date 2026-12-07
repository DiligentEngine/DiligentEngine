using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Shaders;

namespace Diligent.Materials;

/// One effect's parameters on a material: a group of its own, apart from the shader's properties
/// and never in the shader's buffer. A material whose shader declares an effect's variant flag
/// carries the effect's group: its parameters' names, types and offsets in the effect's own buffer
/// (the effect block's table), and their values. The effect is active while its gate is above
/// zero, and an active effect turns its flag on; what the effect does is its shader code's, so
/// nothing here knows wind. Overrides address a value as `Effect.Property` (`Wind.Strength`).
public sealed class MaterialEffectGroup
{
    public const uint NoGate = uint.MaxValue;

    private readonly List<MaterialPropertyDef> m_properties = [];
    private readonly List<byte> m_defaults = [];

    /// The effect's (`Wind`).
    public string Name { get; set; } = string.Empty;

    public ShaderFlags Flag { get; set; }

    /// Index into Properties.
    public uint GateIndex { get; set; } = NoGate;

    /// The effect buffer's size, a whole row.
    public uint UniformSize { get; set; }

    /// Offsets in the effect's buffer.
    ///
    /// The Beef kept a parallel list of owned Strings as "STABLE backing for the property name
    /// views", because a def's Name was a view that had to outlive the def. A C# string is a
    /// reference the collector keeps alive, so the backing list is gone and AddProperty has
    /// nothing left to clone.
    public IReadOnlyList<MaterialPropertyDef> Properties => m_properties;

    /// UniformSize bytes: the material's values.
    public List<byte> Defaults => m_defaults;

    /// Whether the effect is on for the material's own defaults.
    public bool IsActiveByDefault => IsActive(CollectionsMarshal.AsSpan(m_defaults));

    /// Declares a parameter.
    public void AddProperty(MaterialPropertyDef property) => m_properties.Add(property);

    /// The index of the named parameter, or -1.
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
        property = (index >= 0) ? m_properties[index] : new MaterialPropertyDef();
        return index >= 0;
    }

    /// Whether the effect is on for these values (the material's defaults or an instance's): its
    /// float gate above zero.
    public bool IsActive(ReadOnlySpan<byte> values)
    {
        if (GateIndex >= (uint)m_properties.Count)
        {
            return false;
        }

        MaterialPropertyDef gate = m_properties[(int)GateIndex];
        if ((gate.Type != MaterialPropertyType.Float)
            || (((int)gate.Offset + sizeof(float)) > values.Length))
        {
            return false;
        }

        return MemoryMarshal.Read<float>(values[(int)gate.Offset..]) > 0.0f;
    }

    /// Replaces other with a copy of this group.
    public void CopyTo(MaterialEffectGroup other)
    {
        ArgumentNullException.ThrowIfNull(other);

        other.Name = Name;
        other.Flag = Flag;
        other.GateIndex = GateIndex;
        other.UniformSize = UniformSize;
        other.m_properties.Clear();
        other.m_properties.AddRange(m_properties);
        other.m_defaults.Clear();
        other.m_defaults.AddRange(m_defaults);
    }
}

/// The material kind of an effect's or a custom shader's property type: the one mapping from the
/// shader tables (Diligent.Shaders) to a material's declared types.
public static class MaterialPropertyTypes
{
    public static MaterialPropertyType Of(ShaderPropertyType type) =>
        type switch
        {
            ShaderPropertyType.Float => MaterialPropertyType.Float,
            ShaderPropertyType.Float2 => MaterialPropertyType.Float2,
            ShaderPropertyType.Float3 => MaterialPropertyType.Float3,
            ShaderPropertyType.Float4 => MaterialPropertyType.Float4,
            ShaderPropertyType.Int => MaterialPropertyType.Int,
            ShaderPropertyType.Color => MaterialPropertyType.Color,
            ShaderPropertyType.ColorHdr => MaterialPropertyType.ColorHdr,
            ShaderPropertyType.Texture => MaterialPropertyType.Texture2D,
            ShaderPropertyType.TextureCube => MaterialPropertyType.TextureCube,
            ShaderPropertyType.Sampler => MaterialPropertyType.Sampler,
            _ => MaterialPropertyType.Float,
        };
}
