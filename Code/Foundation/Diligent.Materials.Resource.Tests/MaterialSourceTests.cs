using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.RHI;
using Xunit;

namespace Diligent.Materials.Resource.Tests;

/// The authored record: capturing a built material into one, and getting it back.
public class MaterialSourceTests
{
    [Fact]
    public void AMaterialCapturesIntoASourceAndBack()
    {
        Material material = MaterialPresets.CreatePbr("helmet",
            new Float4(0.5f, 0.25f, 0.125f, 1), 1.0f, 0.25f);
        material.SamplerU = AddressMode.ClampToEdge;
        material.SamplerV = AddressMode.MirrorRepeat;

        Guid shaderId = Guid.NewGuid();
        MaterialSource source = new MaterialSource();
        MaterialSource.FromMaterial(material, shaderId, source);

        MaterialSource loaded = new MaterialSource();
        RoundTrip(source, loaded);

        Assert.Equal("helmet", loaded.Name);
        Assert.Equal(shaderId, loaded.ShaderId);
        Assert.Equal("forward", loaded.ShaderName);
        Assert.Equal(VertexLayoutType.Mesh, loaded.VertexLayout);
        Assert.Equal((byte)AddressMode.ClampToEdge, loaded.SamplerU);
        Assert.Equal((byte)AddressMode.MirrorRepeat, loaded.SamplerV);

        Assert.Equal(material.PropertyCount, loaded.PropertyNames.Count);
        for (int i = 0; i < material.PropertyCount; i++)
        {
            MaterialPropertyDef declared = material.GetProperty(i);
            Assert.Equal(declared.Name, loaded.PropertyNames[i]);
            Assert.Equal((byte)declared.Type, loaded.PropertyTypes[i]);
            Assert.Equal(declared.Binding, loaded.PropertyBindings[i]);
            Assert.Equal(declared.Offset, loaded.PropertyOffsets[i]);
            Assert.Equal(declared.Size, loaded.PropertySizes[i]);
        }

        Assert.Equal(material.DefaultUniformData.Length, loaded.UniformDefaults.Count);
        ReadOnlySpan<float> baseColor =
            MemoryMarshal.Cast<byte, float>(CollectionsMarshal.AsSpan(loaded.UniformDefaults));
        Assert.Equal(0.5f, baseColor[0]);
    }

    /// The render state enums store as their underlying byte, so the wire is the same
    /// whether they are typed or raw.
    [Fact]
    public void TheRenderStateEnumsRoundTrip()
    {
        MaterialSource source = new MaterialSource
        {
            BlendMode = BlendMode.Additive,
            DepthMode = DepthMode.WriteOnly,
            CullMode = CullModeConfig.Front,
            VertexLayout = VertexLayoutType.SkinnedMesh,
        };

        MaterialSource loaded = new MaterialSource();
        RoundTrip(source, loaded);

        Assert.Equal(BlendMode.Additive, loaded.BlendMode);
        Assert.Equal(DepthMode.WriteOnly, loaded.DepthMode);
        Assert.Equal(CullModeConfig.Front, loaded.CullMode);
        Assert.Equal(VertexLayoutType.SkinnedMesh, loaded.VertexLayout);
    }

    /// Reading into a REUSED source must neither accumulate nor leak, which is the whole
    /// hazard of a record made of lists.
    [Fact]
    public void ReadingIntoAUsedSourceReplacesItsLists()
    {
        Material material = MaterialPresets.CreateUnlit("m");

        MaterialSource source = new MaterialSource();
        MaterialSource.FromMaterial(material, default, source);

        MaterialSource reused = new MaterialSource();
        reused.PropertyNames.Add("stale");
        reused.TextureSlots.Add("stale");
        reused.PropertyTypes.Add(99);

        RoundTrip(source, reused);

        Assert.Equal(material.PropertyCount, reused.PropertyNames.Count);
        Assert.Equal("BaseColor", reused.PropertyNames[0]);
        Assert.Empty(reused.TextureSlots);
        Assert.Equal(material.PropertyCount, reused.PropertyTypes.Count);
    }

    /// The texture slots are what make a cooked material self contained: without them only
    /// a model spawn wired textures, so a directly referenced material rendered untextured.
    [Fact]
    public void TheTextureSlotsRoundTrip()
    {
        Guid first = Guid.NewGuid();
        Guid second = Guid.NewGuid();

        MaterialSource source = new MaterialSource();
        source.TextureSlots.Add("AlbedoMap");
        source.TextureIds.Add(first);
        source.TextureSlots.Add("NormalMap");
        source.TextureIds.Add(second);

        MaterialSource loaded = new MaterialSource();
        RoundTrip(source, loaded);

        Assert.Equal(2, loaded.TextureSlots.Count);
        Assert.Equal("AlbedoMap", loaded.TextureSlots[0]);
        Assert.Equal(first, loaded.TextureIds[0]);
        Assert.Equal("NormalMap", loaded.TextureSlots[1]);
        Assert.Equal(second, loaded.TextureIds[1]);
    }

