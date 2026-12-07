using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Materials.Resource;

/// An authored material: a shader reference, the declared properties, the render state
/// presets, and the packed default uniform blob.
///
/// The properties are PARALLEL ARRAYS rather than a list of structs, so the whole record
/// serializes through the primitive paths and a text form of it stays readable as columns.
///
/// Texture and sampler DEFAULTS for unbound slots are not stored: the material system
/// substitutes a neutral texture at bind time, and storing white in every asset would be a
/// thousand copies of a decision that belongs in one place. The texture slots that ARE
/// bound are stored, by resource id.
/// Version four: the effect groups (Effects). A version three record still reads, and a builtin
/// material's wind lanes migrate into a Wind group as it does (AfterRead).
[Serialized(4, true, 3)] // afterRead: the stored colours typed and the wind lanes migrated on read
public sealed partial class MaterialSource
{
    [DisplayName("Name")]
    public string Name = string.Empty;

    /// A cooked shader resource. NIL means fall back to ShaderName, which is how a builtin
    /// shader is referenced: it has no asset to point at.
    [DisplayName("Shader")]
    public Guid ShaderId;

    [DisplayName("Shader Name")]
    [Description("Builtin shader name fallback when Shader is unset")]
    public string ShaderName = string.Empty;

    [DisplayName("Shader Flags")]
    public uint ShaderFlags;

    [DisplayName("Blend Mode")]
    public BlendMode BlendMode = BlendMode.Opaque;

    [DisplayName("Depth Mode")]
    public DepthMode DepthMode = DepthMode.ReadWrite;

    [DisplayName("Cull Mode")]
    public CullModeConfig CullMode = CullModeConfig.Back;

    [DisplayName("Vertex Layout")]
    public VertexLayoutType VertexLayout = VertexLayoutType.Mesh;

    public List<string> PropertyNames = [];

    /// MaterialPropertyType values.
    public List<byte> PropertyTypes = [];
    public List<uint> PropertyBindings = [];
    public List<uint> PropertyOffsets = [];
    public List<uint> PropertySizes = [];
    public List<byte> UniformDefaults = [];

    /// Which slot takes which texture, by resource id. Parallel.
    ///
    /// This is what makes a cooked material SELF CONTAINED. Without it only a model spawn
    /// wired textures up, so a material referenced directly rendered untextured.
    public List<string> TextureSlots = [];
    public List<Guid> TextureIds = [];

    /// AddressMode values, wired from the source asset's sampler at import.
    [DisplayName("Sampler U")]
    public byte SamplerU;

    [DisplayName("Sampler V")]
    public byte SamplerV;

    /// The effect groups: one per effect the material's shader declares the variant of, apart
    /// from the shader's properties.
    [Appended(4)]
    public List<MaterialEffectGroupSource> Effects = [];

    /// Captures a built material's declared layout and defaults into an authorable source
    /// referencing <paramref name="shaderId"/>. What the editor's cook and the round trip tests
    /// use.
    public static void FromMaterial(Material material, Guid shaderId, MaterialSource outSource)
    {
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(outSource);

        outSource.Name = material.Name;
        outSource.ShaderId = shaderId;
        outSource.ShaderName = material.ShaderName;
        outSource.ShaderFlags = (uint)material.ShaderFlags;

        outSource.BlendMode = material.Pipeline.BlendMode;
        outSource.DepthMode = material.Pipeline.DepthMode;
        outSource.CullMode = material.Pipeline.CullMode;
        outSource.VertexLayout = material.Pipeline.VertexLayout;
        outSource.SamplerU = (byte)material.SamplerU;
        outSource.SamplerV = (byte)material.SamplerV;

        outSource.PropertyNames.Clear();
        outSource.PropertyTypes.Clear();
        outSource.PropertyBindings.Clear();
        outSource.PropertyOffsets.Clear();
        outSource.PropertySizes.Clear();

        foreach (MaterialPropertyDef property in material.Properties)
        {
            outSource.PropertyNames.Add(property.Name);
            outSource.PropertyTypes.Add((byte)property.Type);
            outSource.PropertyBindings.Add(property.Binding);
            outSource.PropertyOffsets.Add(property.Offset);
            outSource.PropertySizes.Add(property.Size);
        }

        outSource.UniformDefaults.Clear();
        outSource.UniformDefaults.AddRange(material.DefaultUniformData);

        outSource.Effects.Clear();
        foreach (MaterialEffectGroup group in material.EffectGroups)
        {
            MaterialEffectGroupSource stored = new MaterialEffectGroupSource();
            MaterialEffectGroupSource.FromGroup(group, stored);
            outSource.Effects.Add(stored);
        }
    }

