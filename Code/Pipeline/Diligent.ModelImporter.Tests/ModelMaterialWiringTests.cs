using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Materials.Pipeline;
using Diligent.Materials.Resource;
using Diligent.Models;
using Diligent.Materials;
using Diligent.Textures.Pipeline;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.Math;

namespace Diligent.ModelImporter.Tests;

/// What an imported material carries.
///
/// Every authored texture is wired into the material's OWN source rather than only into the model's
/// composite: a material picked straight out of the browser once rendered untextured because only
/// the model spawn path bound anything.
[Collection("ModelImporter")]
public sealed class ModelMaterialWiringTests
{
    /// One texture, as the base colour of leaves tested at 0.5, leaves tested at 0.3, and a veil
    /// blending with it.
    private const string Shrub = """
        {"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0]}],"nodes":[{"mesh":0}],"meshes":[{"primitives":[{"attributes":{"POSITION":0,"TEXCOORD_0":1},"material":0},{"attributes":{"POSITION":0,"TEXCOORD_0":1},"material":1},{"attributes":{"POSITION":0,"TEXCOORD_0":1},"material":2}]}],"materials":[{"name":"LeavesHalf","alphaMode":"MASK","alphaCutoff":0.5,"pbrMetallicRoughness":{"baseColorTexture":{"index":0}}},{"name":"LeavesLow","alphaMode":"MASK","alphaCutoff":0.3,"pbrMetallicRoughness":{"baseColorTexture":{"index":0}}},{"name":"Veil","alphaMode":"BLEND","pbrMetallicRoughness":{"baseColorTexture":{"index":0}}}],"textures":[{"source":0}],"images":[{"name":"leaf","uri":"leaf.png"}],"buffers":[{"byteLength":60,"uri":"data:application/octet-stream;base64,AAAAAAAAAAAAAAAAAACAPwAAAAAAAAAAAAAAAAAAgD8AAAAAAAAAAAAAAAAAAIA/AAAAAAAAAAAAAIA/"}],"bufferViews":[{"buffer":0,"byteOffset":0,"byteLength":36},{"buffer":0,"byteOffset":36,"byteLength":24}],"accessors":[{"bufferView":0,"componentType":5126,"count":3,"type":"VEC3","min":[0,0,0],"max":[1,1,0]},{"bufferView":1,"componentType":5126,"count":3,"type":"VEC2"}]}
        """;

    /// Each authored slot reaches the material, naming the texture asset the same import created, so
    /// the material is self contained.
    [Fact]
    public void EveryAuthoredTextureIsWiredIntoTheMaterialSource()
    {
        using ImportFixture fixture = new ImportFixture("scratch_model_material_wiring");
        string dropped = fixture.WriteDroppedFile("character.glb", "x");

        LoadedModel prepared = new LoadedModel();
        ModelFixture.Character(prepared.Model);

        ModelFileImporter importer = new ModelFileImporter();
        Result<Instance> imported = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, null, prepared, null);
        Assert.True(imported.IsOk);
        Group group = imported.Value.OwningGroup;

        MaterialSource source = ReadMaterial(group, "Skin");

        // A built in shader, so no cook is needed.
        Assert.Equal("forward", source.ShaderName);

