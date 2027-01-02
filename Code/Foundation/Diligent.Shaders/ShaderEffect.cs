namespace Diligent.Shaders;

using global::System;
using global::System.Collections.Generic;
using global::System.Globalization;
using global::System.Runtime.InteropServices;

/// An effect's table: what its "effect Name : FLAG { ... }" block declares, laid out as its
/// cbuffer is. A material whose shader declares the effect's flag carries these values as a
/// group of their own; the effect is active while its gate is above zero, and an active
/// effect turns its flag on.
public sealed class ShaderEffect
{
    /// The cbuffer's name, and the Name.Property a material addresses.
    public string Name { get; set; } = string.Empty;

    /// The variant the effect's code is compiled in.
    public ShaderFlags Flag { get; set; } = ShaderFlags.None;

    /// Uniforms only, in declaration order.
    public List<ShaderProperty> Properties { get; } = [];

    /// The property marked (gate), or ShaderProperties.NoEffectGate.
    public uint GateIndex { get; set; } = ShaderProperties.NoEffectGate;

    /// The cbuffer's size.
    public uint UniformSize { get; set; }

    public ShaderProperty? Gate =>
        (GateIndex < (uint)Properties.Count) ? Properties[(int)GateIndex] : null;

    public ShaderProperty? FindProperty(ReadOnlySpan<char> name)
    {
        foreach (ShaderProperty property in Properties)
        {
            if (name.SequenceEqual(property.Name))
            {
                return property;
            }
        }

        return null;
    }

    /// Replaces other's table with a copy of this one.
    public void CopyTo(ShaderEffect other)
    {
        ArgumentNullException.ThrowIfNull(other);
        other.Name = Name;
        other.Flag = Flag;
        other.Properties.Clear();
        foreach (ShaderProperty property in Properties)
        {
            ShaderProperty copy = new ShaderProperty();
            property.CopyTo(copy);
            other.Properties.Add(copy);
        }

        other.GateIndex = GateIndex;
        other.UniformSize = UniformSize;
    }
}

/// What ShaderProperties.ParseEffect found: the block's place in its source (what
/// ExpandEffects replaces), its table and its errors. Present false: no effect block.
public sealed class ShaderEffectBlock
{
    public bool Present { get; set; }

    /// The byte offset of the "effect" line's start.
    public int Begin { get; set; }

    /// The byte offset just past the closing brace's line.
    public int End { get; set; }

    /// The "effect" line, 1 based.
    public uint FirstLine { get; set; }

    /// The closing brace's line.
    public uint LastLine { get; set; }

    public ShaderEffect Effect { get; } = new ShaderEffect();

    public List<ShaderPropertyError> Errors { get; } = [];

    public bool IsOk => Errors.Count == 0;
}

/// The effects a corpus declares, each once: by name, by its variant flag, or all of them.
/// The cook fills one into the pack; the shader system serves one. It holds copies of what it
/// is given.
public sealed class ShaderEffectLibrary
{
    private readonly List<ShaderEffect> m_effects = [];

    /// A span over the list's own storage, as the Beef's was: valid until the library is
    /// added to, which is what a caller reading the table does not do.
    public ReadOnlySpan<ShaderEffect> All => CollectionsMarshal.AsSpan(m_effects);

    public int Count => m_effects.Count;

    public bool IsEmpty => m_effects.Count == 0;

    /// Adds a copy of effect. False, with the reason in error, when its name or its flag is
    /// taken: a flag turns on one effect, and a name addresses one (Wind.Strength).
    public bool Add(ShaderEffect effect, out string error)
    {
        ArgumentNullException.ThrowIfNull(effect);
        foreach (ShaderEffect existing in m_effects)
        {
            if (string.Equals(existing.Name, effect.Name, StringComparison.Ordinal))
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"effect '{effect.Name}' is declared twice");
                return false;
            }

            if (existing.Flag == effect.Flag)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"effects '{existing.Name}' and '{effect.Name}' share a variant flag");
                return false;
            }
        }

        ShaderEffect copy = new ShaderEffect();
        effect.CopyTo(copy);
        m_effects.Add(copy);
        error = string.Empty;
        return true;
    }

    public ShaderEffect? Find(ReadOnlySpan<char> name)
    {
        foreach (ShaderEffect effect in m_effects)
        {
            if (name.SequenceEqual(effect.Name))
            {
                return effect;
            }
        }

        return null;
    }

    public ShaderEffect? ForFlag(ShaderFlags flag)
    {
        foreach (ShaderEffect effect in m_effects)
        {
            if (effect.Flag == flag)
            {
                return effect;
            }
        }

        return null;
    }

    public void Clear() => m_effects.Clear();
}
