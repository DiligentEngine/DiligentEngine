using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Shaders;
using Xunit;

namespace Diligent.Materials.Tests;

/// Authoring a material: the uniform layout the builder lays out, and the properties it declares.
public class MaterialBuilderTests
{
    [Fact]
    public void TheBuilderLaysOutUniformsAndDeclaresProperties()
    {
        Material material = new MaterialBuilder("pbr")
            .Shader("forward")
            .Flags(ShaderFlags.NormalMap)
            .Color("baseColor", new Float4(1, 0, 0, 1))
            .Float("roughness", 0.5f)
            .Texture("albedoMap")
            .Texture("normalMap")
            .Sampler("linearSampler")
            .Build();

        Assert.True(material.IsValid);
        Assert.Equal("forward", material.ShaderName);
        Assert.Equal(ShaderFlags.NormalMap, material.ShaderFlags);

        // The config mirrors the shader.
        Assert.Equal("forward", material.Pipeline.ShaderName);
        Assert.Equal(5, material.PropertyCount);

        // Sixteen for the vector plus four for the scalar, rounded to thirty two: WebGPU
        // validates the bound range against the PADDED buffer.
        Assert.Equal(32u, material.UniformDataSize);

        Assert.Equal(1, material.GetPropertyIndex("roughness"));
        Assert.Equal(-1, material.GetPropertyIndex("missing"));

        Assert.True(material.FindProperty("roughness", out MaterialPropertyDef roughness));

        // The vector before it took a whole slot.
        Assert.Equal(16u, roughness.Offset);
        Assert.True(roughness.IsUniform);

        ReadOnlySpan<byte> defaults = material.DefaultUniformData;
        Assert.Equal(32, defaults.Length);
        ReadOnlySpan<float> seeded = MemoryMarshal.Cast<byte, float>(defaults);

        // The seeded base colour.
        Assert.Equal(1.0f, seeded[0]);
        Assert.Equal(0.0f, seeded[1]);
    }

    /// A three component vector packs by HLSL's rule, as the shader reads it: it fills the rest of
    /// a scalar's row, and a scalar after it shares its last lane.
    [Fact]
    public void AThreeComponentVectorPacksByHlslsRule()
    {
        Material material = new MaterialBuilder("m")
            .Shader("s")
            .Float("a")
            .Float3("v")
            .Float("b")
            .Build();

        Assert.True(material.FindProperty("a", out MaterialPropertyDef a));
        Assert.True(material.FindProperty("v", out MaterialPropertyDef v));
        Assert.True(material.FindProperty("b", out MaterialPropertyDef b));

        Assert.Equal(0u, a.Offset);

        // The rest of the scalar's row.
        Assert.Equal(4u, v.Offset);
        Assert.Equal(12u, v.Size);

        // The next row.
        Assert.Equal(16u, b.Offset);
        Assert.Equal(32u, material.UniformDataSize);
    }

    /// A material built in code and a shader's properties block lay the same list out the same
    /// way: HLSL's cbuffer packing, the offsets the shader reads.
    [Fact]
    public void UniformsLayOutAsAPropertiesBlockDoes()
    {
        Material material = new MaterialBuilder("packed")
            .Shader("custom")
            .Float3("Direction", new Float3(0, 1, 0))
            .Float("Strength", 2.0f)
            .Float2("Scroll", new Float2(1, 0))
            .Float("A", 0.0f)
            .Float2("Wobble", new Float2(0, 0))
            .Color("Tint", new Float4(1, 1, 1, 1))
            .Build();

        ShaderPropertiesBlock block = new ShaderPropertiesBlock();
        ShaderProperties.Parse(
            "properties {\n  float3 Direction;\n  float Strength;\n  float2 Scroll;\n"
            + "  float A;\n  float2 Wobble;\n  Color Tint;\n}\n", block);
        Assert.True(block.IsOk);
        Assert.Equal(material.PropertyCount, block.Properties.Count);

        foreach (ShaderProperty property in block.Properties)
        {
            Assert.True(material.FindProperty(property.Name, out MaterialPropertyDef def),
                property.Name);
            Assert.True((def.Offset == property.Offset) && (def.Size == property.Size),
                property.Name + " where the shader reads it");
        }

        // In the float3's last lane.
        Assert.True(material.FindProperty("Strength", out MaterialPropertyDef strength));
        Assert.Equal(12u, strength.Offset);

        // At 28 it would straddle a row.
        Assert.True(material.FindProperty("Wobble", out MaterialPropertyDef wobble));
        Assert.Equal(32u, wobble.Offset);

        Assert.Equal(block.UniformSize, material.UniformDataSize);
    }

    /// Scalars and two component vectors pack tightly, which is the whole reason the alignment
    /// rule is per kind rather than blanket.
    [Fact]
    public void ScalarsAndPairsPackTightly()
    {
        Material material = new MaterialBuilder("m")
            .Shader("s").Float("a").Float2("b").Float("c").Build();

        Assert.True(material.FindProperty("a", out MaterialPropertyDef a));
        Assert.Equal(0u, a.Offset);
        Assert.True(material.FindProperty("b", out MaterialPropertyDef b));
        Assert.Equal(4u, b.Offset);
        Assert.True(material.FindProperty("c", out MaterialPropertyDef c));
        Assert.Equal(12u, c.Offset);
        Assert.Equal(16u, material.UniformDataSize);
    }