        Assert.Equal(group.GetInstance("Texture")!.Id, SlotId(source, "AlbedoMap"));
        Assert.Equal(group.GetInstance("Occlusion")!.Id, SlotId(source, "OcclusionMap"));
    }

    /// Authored pipeline state comes across: a masked material is an alpha tested cutout, and a
    /// double sided one stops culling.
    [Fact]
    public void TheAuthoredPipelineStateComesAcross()
    {
        using ImportFixture fixture = new ImportFixture("scratch_model_material_state");
        string dropped = fixture.WriteDroppedFile("foliage.glb", "x");

        LoadedModel prepared = new LoadedModel();
        Models.Model model = prepared.Model;
        ModelMaterial leaf = new ModelMaterial
        {
            Name = "Leaf",
            AlphaMode = AlphaMode.Mask,
            DoubleSided = true,
        };
        _ = model.AddMaterial(leaf);

        ModelMaterial glass = new ModelMaterial
        {
            Name = "Glass",
            AlphaMode = AlphaMode.Blend,
        };
        _ = model.AddMaterial(glass);

        ModelMesh mesh = MeshFixture.Row("Card", 0.0f, 3, [0, 1, 2]);
        mesh.AddPart(new ModelMeshPart(0, 3, 0));
        _ = model.AddMesh(mesh);
        model.CalculateBounds();

        ModelFileImporter importer = new ModelFileImporter();
        Result<Instance> imported = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, null, prepared, null);
        Assert.True(imported.IsOk);
        Group group = imported.Value.OwningGroup;

        MaterialSource leafSource = ReadMaterial(group, "Leaf");
        Assert.Equal(BlendMode.Masked, leafSource.BlendMode);
        Assert.Equal(CullModeConfig.None, leafSource.CullMode);

        MaterialSource glassSource = ReadMaterial(group, "Glass");
        Assert.Equal(BlendMode.AlphaBlend, glassSource.BlendMode);
        Assert.Equal(CullModeConfig.Back, glassSource.CullMode);
    }

    /// A format supplying metalness and roughness SEPARATELY gets one baked packed texture, created
    /// once for the pair and wired into the packed slot.
    [Fact]
    public void SeparateMetalAndRoughMapsBakeOnceAndWireIn()
    {
        using ImportFixture fixture = new ImportFixture("scratch_model_material_packed");
        string dropped = fixture.WriteDroppedFile("metal.fbx", "x");

        LoadedModel prepared = new LoadedModel();
        Models.Model model = prepared.Model;
        int rough = model.AddTexture(MeshFixture.Gray(200, "rough"));
        int metal = model.AddTexture(MeshFixture.Gray(60, "metal"));

        foreach (string name in new[] { "PartA", "PartB" })
        {
            ModelMaterial material = new ModelMaterial
            {
                Name = name,
                SeparateRoughnessTextureIndex = rough,
                SeparateMetalnessTextureIndex = metal,
            };
            _ = model.AddMaterial(material);
        }

        ModelMesh mesh = MeshFixture.Row("Body", 0.0f, 3, [0, 1, 2]);
        mesh.AddPart(new ModelMeshPart(0, 3, 0));
        _ = model.AddMesh(mesh);
        model.CalculateBounds();

        ModelFileImporter importer = new ModelFileImporter();
        Result<Instance> imported = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, null, prepared, null);
        Assert.True(imported.IsOk);
        Group group = imported.Value.OwningGroup;

        Instance? packed = group.GetInstance($"mr.packed.{rough}.{metal}");
        Assert.NotNull(packed);

        // BOTH materials name the same baked texture: the bake is cached by the pair, so two
        // materials sharing the maps do not each get a copy of it.
        Assert.Equal(packed.Id, SlotId(ReadMaterial(group, "PartA"), "MetallicRoughnessMap"));
        Assert.Equal(packed.Id, SlotId(ReadMaterial(group, "PartB"), "MetallicRoughnessMap"));
    }

    /// Each material made on the built-in its shading model names, as its file authored it, by the
    /// one function both cooks make materials with. Glass (transmission) draws blended.
    [Fact]
    public void AMaterialIsMadeOnTheBuiltInItsShadingModelNamesItsMapsWired()
    {
        Models.Model model = new Models.Model();
        ModelMaterial phong = Add(model, ShadingModel.Phong);
        phong.SpecularColor = new Float3(0.5f, 0.25f, 0.125f);
        phong.SpecularTextureIndex = 2;
        phong.Shininess = 32.0f;
        ModelMaterial lambert = Add(model, ShadingModel.Lambert);

        // A Lambert material has no highlight, whatever it says.
        lambert.SpecularColor = new Float3(0.5f, 0.5f, 0.5f);
        lambert.SpecularTextureIndex = 2;
        _ = Add(model, ShadingModel.Unlit);
        ModelMaterial pbr = Add(model, ShadingModel.Pbr);
        pbr.SeparateRoughnessTextureIndex = 3;
        pbr.OcclusionTextureIndex = 4;

        List<Guid> textures = [];
        for (byte t = 1; t <= 5; t++)
        {
            textures.Add(new Guid(t, 0, 0, 0, 0, 0, 0, 0, 0, 0, t));
        }

        int bakes = 0;
        Guid Packed(int roughIndex, int metalIndex)
        {
            bakes++;
            return new Guid(9, 0, 0, 0, 0, 0, 0, 0, 0, 0, 9);
        }

        MaterialAsset onPhong = new MaterialAsset();
        ModelMaterialBuild.Build(model, model.Materials[0], "m", textures, Packed, onPhong);
        Assert.Equal("phong", onPhong.Source.ShaderName);
        Assert.Equal("AlbedoMap NormalMap SpecularMap", Slots(onPhong));
        Assert.True(Abs(Uniform(onPhong, "SpecularColor").Y - 0.25f) < 1e-5f);
        Assert.True(Abs(Uniform(onPhong, "Shininess").X - 32.0f) < 1e-5f);

        MaterialAsset onLambert = new MaterialAsset();
        ModelMaterialBuild.Build(model, model.Materials[1], "m", textures, Packed, onLambert);
        Assert.Equal("phong", onLambert.Source.ShaderName);
        Assert.True(Slots(onLambert) == "AlbedoMap NormalMap",
            "no highlight, so no specular map");
        Assert.Equal(0.0f, Uniform(onLambert, "SpecularColor").X);

        MaterialAsset onUnlit = new MaterialAsset();
        ModelMaterialBuild.Build(model, model.Materials[2], "m", textures, Packed, onUnlit);
        Assert.Equal("unlit", onUnlit.Source.ShaderName);
        Assert.Equal("AlbedoMap", Slots(onUnlit));

        MaterialAsset onPbr = new MaterialAsset();
        ModelMaterialBuild.Build(model, model.Materials[3], "m", textures, Packed, onPbr);
        Assert.Equal("forward", onPbr.Source.ShaderName);
        Assert.Equal("AlbedoMap NormalMap OcclusionMap MetallicRoughnessMap", Slots(onPbr));
        Assert.True(bakes == 1,
            "its separate rough map baked into the packed one by the caller");
        Assert.Equal(BlendMode.Opaque, onPbr.Source.BlendMode);

        // Glass (transmission): the engine does not refract, so it draws blended, as see-through as
        // it transmits, down to the opacity a pane keeps. A masked one stays masked.
        ModelMaterial glass = Add(model, ShadingModel.Pbr);
        glass.Transmission = 1.0f;
        MaterialAsset onGlass = new MaterialAsset();
        ModelMaterialBuild.Build(model, glass, "m", textures, Packed, onGlass);
        Assert.Equal(BlendMode.AlphaBlend, onGlass.Source.BlendMode);
        Assert.True(Abs(Uniform(onGlass, "BaseColor").W
            - ModelMaterialBuild.TransmissiveMinOpacity) < 1e-5f);
        glass.Transmission = 0.5f;
        MaterialAsset halfGlass = new MaterialAsset();
        ModelMaterialBuild.Build(model, glass, "m", textures, Packed, halfGlass);
        Assert.True(Abs(Uniform(halfGlass, "BaseColor").W
            - (1.0f - (0.5f * (1.0f - ModelMaterialBuild.TransmissiveMinOpacity)))) < 1e-5f);
        glass.AlphaMode = AlphaMode.Mask;
        MaterialAsset maskedGlass = new MaterialAsset();
        ModelMaterialBuild.Build(model, glass, "m", textures, Packed, maskedGlass);
        Assert.Equal(BlendMode.Masked, maskedGlass.Source.BlendMode);
        Assert.True(Abs(Uniform(maskedGlass, "BaseColor").W - 1.0f) < 1e-5f);
    }

    /// A base colour shared by materials with different alpha uses is an asset per use: each tested
    /// material reads a copy keeping its own cutoff's coverage, the veil the alpha as authored.
    [Fact]
    public void ABaseColourSharedByMaterialsWithDifferentAlphaUsesIsAnAssetPerUse()
    {
        using ImportFixture fixture = new ImportFixture("scratch_gltf_alphauses");
        string dropped = fixture.WriteDroppedFile("Shrub.gltf", Shrub);

        // A 2 x 2 RGBA image, two texels opaque and two clear, beside the model.
        ReadOnlySpan<byte> leaf =
        [
            0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, 0x00, 0x00, 0x00, 0x0d, 0x49, 0x48,
            0x44, 0x52, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x02, 0x08, 0x06, 0x00, 0x00,
            0x00, 0x72, 0xb6, 0x0d, 0x24, 0x00, 0x00, 0x00, 0x11, 0x49, 0x44, 0x41, 0x54, 0x78,
            0x9c, 0x63, 0xf8, 0x0f, 0x01, 0x0c, 0x0c, 0x20, 0x02, 0xc4, 0x02, 0x00, 0x80, 0x91,
            0x0d, 0xf3, 0x7e, 0xc1, 0xff, 0xde, 0x00, 0x00, 0x00, 0x00, 0x49, 0x45, 0x4e, 0x44,
            0xae, 0x42, 0x60, 0x82,
        ];
        Assert.True(WriteFile(fixture.SubPath("leaf.png"), leaf).IsOk);

        ModelFileImporter importer = new ModelFileImporter();
        Result<Instance> imported = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, null, null, null);
        Assert.True(imported.IsOk);
        Instance instance = imported.Value;
        ModelManifestAsset? manifest = ImportFixture.ReadManifest(instance);
        Assert.NotNull(manifest);
        Assert.Equal(3, manifest.Manifest.MaterialGuid.Count);
        int textures = 0;
        foreach (Instance each in instance.OwningGroup.Instances)
        {
            textures += string.Equals(each.TypeName, "Diligent.Textures.Pipeline.TextureAsset",
                StringComparison.Ordinal) ? 1 : 0;
        }

        Assert.True(textures == 3, "the texture, and a copy for each cutoff");

        BaseColour(fixture, manifest, 0, out bool halfCoverage, out float halfReference,
            out string halfName, out Guid halfId);
        BaseColour(fixture, manifest, 1, out bool lowCoverage, out float lowReference,
            out string lowName, out Guid lowId);
        BaseColour(fixture, manifest, 2, out bool veilCoverage, out float veilReference,
            out string veilName, out Guid veilId);
        Assert.True(!veilCoverage, $"the alpha as authored, not kept at {veilReference}");
        Assert.True(halfCoverage && (Abs(halfReference - 0.5f) < 0.01f));
        Assert.True(lowCoverage && (Abs(lowReference - 0.3f) < 0.01f));
        Assert.True((halfId != lowId) && (halfId != veilId));
        Assert.True(
            halfName.StartsWith(veilName, StringComparison.Ordinal)
                && lowName.StartsWith(veilName, StringComparison.Ordinal),
            "a copy is named after the texture");
    }

    private static MaterialSource ReadMaterial(Group group, string name)
    {
        Instance? instance = group.GetInstance(name);
        Assert.True(instance != null, name);
        MaterialAsset? asset = instance.ReadObject() as MaterialAsset;
        Assert.NotNull(asset);
        return asset.Source;
    }

    private static Guid SlotId(MaterialSource source, string slot)
    {
        for (int i = 0; i < source.TextureSlots.Count; i++)
        {
            if (string.Equals(source.TextureSlots[i], slot, StringComparison.Ordinal))
            {
                return source.TextureIds[i];
            }
        }

        return Guid.Empty;
    }

    private static ModelMaterial Add(Models.Model model, ShadingModel shading)
    {
        ModelMaterial material = new ModelMaterial
        {
            Shading = shading,
            BaseColorTextureIndex = 0,
            NormalTextureIndex = 1,
        };
        _ = model.AddMaterial(material);
        return material;
    }

    private static string Slots(MaterialAsset asset)
    {
        StringBuilder text = new StringBuilder();
        foreach (string slot in asset.Source.TextureSlots)
        {
            if (text.Length != 0)
            {
                _ = text.Append(' ');
            }

            _ = text.Append(slot);
        }

        return text.ToString();
    }

    private static Float4 Uniform(MaterialAsset asset, string name)
    {
        Float4 value = new Float4(0, 0, 0, 0);
        MaterialSource source = asset.Source;
        for (int i = 0; i < source.PropertyNames.Count; i++)
        {
            if (!string.Equals(source.PropertyNames[i], name, StringComparison.Ordinal))
            {
                continue;
            }

            ReadOnlySpan<byte> bytes = CollectionsMarshal.AsSpan(source.UniformDefaults)
                .Slice((int)source.PropertyOffsets[i],
                    int.Min(Marshal.SizeOf<Float4>(), (int)source.PropertySizes[i]));
            Span<byte> into = MemoryMarshal.AsBytes(new Span<Float4>(ref value));
            bytes.CopyTo(into);
        }

        return value;
    }

    /// The texture a material reads as its base colour, and what that asset keeps.
    private static void BaseColour(ImportFixture fixture, ModelManifestAsset manifest,
        int material, out bool coverage, out float reference, out string outName, out Guid id)
    {
        Instance? materialInstance =
            fixture.Db.GetInstance(manifest.Manifest.MaterialGuid[material]);
        Assert.NotNull(materialInstance);
        MaterialAsset? asset = materialInstance.ReadObject() as MaterialAsset;
        Assert.NotNull(asset);
        id = SlotId(asset.Source, "AlbedoMap");
        Instance? texture = fixture.Db.GetInstance(id);
        Assert.NotNull(texture);
        outName = texture.Name;
        TextureAsset? textureAsset = texture.ReadObject() as TextureAsset;
        Assert.NotNull(textureAsset);
        coverage = textureAsset.PreserveAlphaCoverage;
        reference = textureAsset.AlphaCoverageReference;
        Assert.True(manifest.Manifest.MaterialAlbedo[material] == id,
            "the manifest names the same one");
    }
}
