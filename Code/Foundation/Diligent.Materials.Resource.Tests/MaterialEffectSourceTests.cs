using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Shaders;
using Xunit;

namespace Diligent.Materials.Resource.Tests;

/// Effect groups stored: a version three PBR material's wind lanes migrate into a Wind group as
/// it is read, a material's groups round trip, and the factory with the shader system gives a
/// material the effects its shader declares.
public class MaterialEffectSourceTests
{
    /// The Wind effect's table, as the shader system serves it.
    public static ShaderEffect WindTable()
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

    [Fact]
    public void AVersionThreePbrMaterialsWindLanesMigrateIntoAWindGroup()
    {
        MaterialSource source = new MaterialSource();
        LegacyPbrSource(source, 0.3f, 2.0f, 0.7f);
        Assert.Equal(3, IndexOfName(source.PropertyNames, "WindStrength"));
        int before = source.PropertyNames.Count;
        int bytes = source.UniformDefaults.Count;

        source.MigrateWindLanes();
        Assert.True(IndexOfName(source.PropertyNames, "WindStrength") < 0);
        Assert.True(IndexOfName(source.PropertyNames, "WindSpeed") < 0);
        Assert.True(IndexOfName(source.PropertyNames, "WindHeight") < 0);
        Assert.Equal(before - 3, source.PropertyNames.Count);
        Assert.Equal(source.PropertyNames.Count, source.PropertyTypes.Count);
        Assert.Equal(source.PropertyNames.Count, source.PropertyOffsets.Count);
        Assert.Equal(source.PropertyNames.Count, source.PropertySizes.Count);
        Assert.Equal(source.PropertyNames.Count, source.PropertyBindings.Count);

        // The rest unmoved, the buffer's bytes as they were (the lanes are padding now).
        int emissive = IndexOfName(source.PropertyNames, "EmissiveColor");
        Assert.True(emissive >= 0);
        Assert.Equal(32u, source.PropertyOffsets[emissive]);
        Assert.Equal(bytes, source.UniformDefaults.Count);

        // Laid out as today's CreatePbr is: the same table, so it is complete and draws as one.
        Material pbr = MaterialPresets.CreatePbr("today");
        MaterialSource today = new MaterialSource();
        MaterialSource.FromMaterial(pbr, default, today);
        Assert.Equal(source.PropertyNames.Count, today.PropertyNames.Count);
        for (int i = 0; i < today.PropertyNames.Count; i++)
        {
            Assert.Equal(today.PropertyNames[i], source.PropertyNames[i]);
            Assert.Equal(today.PropertyOffsets[i], source.PropertyOffsets[i]);
            Assert.Equal(today.PropertyBindings[i], source.PropertyBindings[i]);
        }

        Assert.True(ForwardMaterialContract.IsComplete(source, out _));

        // The Wind group, holding the lanes' values.
        MaterialEffectGroupSource wind = Assert.Single(source.Effects);
        Assert.Equal("Wind", wind.Name);
        Assert.Equal((uint)ShaderFlags.Wind, wind.Flag);
        Assert.Equal(0u, wind.GateIndex);
        Assert.Equal(16u, wind.UniformSize);
        Assert.Equal(3, wind.PropertyNames.Count);
        Assert.Equal("Strength", wind.PropertyNames[0]);
        Assert.Equal("Speed", wind.PropertyNames[1]);
        Assert.Equal("Height", wind.PropertyNames[2]);
        Assert.True(Near(FloatAt(wind.Values, 0), 0.3f));
        Assert.True(Near(FloatAt(wind.Values, 4), 2.0f));
        Assert.True(Near(FloatAt(wind.Values, 8), 0.7f));

        // Idempotent: nothing left to migrate, the group kept once.
        source.MigrateWindLanes();
        Assert.Single(source.Effects);
        Assert.Equal(before - 3, source.PropertyNames.Count);

        // A custom shader's material keeps properties of those names: they are its own.
        MaterialSource custom = new MaterialSource();
        LegacyPbrSource(custom, 0.3f, 2.0f, 0.7f);
        custom.ShaderId = Guid.NewGuid(); // any custom shader
        custom.MigrateWindLanes();
        Assert.Equal(3, IndexOfName(custom.PropertyNames, "WindStrength"));
        Assert.Empty(custom.Effects);
    }