    /// Binding ordinals run in DECLARATION order across every kind, uniforms included.
    [Fact]
    public void BindingsRunInDeclarationOrder()
    {
        Material material = new MaterialBuilder("m")
            .Shader("s").Float("a").Texture("t").Sampler("s0").Float("b").Build();

        for (int i = 0; i < material.PropertyCount; i++)
        {
            Assert.Equal((uint)i, material.GetProperty(i).Binding);
        }
    }

    /// A texture or a sampler carries no uniform data at all, so declaring one must not grow the
    /// buffer.
    [Fact]
    public void ResourcePropertiesCarryNoUniformData()
    {
        Material material = new MaterialBuilder("m")
            .Shader("s").Texture("t").TextureCube("c").Sampler("s0").Build();

        Assert.Equal(0u, material.UniformDataSize);
        Assert.True(material.DefaultUniformData.IsEmpty);
        Assert.True(material.GetProperty(0).IsTexture);

        // A cube is a texture.
        Assert.True(material.GetProperty(1).IsTexture);
        Assert.True(material.GetProperty(2).IsSampler);
        Assert.False(material.GetProperty(2).IsUniform);
    }

    /// A material with no shader cannot draw, which is what makes it invalid rather than merely
    /// empty.
    [Fact]
    public void AMaterialWithNoShaderIsInvalid()
    {
        Material material = new MaterialBuilder("m").Build();

        Assert.False(material.IsValid);
        Assert.Equal("m", material.Name);
    }

    /// Every material gets its own identity, because a renderer's caches key on it and a reload
    /// replaces the material.
    [Fact]
    public void EveryMaterialHasItsOwnUid()
    {
        Material first = MaterialPresets.CreateUnlit("a");
        Material second = MaterialPresets.CreateUnlit("b");

        Assert.NotEqual(0ul, first.Uid);
        Assert.NotEqual(first.Uid, second.Uid);
    }

    /// The pair of presets an importer builds, in the order the forward pass expects.
    [Fact]
    public void ThePbrPresetDeclaresTheStandardSet()
    {
        Material material = MaterialPresets.CreatePbr("m", new Float4(1, 0, 0, 1), 0.25f, 0.75f);

        Assert.Equal("forward", material.ShaderName);
        Assert.Equal(VertexLayoutType.Mesh, material.Pipeline.VertexLayout);

        // Seven uniforms, five maps, one sampler.
        Assert.Equal(13, material.PropertyCount);

        Assert.True(material.FindProperty("Metallic", out MaterialPropertyDef metallic));
        Assert.True(metallic.IsUniform);
        Assert.True(material.FindProperty("AlbedoMap", out MaterialPropertyDef albedo));
        Assert.True(albedo.IsTexture);
        Assert.True(material.FindProperty("MainSampler", out MaterialPropertyDef sampler));
        Assert.True(sampler.IsSampler);

        // The maps come out in the order the bind group contract expects.
        Assert.Equal(7, material.GetPropertyIndex("AlbedoMap"));
        Assert.Equal(8, material.GetPropertyIndex("NormalMap"));
        Assert.Equal(9, material.GetPropertyIndex("MetallicRoughnessMap"));
        Assert.Equal(10, material.GetPropertyIndex("OcclusionMap"));
        Assert.Equal(11, material.GetPropertyIndex("EmissiveMap"));
    }

    [Fact]
    public void TheUnlitPresetIsAlbedoTimesABaseColour()
    {
        Material material = MaterialPresets.CreateUnlit("m", new Float4(0, 1, 0, 1));

        Assert.Equal("unlit", material.ShaderName);
        Assert.Equal(3, material.PropertyCount);

        // The SAME vertex path as the lit one, so it still casts shadows.
        Assert.Equal(VertexLayoutType.Mesh, material.Pipeline.VertexLayout);

        ReadOnlySpan<float> defaults =
            MemoryMarshal.Cast<byte, float>(material.DefaultUniformData);

        // The green it was given.
        Assert.Equal(1.0f, defaults[1]);
    }

    /// The presets that change two things at once change both.
    [Fact]
    public void TheStateShorthandsSetBothHalves()
    {
        Material a = new MaterialBuilder("t").Shader("s").Transparent().Build();
        Assert.Equal(BlendMode.AlphaBlend, a.Pipeline.BlendMode);

        // Or it occludes what blends after it.
        Assert.Equal(DepthMode.ReadOnly, a.Pipeline.DepthMode);

        Material b = new MaterialBuilder("a").Shader("s").Additive().Build();
        Assert.Equal(BlendMode.Additive, b.Pipeline.BlendMode);
        Assert.Equal(DepthMode.ReadOnly, b.Pipeline.DepthMode);

        Material c = new MaterialBuilder("d").Shader("s").DoubleSided().Build();
        Assert.Equal(CullModeConfig.None, c.Pipeline.CullMode);
    }

    /// Build EMPTIES the builder, so a second call is a mistake rather than a second reference to
    /// the first material.
    ///
    /// The Beef nulled its field and a second Build would have dereferenced null. Saying so is
    /// cheap and the alternative is a crash.
    [Fact]
    public void BuildingTwiceIsRefused()
    {
        MaterialBuilder builder = new MaterialBuilder("m").Shader("s");
        _ = builder.Build();

        _ = Assert.Throws<InvalidOperationException>(() => builder.Build());
    }
}
