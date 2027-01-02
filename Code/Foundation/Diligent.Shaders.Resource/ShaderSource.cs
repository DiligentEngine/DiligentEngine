namespace Diligent.Shaders.Resource;

using global::System;
using global::System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;

/// A cooked shader: a name, per stage HLSL (the cook's expanded source: a properties block already
/// replaced by its set-2 declarations), the entry point each stage's function is called in it,
/// each stage's declared variant lattice, and the material property table the properties block
/// declared (the layout every material on this shader is cooked with). A surface shader carries
/// more programs beside its main one (its depth and pick), each registered under the shader's name
/// plus its suffix.
[Serialized(5)]
public sealed partial class ShaderSource
{
    /// The suffixes of a shader's own depth like programs: the depth prepass and shadow maps, and
    /// the editor's pick.
    public const string DepthProgramSuffix = ".depth";

    public const string PickProgramSuffix = ".pick";

    public string Name = string.Empty;
    public string VertexSource = string.Empty;
    public string FragmentSource = string.Empty;
    public string VertexEntryPoint = string.Empty;
    public string FragmentEntryPoint = string.Empty;

    /// The ShaderFlags the vertex stage declares.
    public uint VertexVariantMask;

    /// The ShaderFlags the fragment stage declares.
    public uint FragmentVariantMask;

    // The property table, as parallel lists (the list serialization path).
    public List<string> PropertyNames = [];

    /// ShaderPropertyType.
    public List<byte> PropertyTypes = [];

    /// Four per property.
    public List<float> PropertyDefaults = [];

    public List<byte> PropertyHasRange = [];

    /// Min and max per property.
    public List<float> PropertyRanges = [];

    public List<uint> PropertyOffsets = [];
    public List<uint> PropertySizes = [];
    public List<uint> PropertyBindings = [];
    public uint UniformSize;

    // The programs beside the main one, as parallel lists: a suffix, both stages' source, entries
    // and lattices.
    public List<string> ProgramSuffixes = [];
    public List<string> ProgramVertexSources = [];
    public List<string> ProgramFragmentSources = [];
    public List<string> ProgramVertexEntryPoints = [];
    public List<string> ProgramFragmentEntryPoints = [];
    public List<uint> ProgramVertexMasks = [];
    public List<uint> ProgramFragmentMasks = [];

    /// The depth like programs replace the built-ins for every material on the shader (it moves
    /// its vertices), not only for a masked one (whose cut-out is its own).
    public bool DepthProgramsAlways;

    /// A distortion surface (`// surface: distortion`): its forward program writes how far to move
    /// the picture behind it, which only a material with the Distortion blend draws with.
    public bool DistortionSurface;

    /// Adds a program beside the main one, registered as the shader's name plus suffix.
    public void AddProgram(string suffix, string vertex, string vertexEntry,
        ShaderFlags vertexMask, string fragment, string fragmentEntry, ShaderFlags fragmentMask)
    {
        ProgramSuffixes.Add(suffix);
        ProgramVertexSources.Add(vertex);
        ProgramFragmentSources.Add(fragment);
        ProgramVertexEntryPoints.Add(vertexEntry);
        ProgramFragmentEntryPoints.Add(fragmentEntry);
        ProgramVertexMasks.Add((uint)vertexMask);
        ProgramFragmentMasks.Add((uint)fragmentMask);
    }

    /// Every program, the main one first: what the shader system registers and an export cooks. A
    /// program whose lists disagree (a damaged product) is left out.
    public void GetPrograms(List<ShaderProgram> outPrograms)
    {
        ArgumentNullException.ThrowIfNull(outPrograms);

        ShaderProgram main = new ShaderProgram
        {
            Name = Name,
            VertexSource = VertexSource,
            FragmentSource = FragmentSource,
            VertexEntryPoint = VertexEntryPoint,
            FragmentEntryPoint = FragmentEntryPoint,
            VertexVariantMask = (ShaderFlags)VertexVariantMask,
            FragmentVariantMask = (ShaderFlags)FragmentVariantMask,
        };

        outPrograms.Add(main);

        int count = ProgramSuffixes.Count;
        count = int.Min(count,
            int.Min(ProgramVertexSources.Count, ProgramFragmentSources.Count));
        count = int.Min(count,
            int.Min(ProgramVertexEntryPoints.Count, ProgramFragmentEntryPoints.Count));
        count = int.Min(count, int.Min(ProgramVertexMasks.Count, ProgramFragmentMasks.Count));
        for (int i = 0; i < count; i++)
        {
            ShaderProgram program = new ShaderProgram
            {
                Name = Name + ProgramSuffixes[i],
                VertexSource = ProgramVertexSources[i],
                FragmentSource = ProgramFragmentSources[i],
                VertexEntryPoint = ProgramVertexEntryPoints[i],
                FragmentEntryPoint = ProgramFragmentEntryPoints[i],
                VertexVariantMask = (ShaderFlags)ProgramVertexMasks[i],
                FragmentVariantMask = (ShaderFlags)ProgramFragmentMasks[i],
            };

            outPrograms.Add(program);
        }
    }

