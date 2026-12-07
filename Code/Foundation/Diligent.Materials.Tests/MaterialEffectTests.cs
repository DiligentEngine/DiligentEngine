using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Shaders;
using Xunit;

namespace Diligent.Materials.Tests;

/// Effect groups: a material carries an effect's parameters as a group of its own, apart from the
/// shader's properties and its buffer, addressed as `Effect.Property`; an instance overrides them
/// apart from the material's; the material system binds each group's buffer at binding one of the
/// material's set, in the vertex stage.
public class MaterialEffectTests
{
    [Fact]
    public void AGroupFromTheEffectsTableAddressedAsEffectProperty()
    {
        ShaderEffect wind = WindTable();
        Material mat = new MaterialBuilder("card")
            .Shader("forward")
            .Color("BaseColor", new Float4(1, 1, 1, 1))
            .Effect(wind)
            .Build();

        // The group is not a property, nor in the shader's buffer.
        Assert.Equal(1, mat.PropertyCount);
        Assert.Equal(16u, mat.UniformDataSize);
        Assert.Equal(1, mat.EffectGroupCount);

        MaterialEffectGroup group = mat.GetEffectGroup(0);
        Assert.Equal("Wind", group.Name);
        Assert.Equal(ShaderFlags.Wind, group.Flag);
        Assert.Equal(16u, group.UniformSize);

        // The table's defaults.
        Near(0.0f, FloatAt(group, 0));
        Near(1.0f, FloatAt(group, 4));
        Near(1.0f, FloatAt(group, 8));
        Assert.False(group.IsActiveByDefault);

        mat.SetDefaultFloat("Wind.Strength", 0.25f);
        Assert.True(group.IsActiveByDefault);
        Assert.True(mat.FindEffectProperty("Wind.Height", out MaterialPropertyDef height,
            out int index));
        Assert.Equal(0, index);
        Assert.Equal(8u, height.Offset);
        Assert.False(mat.FindEffectProperty("Wind.Gust", out _, out _));
        Assert.False(mat.FindEffectProperty("Fog.Strength", out _, out _));

        // A property's name has no dot.
        Assert.False(mat.FindEffectProperty("BaseColor", out _, out _));

        // Adopting the effects a shader declares: kept (values and all) while it declares the
        // flag, dropped when it does not.
        ShaderEffect[] table = [wind];
        mat.AdoptDeclaredEffects(table, ShaderFlags.Skinned | ShaderFlags.Wind);
        Assert.Equal(1, mat.EffectGroupCount);
        Near(0.25f, FloatAt(mat.GetEffectGroup(0), 0));

        mat.AdoptDeclaredEffects(table, ShaderFlags.Skinned);
        Assert.Equal(0, mat.EffectGroupCount);

        // And a shader that declares it gives a material without the group one, at the defaults.
        mat.AdoptDeclaredEffects(table, ShaderFlags.Wind);
        Assert.Equal(1, mat.EffectGroupCount);
        Assert.False(mat.GetEffectGroup(0).IsActiveByDefault);
    }

    [Fact]
    public void AnInstanceOverridesAGroupsValuesApartFromTheMaterials()
    {
        ShaderEffect wind = WindTable();
        Material mat = new MaterialBuilder("card")
            .Shader("forward")
            .Float("Roughness", 0.5f)
            .Effect(wind)
            .Build();

        using MaterialInstance instance = new MaterialInstance(mat);
        Near(1.0f, FloatAt(instance.EffectData(0), 4));

        instance.ClearUniformDirty();
        instance.SetFloat("Wind.Speed", 6.0f);
        Assert.True(instance.IsUniformDirty);
        Near(6.0f, FloatAt(instance.EffectData(0), 4));

        // The material untouched, and so is the shader's buffer.
        Near(1.0f, FloatAt(mat.GetEffectGroup(0), 4));
        Near(0.5f, FloatAt(instance.UniformData, 0));

        // Wider than the parameter: refused.
        instance.SetFloat4("Wind.Speed", new Float4(9, 9, 9, 9));
        Near(6.0f, FloatAt(instance.EffectData(0), 4));

        // The old name reaches nothing.
        instance.SetFloat("WindSpeed", 3.0f);
        Near(6.0f, FloatAt(instance.EffectData(0), 4));

        instance.ResetProperty("Wind.Speed");
        Near(1.0f, FloatAt(instance.EffectData(0), 4));

        instance.SetFloat("Wind.Strength", 0.4f);
        instance.SetFloat("Wind.Height", 2.0f);
        instance.ResetEffects();
        Near(0.0f, FloatAt(instance.EffectData(0), 0));
        Near(1.0f, FloatAt(instance.EffectData(0), 8));
    }