    [Fact]
    public void ReadingMigratesAStoredPbrMaterialAndTheGroupRoundTrips()
    {
        MaterialSource legacy = new MaterialSource();

        // What every stored material holds: wind off.
        LegacyPbrSource(legacy, 0.0f, 0.0f, 1.0f);
        MaterialSource read = new MaterialSource();
        RoundTrip(legacy, read);
        Assert.True(IndexOfName(read.PropertyNames, "WindStrength") < 0);
        Assert.Single(read.Effects);
        Assert.True(Near(FloatAt(read.Effects[0].Values, 0), 0.0f));
        Assert.True(Near(FloatAt(read.Effects[0].Values, 8), 1.0f));

        // And the runtime material carries it, off.
        Material material = read.ToMaterial("forward");
        Assert.Equal(1, material.EffectGroupCount);
        Assert.Equal("Wind", material.GetEffectGroup(0).Name);
        Assert.Equal(ShaderFlags.Wind, material.GetEffectGroup(0).Flag);
        Assert.False(material.GetEffectGroup(0).IsActiveByDefault);

        // A material's groups round trip through FromMaterial and the stream.
        material.SetDefaultFloat("Wind.Strength", 0.5f);
        MaterialSource again = new MaterialSource();
        MaterialSource.FromMaterial(material, default, again);
        MaterialSource back = new MaterialSource();
        RoundTrip(again, back);
        Assert.Single(back.Effects);
        Assert.True(Near(FloatAt(back.Effects[0].Values, 0), 0.5f));
        Assert.Equal(3, back.Effects[0].PropertyOffsets.Count);
    }

    [Fact]
    public void WithTheShaderSystemTheFactoryGivesAMaterialTheEffectsItsShaderDeclares()
    {
        using MaterialFixture fixture = new MaterialFixture("scratch_mat_effect_db");

        // A PBR material saved without a group (made where no table was at hand).
        Material pbr = MaterialPresets.CreatePbr("sways");
        MaterialSource sways = new MaterialSource();
        MaterialSource.FromMaterial(pbr, default, sways);
        sways.ShaderName = "forward";
        Guid swaysId = fixture.CookMaterial("sways", sways);

        // A material carrying a group on a shader that does not declare WIND.
        ShaderEffect wind = WindTable();
        Material still = MaterialPresets.CreateUnlit("still", new Float4(1, 1, 1, 1),
            "still_shader");
        still.AddEffectGroup(wind);
        MaterialSource stillSource = new MaterialSource();
        MaterialSource.FromMaterial(still, default, stillSource);
        Guid stillId = fixture.CookMaterial("still", stillSource);

        // A game's shader system: the pack's lattices and effect tables, no compiler.
        CookedShaderPack pack = new CookedShaderPack();
        Assert.True(pack.AddEffect(wind, out _));
        pack.AddDeclaredMask("forward", Diligent.Shaders.ShaderStage.Vertex,
            ShaderFlags.Skinned | ShaderFlags.Wind);
        pack.AddDeclaredMask("still_shader", Diligent.Shaders.ShaderStage.Vertex,
            ShaderFlags.Skinned);
        fixture.Shaders.SetCookedPack(pack);
        try
        {
            Assert.Equal(ShaderFlags.Skinned | ShaderFlags.Wind,
                fixture.Shaders.DeclaredVariants("forward",
                    Diligent.Shaders.ShaderStage.Vertex));

            MaterialFactory withSystem = new MaterialFactory(fixture.Shaders);
            fixture.Manager.RemoveFactory(fixture.Materials);
            fixture.Manager.AddFactory(withSystem);
            try
            {
                Proxy<Material> swaysMaterial = fixture.Manager.Bind<Material>(swaysId);
                Assert.NotNull(swaysMaterial.Get);
                Assert.Equal(1, swaysMaterial.Get.EffectGroupCount);
                Assert.Equal("Wind", swaysMaterial.Get.GetEffectGroup(0).Name);
                Assert.False(swaysMaterial.Get.GetEffectGroup(0).IsActiveByDefault,
                    "the effect's defaults: off");

                Proxy<Material> stillMaterial = fixture.Manager.Bind<Material>(stillId);
                Assert.NotNull(stillMaterial.Get);
                Assert.Equal(0, stillMaterial.Get.EffectGroupCount);
            }
            finally
            {
                fixture.Manager.RemoveFactory(withSystem);
                fixture.Manager.AddFactory(fixture.Materials);
            }
        }
        finally
        {
            fixture.Shaders.SetCookedPack(null);
        }
    }