    public bool HasProgram(string suffix)
    {
        foreach (string s in ProgramSuffixes)
        {
            if (string.Equals(s, suffix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// Strips every program's HLSL (an export that ships bytecode only).
    ///
    /// The Beef cleared each String in place, which every view into it then saw. A C# string is
    /// immutable, so the LIST ENTRIES are replaced instead: a ShaderProgram already handed out
    /// keeps the source it was built with, which no caller does across a strip.
    public void StripSources()
    {
        VertexSource = string.Empty;
        FragmentSource = string.Empty;
        for (int i = 0; i < ProgramVertexSources.Count; i++)
        {
            ProgramVertexSources[i] = string.Empty;
        }

        for (int i = 0; i < ProgramFragmentSources.Count; i++)
        {
            ProgramFragmentSources[i] = string.Empty;
        }
    }

    /// Records a parsed properties block's table.
    public void SetProperties(ShaderPropertiesBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);

        PropertyNames.Clear();
        PropertyTypes.Clear();
        PropertyDefaults.Clear();
        PropertyHasRange.Clear();
        PropertyRanges.Clear();
        PropertyOffsets.Clear();
        PropertySizes.Clear();
        PropertyBindings.Clear();
        foreach (ShaderProperty property in block.Properties)
        {
            PropertyNames.Add(property.Name);
            PropertyTypes.Add((byte)property.Type);
            PropertyDefaults.Add(property.Value.X);
            PropertyDefaults.Add(property.Value.Y);
            PropertyDefaults.Add(property.Value.Z);
            PropertyDefaults.Add(property.Value.W);
            PropertyHasRange.Add(property.HasRange ? (byte)1 : (byte)0);
            PropertyRanges.Add(property.RangeMin);
            PropertyRanges.Add(property.RangeMax);
            PropertyOffsets.Add(property.Offset);
            PropertySizes.Add(property.Size);
            PropertyBindings.Add(property.Binding);
        }

        UniformSize = block.UniformSize;
    }

    /// The property table as SetProperties recorded it, appended to outProperties. A table whose
    /// lists disagree in length, a damaged product, yields what the shortest covers.
    public void GetProperties(List<ShaderProperty> outProperties)
    {
        ArgumentNullException.ThrowIfNull(outProperties);

        int count = PropertyNames.Count;
        count = int.Min(count, PropertyTypes.Count);
        count = int.Min(count, PropertyDefaults.Count / 4);
        count = int.Min(count, PropertyHasRange.Count);
        count = int.Min(count, PropertyRanges.Count / 2);
        count = int.Min(count,
            int.Min(PropertyOffsets.Count, int.Min(PropertySizes.Count, PropertyBindings.Count)));
        for (int i = 0; i < count; i++)
        {
            ShaderProperty property = new ShaderProperty
            {
                Name = PropertyNames[i],
                Type = (ShaderPropertyType)PropertyTypes[i],
                Value = new Float4(PropertyDefaults[i * 4], PropertyDefaults[(i * 4) + 1],
                    PropertyDefaults[(i * 4) + 2], PropertyDefaults[(i * 4) + 3]),
                HasRange = PropertyHasRange[i] != 0,
                RangeMin = PropertyRanges[i * 2],
                RangeMax = PropertyRanges[(i * 2) + 1],
                Offset = PropertyOffsets[i],
                Size = PropertySizes[i],
                Binding = PropertyBindings[i],
            };

            outProperties.Add(property);
        }
    }
}