    [Fact]
    public void TheSourceTypeRegisters()
    {
        SerializableRegistry registry = new SerializableRegistry();
        MaterialResources.RegisterAll(registry);

        Assert.True(registry.IsRegistered(MaterialSource.StableTypeId));
        Assert.True(registry.IsRegistered(
            TypeId.Of("Diligent.Materials.Resource.MaterialSource")),
            "registered under the name an instance stores");

        Assert.IsType<MaterialSource>(registry.Create(MaterialSource.StableTypeId));
    }

    /// The cooked record carries an EXPLICIT data version.
    [Fact]
    public void TheCookedRecordIsVersioned() => Assert.Equal(4u, MaterialSource.DataVersion);

    /// A material stored before colour properties existed declared its colours as Float4: read
    /// back, they take the colour types its builtin shader's template declares, and nothing
    /// else changes.
    [Fact]
    public void AStoredFloat4ColourReadsAsTheTemplatesColourType()
    {
        Material pbr = MaterialPresets.CreatePbr("old");
        MaterialSource source = new MaterialSource();
        MaterialSource.FromMaterial(pbr, default, source);

        int baseColor = -1;
        int emissive = -1;
        int metallic = -1;
        for (int i = 0; i < source.PropertyNames.Count; i++)
        {
            if (string.Equals(source.PropertyNames[i], "BaseColor", StringComparison.Ordinal))
            {
                baseColor = i;
            }

            if (string.Equals(source.PropertyNames[i], "EmissiveColor",
                StringComparison.Ordinal))
            {
                emissive = i;
            }

            if (string.Equals(source.PropertyNames[i], "Metallic", StringComparison.Ordinal))
            {
                metallic = i;
            }

            MaterialPropertyType type = (MaterialPropertyType)source.PropertyTypes[i];
            if ((type == MaterialPropertyType.Color) || (type == MaterialPropertyType.ColorHdr))
            {
                // As it was stored.
                source.PropertyTypes[i] = (byte)MaterialPropertyType.Float4;
            }
        }

        List<uint> offsets = [.. source.PropertyOffsets];

        MaterialSource loaded = new MaterialSource();
        RoundTrip(source, loaded);
        Assert.Equal((byte)MaterialPropertyType.Color, loaded.PropertyTypes[baseColor]);
        Assert.Equal((byte)MaterialPropertyType.ColorHdr, loaded.PropertyTypes[emissive]);
        Assert.Equal((byte)MaterialPropertyType.Float, loaded.PropertyTypes[metallic]);
        Assert.Equal(offsets.Count, loaded.PropertyOffsets.Count);
        for (int i = 0; i < offsets.Count; i++)
        {
            Assert.Equal(offsets[i], loaded.PropertyOffsets[i]);
        }

        // Idempotent; and a custom shader's Float4 is left as it is.
        loaded.AdoptTemplateColorTypes();
        Assert.Equal((byte)MaterialPropertyType.Color, loaded.PropertyTypes[baseColor]);
        source.ShaderName = "my_custom_shader";
        source.AdoptTemplateColorTypes();
        Assert.Equal((byte)MaterialPropertyType.Float4, source.PropertyTypes[baseColor]);
    }

    /// The one conversion from a cooked source to a runtime material (the factory and the
    /// editor's previews): its layout, defaults, render state and sampler addressing, under the
    /// shader name given, with no texture bound.
    [Fact]
    public void ToMaterialCarriesLayoutDefaultsAndRenderState()
    {
        MaterialSource source = new MaterialSource
        {
            Name = "lava",
            ShaderName = "ignored", // the caller names the shader it resolved
            BlendMode = BlendMode.AlphaBlend,
            CullMode = CullModeConfig.None,
            SamplerU = (byte)AddressMode.MirrorRepeat,
        };
        source.PropertyNames.Add("Glow");
        source.PropertyTypes.Add((byte)MaterialPropertyType.Float);
        source.PropertyBindings.Add(0);
        source.PropertyOffsets.Add(4);
        source.PropertySizes.Add(4);
        CollectionsMarshal.SetCount(source.UniformDefaults, 16);
        CollectionsMarshal.AsSpan(source.UniformDefaults).Clear();
        float glow = 4.0f;
        MemoryMarshal.Write(CollectionsMarshal.AsSpan(source.UniformDefaults)[4..], in glow);

        Material material = source.ToMaterial("lava_shader");
        Assert.Equal("lava", material.Name);
        Assert.Equal("lava_shader", material.ShaderName);
        Assert.Equal("lava_shader", material.Pipeline.ShaderName);
        Assert.Equal(BlendMode.AlphaBlend, material.Pipeline.BlendMode);
        Assert.Equal(CullModeConfig.None, material.Pipeline.CullMode);
        Assert.Equal(AddressMode.MirrorRepeat, material.SamplerU);
        Assert.True(material.FindProperty("Glow", out MaterialPropertyDef def));
        Assert.Equal(4u, def.Offset);
        Assert.True(material.DefaultUniformData.Length >= 8);
        Assert.Equal(4.0f, MemoryMarshal.Read<float>(material.DefaultUniformData[4..]));
    }

    private static void RoundTrip(MaterialSource source, MaterialSource outLoaded)
    {
        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
        ((ISerializable)source).Serialize(writer);
        Assert.True(writer.IsOk);

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        ((ISerializable)outLoaded).Serialize(reader);
        Assert.True(reader.IsOk);
    }
}