    /// A runtime material from this source, drawn with <paramref name="shaderName"/>: its
    /// property layout, default values, render state and sampler addressing; its textures are
    /// left unbound (the factory resolves them through the resource manager, an editor preview
    /// through its own). The one conversion, so a preview draws what a loaded material draws.
    ///
    /// The layout is taken verbatim. The offsets are the COOK's, not recomputed here: the shader
    /// was compiled against them, and rederiving them would be a second opinion that can
    /// disagree.
    public Material ToMaterial(string shaderName)
    {
        Material material = new Material
        {
            Name = Name,
            ShaderName = shaderName,
            ShaderFlags = (Shaders.ShaderFlags)ShaderFlags,
        };

        for (int i = 0; i < PropertyNames.Count; i++)
        {
            material.AddProperty(new MaterialPropertyDef
            {
                Name = PropertyNames[i],
                Type = (i < PropertyTypes.Count)
                    ? (MaterialPropertyType)PropertyTypes[i]
                    : MaterialPropertyType.Float,
                Binding = (i < PropertyBindings.Count) ? PropertyBindings[i] : 0,
                Offset = (i < PropertyOffsets.Count) ? PropertyOffsets[i] : 0,
                Size = (i < PropertySizes.Count) ? PropertySizes[i] : 0,
            });
        }

        material.AllocateDefaultUniformData();
        material.SetRawDefaultUniformData(CollectionsMarshal.AsSpan(UniformDefaults));

        material.Pipeline = new PipelineConfig
        {
            ShaderName = material.ShaderName,
            ShaderFlags = material.ShaderFlags,
            BlendMode = BlendMode,
            DepthMode = DepthMode,
            CullMode = CullMode,
            VertexLayout = VertexLayout,
        };
        material.SamplerU = (AddressMode)SamplerU;
        material.SamplerV = (AddressMode)SamplerV;

        // The effect groups, each as stored (the material needs nothing else to draw them).
        foreach (MaterialEffectGroupSource group in Effects)
        {
            group.ApplyTo(material);
        }

        return material;
    }

    /// The groups laid on the effects' tables by what this source's shader's vertex stage
    /// declares (Material.AdoptDeclaredEffects, on the stored form): a declared effect it has no
    /// group for gains one at the effect's defaults, a group carried keeps the values whose
    /// name, type and size still fit, and a group whose effect is not declared goes. The factory
    /// does this to a runtime material; an authoring tool that has the tables (the material
    /// page, material_set_shader) does it to the source, so a material made before it had a
    /// group (every new one: the builders know no effect's table) shows and saves the group its
    /// shader draws. No effects say nothing: the stored groups stand.
    public void AdoptDeclaredEffects(ReadOnlySpan<ShaderEffect> effects,
        Shaders.ShaderFlags vertexVariants)
    {
        if (effects.IsEmpty)
        {
            return;
        }

        Material scratch = new Material();
        foreach (MaterialEffectGroupSource group in Effects)
        {
            group.ApplyTo(scratch);
        }

        scratch.AdoptDeclaredEffects(effects, vertexVariants);
        Effects.Clear();
        foreach (MaterialEffectGroup group in scratch.EffectGroups)
        {
            MaterialEffectGroupSource stored = new MaterialEffectGroupSource();
            MaterialEffectGroupSource.FromGroup(group, stored);
            Effects.Add(stored);
        }
    }

    /// Once read (the [Serialized] hook): stored colours typed as the template declares them,
    /// and a builtin material's wind lanes moved into its Wind group.
    public void AfterRead(uint readVersion)
    {
        AdoptTemplateColorTypes();
        MigrateWindLanes();
    }

