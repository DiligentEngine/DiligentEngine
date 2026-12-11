using System;
using System.Text;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Materials.Resource;
using Diligent.Pipeline.Core;
using Diligent.Shaders;
using Diligent.Shaders.Resource;
using Diligent.VFS;
using Diligent.Xml.Serialization;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.IO.Path;
using static Diligent.Core.Math;

namespace Diligent.Materials.Pipeline.Tests;

/// The effect groups across the material pipeline: they follow the shader's vertex variants (a
/// material moved between two shaders that declare WIND keeps its Wind group, values and all; one
/// moved to a shader that does not, loses it), and a stored sample material of data version three
/// reads, migrates its wind lanes into a Wind group, and cooks.
public sealed class MaterialEffectCookTests
{
    private const string Root = "scratch_materials_effects";

    /// What the stored sample names its types, which is the Beef's spelling: the file is tracked
    /// content, so the case substitutes the names and their hashes rather than rewriting the asset.
    /// The content migration is its own piece of work.
    private const string BeefAssetType = "Sedulous.Materials.Pipeline.MaterialAsset";
    private const string BeefAssetTypeId = "6954260022368370024";
    private const string BeefSourceTypeId = "14214410887517557523";

    [Fact]
    public void AMaterialKeepsItsWindGroupOnAShaderThatDeclaresWindAndLosesItOnOneThatDoesNot()
    {
        ShaderEffect wind = WindTable();
        Material card = MaterialPresets.CreatePbr("card");
        card.AddEffectGroup(wind);
        card.SetDefaultFloat("Wind.Strength", 0.4f);
        MaterialSource source = new MaterialSource();
        MaterialSource.FromMaterial(card, Guid.Empty, source);
        Assert.Single(source.Effects);

        // Built-in to built-in: Phong's vertex stage declares WIND as PBR's does.
        MaterialShaderLayout.SetBuiltInShader(source, BuiltinShading.Phong);
        Assert.Single(source.Effects);
        Assert.Equal("Wind", source.Effects[0].Name);
        Assert.True(Abs(WindValueOf(source) - 0.4f) < 1e-5f);

        // To a custom shader whose vertex stage declares WIND: kept.
        ShaderPropertiesBlock block = new ShaderPropertiesBlock();
        ShaderProperties.Parse("properties {\n  Color BaseColor = (1, 1, 1, 1);\n}\n", block);
        Assert.True(block.IsOk);
        ShaderSource sways = new ShaderSource
        {
            Name = "sways",
        };
        sways.SetProperties(block);
        sways.VertexVariantMask = (uint)(ShaderFlags.Skinned | ShaderFlags.Wind);
        MaterialShaderLayout.SetShader(source,
            new Guid("00000001-0002-0000-0000-000000000000"), sways);
        Assert.Single(source.Effects);
        Assert.True(Abs(WindValueOf(source) - 0.4f) < 1e-5f);

        // To one that does not: dropped.
        ShaderSource still = new ShaderSource
        {
            Name = "still",
        };
        still.SetProperties(block);
        still.VertexVariantMask = (uint)ShaderFlags.Skinned;
        MaterialShaderLayout.SetShader(source,
            new Guid("00000003-0004-0000-0000-000000000000"), still);
        Assert.Empty(source.Effects);

        // Back on a built-in: no group to carry, so none (the factory gives it the effect's defaults
        // where it has the shader system).
        MaterialShaderLayout.SetBuiltInShader(source, BuiltinShading.Pbr);
        Assert.Empty(source.Effects);
    }

    /// A stored Lamplight material, the file as it is tracked (data version three, the wind in PBR's
    /// lanes, off): it reads, migrates into a Wind group holding the lanes' values, and cooks to a
    /// source of today's PBR layout.
    [Fact]
    public void AStoredSampleMaterialReadsMigratesAndCooks()
    {
        string dataRoot = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, dataRoot);
        string stored = Join(dataRoot,
            "SampleProjects/Lamplight/Content/Models/Grounds/HayBale/Hay.xasset");
        Assert.True(FileExists(stored), stored);
        string text = System.IO.File.ReadAllText(stored);
        Assert.Contains(BeefAssetType, text, StringComparison.Ordinal);
        text = text.Replace(BeefAssetType, typeof(MaterialAsset).FullName!,
            StringComparison.Ordinal);
        text = text.Replace(BeefAssetTypeId, MaterialAsset.StableTypeId.ToString(),
            StringComparison.Ordinal);
        text = text.Replace(BeefSourceTypeId, MaterialSource.StableTypeId.ToString(),
            StringComparison.Ordinal);

        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        try
        {
            Assert.True(WriteFile(Join(Root, "Hay.xasset"), Encoding.UTF8.GetBytes(text)).IsOk);

            MaterialResources.RegisterAll();
            MaterialsPipeline.RegisterAll();
            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory xml = (stream, mode) => new XmlSerializerContext(stream, mode);
            ContentDatabase database = new ContentDatabase(mount, xml, "xasset");
            Instance? instance =
                database.GetInstance(Guid.Parse("d77e0467-d328-1449-b382-c962ce16a789"));
            Assert.NotNull(instance);
            MaterialAsset? asset = instance.ReadObject() as MaterialAsset;
            Assert.NotNull(asset);

            MaterialSource source = asset.Source;
            Assert.Equal("forward", source.ShaderName);
            foreach (string name in source.PropertyNames)
            {
                Assert.False(name.StartsWith("Wind", StringComparison.Ordinal), name);
            }

            Assert.Single(source.Effects);
            Assert.Equal("Wind", source.Effects[0].Name);

            // The lanes' stored values (24, 28 and 60 in its buffer): off, still, the default
            // height.
            Assert.Equal(0.0f, WindValueOf(source, 0));
            Assert.Equal(0.0f, WindValueOf(source, 4));
            Assert.Equal(1.0f, WindValueOf(source, 8));
            Assert.True(ForwardMaterialContract.IsComplete(source, out _));

            // Cooked: today's PBR table, the group carried.
            string cookedRoot = Join(Root, "cooked");
            _ = CreateDirectory(cookedRoot);
            NativeFileSystem cookedMount = new NativeFileSystem(cookedRoot);
            SerializerFactory binary =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase cookedDatabase =
                new ContentDatabase(cookedMount, binary, "rasset");
            Instance output = cookedDatabase.RootGroup.CreateInstance("Hay",
                "Diligent.Materials.Resource.MaterialSource")!;
            AssetBuildContext context = new AssetBuildContext
            {
                Output = output,
            };
            Assert.True(new MaterialAssetBuilder().Build(asset, context).IsOk);
            MaterialSource? cooked = cookedDatabase.ReadObject(output.Id) as MaterialSource;
            Assert.NotNull(cooked);
            Material pbr = MaterialPresets.CreatePbr("today");
            Assert.Equal(pbr.PropertyCount, cooked.PropertyNames.Count);
            Assert.Single(cooked.Effects);
            Assert.Equal("Wind", cooked.Effects[0].Name);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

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

    /// The float at `offset` in the source's first group (Wind: Strength 0, Speed 4, Height 8).
    private static float WindValueOf(MaterialSource source, int offset = 0)
    {
        if ((source.Effects.Count == 0)
            || (source.Effects[0].Values.Count < offset + sizeof(float)))
        {
            return -1.0f;
        }

        return System.Buffers.Binary.BinaryPrimitives.ReadSingleLittleEndian(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(
                source.Effects[0].Values)[offset..]);
    }
}
