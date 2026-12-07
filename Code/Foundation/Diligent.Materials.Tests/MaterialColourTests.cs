using System;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Xunit;

namespace Diligent.Materials.Tests;

/// A material's colours are authored sRGB and reach the GPU decoded: the colour property types,
/// the one upload encode, and the builtin templates that declare them.
public class MaterialColourTests
{
    [Fact]
    public void AuthoredColoursAreDecodedForTheGpuAndAFloat4IsNot()
    {
        Material material = new MaterialBuilder("colours")
            .Shader("forward")
            .Color("Tint", new Float4(0.5f, 0.25f, 1.0f, 0.5f))
            .ColorHdr("Glow", new Float4(0.5f, 0.0f, 1.0f, 3.0f))
            .Float4("Params", new Float4(0.5f, 0.5f, 0.5f, 0.5f))
            .Build();

        Assert.True(material.FindProperty("Tint", out MaterialPropertyDef tint));
        Assert.Equal(MaterialPropertyType.Color, tint.Type);
        Assert.True(tint.IsColor);
        Assert.True(material.FindProperty("Glow", out MaterialPropertyDef glow));
        Assert.Equal(MaterialPropertyType.ColorHdr, glow.Type);
        Assert.True(glow.IsColor);
        Assert.True(material.FindProperty("Params", out MaterialPropertyDef parameters));
        Assert.False(parameters.IsColor);

        // The authored bytes keep the colour as entered.
        ReadOnlySpan<byte> authored = material.DefaultUniformData;
        Near(0.5f, MemoryMarshal.Read<Float4>(authored[(int)tint.Offset..]).X);

        // And the GPU's are linear: a Color decoded (alpha as is), a ColorHdr decoded and scaled
        // by its intensity (w of one), a plain Float4 copied.
        byte[] gpu = new byte[authored.Length];
        MaterialUniforms.EncodeForGpu(material.Properties, authored, gpu);

        Float4 At(MaterialPropertyDef def) =>
            MemoryMarshal.Read<Float4>(gpu.AsSpan((int)def.Offset));

        Near(Core.Math.SrgbToLinear(0.5f), At(tint).X);
        Near(Core.Math.SrgbToLinear(0.25f), At(tint).Y);
        Near(1.0f, At(tint).Z);

        // Alpha is coverage, not decoded.
        Near(0.5f, At(tint).W);

        Near(Core.Math.SrgbToLinear(0.5f) * 3.0f, At(glow).X);
        Near(3.0f, At(glow).Z);
        Near(1.0f, At(glow).W);
        Near(0.5f, At(parameters).X);
        Near(0.5f, At(parameters).W);
    }

    [Fact]
    public void TheBuiltinShadersColoursAreColourProperties()
    {
        Material? pbr = MaterialPresets.BuiltinTemplate("forward");
        Assert.NotNull(pbr);
        Assert.True(pbr.FindProperty("BaseColor", out MaterialPropertyDef baseColor));
        Assert.Equal(MaterialPropertyType.Color, baseColor.Type);
        Assert.True(pbr.FindProperty("EmissiveColor", out MaterialPropertyDef emissive));
        Assert.Equal(MaterialPropertyType.ColorHdr, emissive.Type);

        Material? unlit = MaterialPresets.BuiltinTemplate("unlit");
        Assert.NotNull(unlit);
        Assert.True(unlit.FindProperty("BaseColor", out MaterialPropertyDef unlitBase));
        Assert.Equal(MaterialPropertyType.Color, unlitBase.Type);

        Assert.Null(MaterialPresets.BuiltinTemplate("my_custom_shader"));
    }

    [Fact]
    public void ThePhongBuiltinLaysItsCbufferOutAsPhongPsReadsIt()
    {
        Material? phong = MaterialPresets.BuiltinTemplate("phong");
        Assert.NotNull(phong);
        Assert.Equal("phong", phong.ShaderName);

        // The order the phong pixel shader's Material cbuffer declares, in 64 bytes.
        string[] names =
        [
            "BaseColor", "SpecularColor", "EmissiveColor", "Shininess", "NormalScale",
            "AlphaCutoff",
        ];

        MaterialPropertyType[] types =
        [
            MaterialPropertyType.Color, MaterialPropertyType.Color,
            MaterialPropertyType.ColorHdr, MaterialPropertyType.Float,
            MaterialPropertyType.Float, MaterialPropertyType.Float,
        ];

        uint[] offsets = [0, 16, 32, 48, 52, 56];

        for (int i = 0; i < names.Length; i++)
        {
            Assert.True(phong.FindProperty(names[i], out MaterialPropertyDef found), names[i]);
            Assert.True(found.Type == types[i], names[i]);
            Assert.True(found.Offset == offsets[i], names[i]);
        }

        // Its maps in their slots, t0 to t3, then the sampler.
        string[] maps = ["AlbedoMap", "SpecularMap", "NormalMap", "EmissiveMap"];
        foreach (string map in maps)
        {
            Assert.True(phong.FindProperty(map, out MaterialPropertyDef found), map);
            Assert.Equal(MaterialPropertyType.Texture2D, found.Type);
        }

        Assert.True(phong.FindProperty("MainSampler", out MaterialPropertyDef sampler));
        Assert.Equal(MaterialPropertyType.Sampler, sampler.Type);

        // No wind property: the wind is an effect group, which a Phong material carries when its
        // shader's table is at hand (MaterialBuilder.Effect, the factory), never a property.
        Assert.False(phong.FindProperty("WindStrength", out _));
        Assert.Equal(0, phong.EffectGroupCount);
    }

    [Fact]
    public void EachBuiltinIsKnownByItsShaderItsShortNameAndItsLabel()
    {
        Assert.Equal(3, MaterialPresets.BuiltinShadingCount);
        Assert.Equal(BuiltinShading.Pbr,
            MaterialPresets.FindBuiltinShadingByShader("forward")?.Shading);
        Assert.Equal(BuiltinShading.Unlit,
            MaterialPresets.FindBuiltinShadingByShader("unlit")?.Shading);
        Assert.Equal(BuiltinShading.Phong,
            MaterialPresets.FindBuiltinShadingByShader("phong")?.Shading);
        Assert.Null(MaterialPresets.FindBuiltinShadingByShader("toon"));
        Assert.Equal("phong", MaterialPresets.FindBuiltinShadingByShortName("phong")?.ShaderName);
        Assert.Equal("forward", MaterialPresets.FindBuiltinShadingByShortName("pbr")?.ShaderName);
        Assert.Null(MaterialPresets.FindBuiltinShadingByShortName("forward"));

        for (int i = 0; i < MaterialPresets.BuiltinShadingCount; i++)
        {
            BuiltinShadingInfo info = MaterialPresets.BuiltinShadings[i];

            // Each made from its own builtin.
            Material made = MaterialPresets.CreateBuiltin(info.Shading, "m");
            Assert.Equal(info.ShaderName, made.ShaderName);

            // The table is in the enum's order.
            Assert.Equal(i, (int)info.Shading);
        }
    }

    private static void Near(float expected, float actual) =>
        Assert.True(System.Math.Abs(expected - actual) < 1e-5f,
            string.Create(CultureInfo.InvariantCulture, $"expected {expected}, got {actual}"));
}