    /// Before effect groups (data version 3), a PBR material carried the wind in its buffer's
    /// spare lanes as the properties WindStrength, WindSpeed and WindHeight (offsets 24, 28, 60).
    /// The wind is an effect now: the three properties go (their bytes stay, as the padding the
    /// buffer declares there) and the material gets a Wind group holding their values. The
    /// group's layout below is the effect's on the day of that change, frozen with the data it
    /// reads; the live table is wind.hlsli's effect block, onto which the factory re-lays the
    /// group, keeping these values, whenever it has the shader system. Only for a builtin
    /// shader's material whose template no longer declares the lanes: a custom shader may name
    /// properties of its own so. Idempotent: a migrated source has no lanes left.
    public void MigrateWindLanes()
    {
        if (ShaderId != Guid.Empty)
        {
            return;
        }

        string[] lanes = ["WindStrength", "WindSpeed", "WindHeight"];
        string[] parameters = ["Strength", "Speed", "Height"];
        float[] values = [0.0f, 1.0f, 1.0f]; // a lane the source lacks

        bool any = false;
        foreach (string name in PropertyNames)
        {
            foreach (string lane in lanes)
            {
                any = any || string.Equals(name, lane, StringComparison.Ordinal);
            }
        }

        if (!any)
        {
            return;
        }

        Material? template = MaterialPresets.BuiltinTemplate(ShaderName);
        if (template == null)
        {
            return;
        }

        if (template.FindProperty(lanes[0], out _))
        {
            return;
        }

        int write = 0;
        int count = PropertyNames.Count;
        for (int i = 0; i < count; i++)
        {
            int lane = -1;
            for (int k = 0; k < 3; k++)
            {
                if (string.Equals(PropertyNames[i], lanes[k], StringComparison.Ordinal))
                {
                    lane = k;
                }
            }

            if (lane >= 0)
            {
                uint offset = (i < PropertyOffsets.Count) ? PropertyOffsets[i] : uint.MaxValue;
                if ((offset != uint.MaxValue)
                    && ((int)offset + sizeof(float) <= UniformDefaults.Count))
                {
                    values[lane] = MemoryMarshal.Read<float>(
                        CollectionsMarshal.AsSpan(UniformDefaults)[(int)offset..]);
                }

                continue;
            }

            if (write != i)
            {
                PropertyNames[write] = PropertyNames[i];
                if (i < PropertyTypes.Count)
                {
                    PropertyTypes[write] = PropertyTypes[i];
                }

                if (i < PropertyOffsets.Count)
                {
                    PropertyOffsets[write] = PropertyOffsets[i];
                }

                if (i < PropertySizes.Count)
                {
                    PropertySizes[write] = PropertySizes[i];
                }
            }

            if (write < PropertyBindings.Count)
            {
                PropertyBindings[write] = (uint)write; // a builtin's ordinals are its order
            }

            write++;
        }

        Truncate(PropertyNames, write);
        Truncate(PropertyTypes, write);
        Truncate(PropertyOffsets, write);
        Truncate(PropertySizes, write);
        Truncate(PropertyBindings, write);

        foreach (MaterialEffectGroupSource group in Effects)
        {
            if (string.Equals(group.Name, "Wind", StringComparison.Ordinal))
            {
                return; // already carried
            }
        }

        MaterialEffectGroupSource wind = new MaterialEffectGroupSource
        {
            Name = "Wind",
            Flag = (uint)Shaders.ShaderFlags.Wind,
            GateIndex = 0,
            UniformSize = 16,
        };
        CollectionsMarshal.SetCount(wind.Values, 16);
        CollectionsMarshal.AsSpan(wind.Values).Clear();

        for (int k = 0; k < 3; k++)
        {
            wind.PropertyNames.Add(parameters[k]);
            wind.PropertyTypes.Add((byte)MaterialPropertyType.Float);
            wind.PropertyOffsets.Add((uint)(k * sizeof(float)));
            wind.PropertySizes.Add(sizeof(float));
            MemoryMarshal.Write(
                CollectionsMarshal.AsSpan(wind.Values)[(k * sizeof(float))..], in values[k]);
        }

        Effects.Add(wind);
    }

    /// A material stored before materials had colour properties declared its colours as
    /// Float4. A Float4 that the builtin template of this material's shader declares as a
    /// colour takes the template's colour type, so its value is treated as the sRGB colour it
    /// was entered as (and the editor shows a colour picker for it). Only the type changes,
    /// never an offset or a size. Idempotent; a custom shader's properties are left as they are.
    public void AdoptTemplateColorTypes()
    {
        Material? template = MaterialPresets.BuiltinTemplate(ShaderName);
        if (template == null)
        {
            return;
        }

        int count = System.Math.Min(PropertyNames.Count, PropertyTypes.Count);
        for (int i = 0; i < count; i++)
        {
            if (PropertyTypes[i] != (byte)MaterialPropertyType.Float4)
            {
                continue;
            }

            if (template.FindProperty(PropertyNames[i], out MaterialPropertyDef def)
                && def.IsColor)
            {
                PropertyTypes[i] = (byte)def.Type;
            }
        }
    }

    /// The Beef assigned `list.Count` to shorten a list in place; C# has no settable Count, and
    /// RemoveRange is the same work.
    private static void Truncate<T>(List<T> list, int count)
    {
        if (list.Count > count)
        {
            list.RemoveRange(count, list.Count - count);
        }
    }
}