    /// An authoring tool with the effects' tables (the material page, material_set_shader) lays
    /// a source's groups on them as the factory does a runtime material's: a declared effect the
    /// source lacks a group for gains one at its defaults, a group carried keeps its values, a
    /// group whose effect is not declared goes, and no effects leave the stored groups as they
    /// are.
    [Fact]
    public void AdoptDeclaredEffectsGivesASourceTheGroupsItsShaderDeclaresKeepingValues()
    {
        ShaderEffectLibrary library = new ShaderEffectLibrary();
        ShaderEffect wind = WindTable();
        Assert.True(library.Add(wind, out _));
        ShaderFlags declares = ShaderFlags.Skinned | ShaderFlags.Wind;

        // Made where no table was at hand (every new material): no group, then the effect's
        // defaults.
        Material pbr = MaterialPresets.CreatePbr("fresh");
        MaterialSource fresh = new MaterialSource();
        MaterialSource.FromMaterial(pbr, default, fresh);
        Assert.Empty(fresh.Effects);
        fresh.AdoptDeclaredEffects(library.All, declares);
        MaterialEffectGroupSource group = Assert.Single(fresh.Effects);
        Assert.Equal("Wind", group.Name);
        Assert.Equal((uint)ShaderFlags.Wind, group.Flag);
        Assert.Equal(3, group.PropertyNames.Count);
        Assert.True(Near(FloatAt(group.Values, group.PropertyOffsets[0]), 0.0f),
            "Strength: off");
        Assert.True(Near(FloatAt(group.Values, group.PropertyOffsets[1]), 1.0f), "Speed");

        // A group carried keeps its values.
        Material windy = MaterialPresets.CreatePbr("windy");
        windy.AddEffectGroup(wind);
        windy.SetDefaultFloat("Wind.Strength", 0.6f);
        MaterialSource kept = new MaterialSource();
        MaterialSource.FromMaterial(windy, default, kept);
        kept.AdoptDeclaredEffects(library.All, declares);
        Assert.Single(kept.Effects);
        Assert.True(Near(FloatAt(kept.Effects[0].Values, kept.Effects[0].PropertyOffsets[0]),
            0.6f));

        // No effects say nothing: the group stands.
        kept.AdoptDeclaredEffects(default, ShaderFlags.Skinned);
        Assert.Single(kept.Effects);

        // A shader that does not declare WIND: the group goes.
        kept.AdoptDeclaredEffects(library.All, ShaderFlags.Skinned);
        Assert.Empty(kept.Effects);
    }

    private static float FloatAt(List<byte> bytes, uint offset)
    {
        if ((int)offset + sizeof(float) > bytes.Count)
        {
            return -1.0f;
        }

        return MemoryMarshal.Read<float>(CollectionsMarshal.AsSpan(bytes)[(int)offset..]);
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < 1e-5f;

    private static int IndexOfName(List<string> names, string name)
    {
        for (int i = 0; i < names.Count; i++)
        {
            if (string.Equals(names[i], name, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// A PBR material as data version three stored it: the wind in the buffer's spare lanes.
    private static void LegacyPbrSource(MaterialSource outSource, float strength, float speed,
        float height)
    {
        MaterialBuilder builder = new MaterialBuilder("grass");
        Material old = builder
            .Shader("forward")
            .VertexLayout(VertexLayoutType.Mesh)
            .Color("BaseColor", new Float4(0.2f, 0.6f, 0.2f, 1.0f))
            .Float("Metallic", 0.0f)
            .Float("Roughness", 0.8f)
            .Float("WindStrength", strength)
            .Float("WindSpeed", speed)
            .ColorHdr("EmissiveColor", new Float4(0, 0, 0, 1))
            .Float("OcclusionStrength", 1.0f)
            .Float("NormalScale", 1.0f)
            .Float("AlphaCutoff", 0.5f)
            .Float("WindHeight", height)
            .Texture("AlbedoMap")
            .Texture("NormalMap")
            .Texture("MetallicRoughnessMap")
            .Texture("OcclusionMap")
            .Texture("EmissiveMap")
            .Sampler("MainSampler")
            .Build();

        MaterialSource.FromMaterial(old, default, outSource);
        outSource.ShaderName = "forward";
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
