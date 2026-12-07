using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.Materials.Resource;

/// One effect group of a material as stored: the effect's name and variant flag, its gate's
/// index, its buffer's size, its parameters' names, types, offsets and sizes, and the material's
/// values. Everything the group needs is here, so a material from an asset draws its effect with
/// nothing at runtime but its source. Parallel arrays, as MaterialSource's properties are.
[Serialized]
public sealed partial class MaterialEffectGroupSource
{
    public string Name = string.Empty;

    /// ShaderFlags: the effect's variant.
    public uint Flag;

    public uint GateIndex = MaterialEffectGroup.NoGate;
    public uint UniformSize;

    public List<string> PropertyNames = [];

    /// MaterialPropertyType values.
    public List<byte> PropertyTypes = [];
    public List<uint> PropertyOffsets = [];
    public List<uint> PropertySizes = [];
    public List<byte> Values = [];

    /// A material's effect group as stored.
    public static void FromGroup(MaterialEffectGroup group, MaterialEffectGroupSource outSource)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(outSource);

        outSource.Name = group.Name;
        outSource.Flag = (uint)group.Flag;
        outSource.GateIndex = group.GateIndex;
        outSource.UniformSize = group.UniformSize;
        outSource.PropertyNames.Clear();
        outSource.PropertyTypes.Clear();
        outSource.PropertyOffsets.Clear();
        outSource.PropertySizes.Clear();

        foreach (MaterialPropertyDef def in group.Properties)
        {
            outSource.PropertyNames.Add(def.Name);
            outSource.PropertyTypes.Add((byte)def.Type);
            outSource.PropertyOffsets.Add(def.Offset);
            outSource.PropertySizes.Add(def.Size);
        }

        outSource.Values.Clear();
        outSource.Values.AddRange(group.Defaults);
    }

    /// The group on <paramref name="material"/> (replacing one of its name).
    public void ApplyTo(Material material)
    {
        ArgumentNullException.ThrowIfNull(material);

        MaterialPropertyDef[] defs = new MaterialPropertyDef[PropertyNames.Count];
        for (int i = 0; i < PropertyNames.Count; i++)
        {
            defs[i] = new MaterialPropertyDef
            {
                Name = PropertyNames[i],
                Type = (i < PropertyTypes.Count)
                    ? (MaterialPropertyType)PropertyTypes[i]
                    : MaterialPropertyType.Float,
                Binding = (uint)i,
                Offset = (i < PropertyOffsets.Count) ? PropertyOffsets[i] : 0,
                Size = (i < PropertySizes.Count) ? PropertySizes[i] : 0,
            };
        }

        material.SetEffectGroup(Name, (Shaders.ShaderFlags)Flag, GateIndex, UniformSize, defs,
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Values));
    }
}