    [Fact]
    public void AnEffectGroupTakesItsOwnBufferInTheMaterialsSet()
    {
        using MaterialSystemFixture fixture = new MaterialSystemFixture();
        ShaderEffect wind = WindTable();

        Material plain = new MaterialBuilder("plain")
            .Shader("forward")
            .Color("BaseColor", new Float4(1, 1, 1, 1))
            .Texture("AlbedoMap")
            .Sampler("MainSampler")
            .Build();

        Material card = new MaterialBuilder("card")
            .Shader("forward")
            .Color("BaseColor", new Float4(1, 1, 1, 1))
            .Texture("AlbedoMap")
            .Sampler("MainSampler")
            .Effect(wind)
            .Build();

        BindGroupLayoutHandle plainLayout = fixture.System.GetOrCreateLayout(plain);
        BindGroupLayoutHandle cardLayout = fixture.System.GetOrCreateLayout(card);
        Assert.True(plainLayout.IsValid);
        Assert.True(cardLayout.IsValid);

        // The group makes it another layout.
        Assert.NotEqual(plainLayout, cardLayout);

        card.SetDefaultFloat("Wind.Strength", 0.3f);
        using MaterialInstance instance = new MaterialInstance(card);
        instance.SetFloat("Wind.Speed", 4.0f);
        Assert.True(fixture.System.PrepareInstance(instance).IsValid);

        // A later override rewrites it.
        instance.SetFloat("Wind.Height", 0.5f);
        Assert.True(fixture.System.PrepareInstance(instance).IsValid);

        // Handed over for retirement with the uniform buffer, then gone from the system; it holds
        // the instance's values, by the effect's offsets.
        List<BufferHandle> detached = [];
        fixture.System.DetachEffectBuffers(instance, detached);
        BufferHandle buffer = Assert.Single(detached);

        unsafe
        {
            byte* written = (byte*)fixture.Device.Map(buffer);
            Assert.True(written != null);
            ReadOnlySpan<byte> bytes = new ReadOnlySpan<byte>(written, 16);
            Near(0.3f, MemoryMarshal.Read<float>(bytes));
            Near(4.0f, MemoryMarshal.Read<float>(bytes[4..]));
            Near(0.5f, MemoryMarshal.Read<float>(bytes[8..]));
            fixture.Device.Unmap(buffer);
        }

        List<BufferHandle> again = [];
        fixture.System.DetachEffectBuffers(instance, again);
        Assert.Empty(again);

        fixture.Device.DestroyBuffer(ref buffer);
    }

    /// An effect's table, as the shader system serves it from an effect block.
    private static ShaderEffect WindTable()
    {
        ShaderEffectBlock block = new ShaderEffectBlock();
        ShaderProperties.ParseEffect(
            "effect Wind : WIND\n{\n    float Strength = 0 [0, 2] (gate);\n"
            + "    float Speed = 1 [0, 20];\n    float Height = 1 [0.01, 100];\n}\n", 0, block);
        Assert.True(block.IsOk);

        ShaderEffect effect = new ShaderEffect();
        block.Effect.CopyTo(effect);
        return effect;
    }

    private static float FloatAt(MaterialEffectGroup group, uint offset) =>
        FloatAt(CollectionsMarshal.AsSpan(group.Defaults), offset);

    private static float FloatAt(ReadOnlySpan<byte> bytes, uint offset) =>
        (((int)offset + sizeof(float)) > bytes.Length)
            ? -1.0f
            : MemoryMarshal.Read<float>(bytes[(int)offset..]);

    private static void Near(float expected, float actual) =>
        Assert.True(System.Math.Abs(expected - actual) < 1e-5f,
            string.Create(CultureInfo.InvariantCulture, $"expected {expected}, got {actual}"));
}
