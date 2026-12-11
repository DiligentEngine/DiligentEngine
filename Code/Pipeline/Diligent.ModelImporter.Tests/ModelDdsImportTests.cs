using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Image.DDS;
using Diligent.Imaging;
using Diligent.Models;
using Diligent.Pipeline.Cook;
using Diligent.Pipeline.Importer;
using Diligent.RHI;
using Diligent.Textures.Pipeline;
using Diligent.Textures.Resource;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.Math;
using SourceUsage = Diligent.Textures.Compression.TextureUsage;

namespace Diligent.ModelImporter.Tests;

/// A model whose textures are GPU ready containers: the loader leaves them ON DISK, the import makes
/// file backed assets at the model relative path, and the cook passes the block compressed levels
/// through rather than decoding and re-encoding them.
///
/// The document's shape is one exporter's: specular glossiness materials, and textures whose
/// `source` names a PNG with the DDS under MSFT_texture_dds.
[Collection("ModelImporter")]
public sealed class ModelDdsImportTests
{
    private const string Document = """
        {"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0]}],"nodes":[{"mesh":0,"name":"Tri"}],"meshes":[{"primitives":[{"attributes":{"POSITION":0,"NORMAL":1,"TEXCOORD_0":2},"indices":3,"material":0}]}],"extensionsUsed":["KHR_materials_pbrSpecularGlossiness","MSFT_texture_dds"],"materials":[{"name":"Mat","extensions":{"KHR_materials_pbrSpecularGlossiness":{"diffuseTexture":{"index":0},"glossinessFactor":0.25}},"normalTexture":{"index":1}}],"textures":[{"source":2,"extensions":{"MSFT_texture_dds":{"source":0}}},{"source":3,"extensions":{"MSFT_texture_dds":{"source":1}}}],"images":[{"uri":"tex/albedo.dds"},{"uri":"tex/normal.dds"},{"uri":"tex/albedo.png"},{"uri":"tex/normal.png"}],"buffers":[{"uri":"tri.bin","byteLength":102}],"bufferViews":[{"buffer":0,"byteOffset":0,"byteLength":36},{"buffer":0,"byteOffset":36,"byteLength":36},{"buffer":0,"byteOffset":72,"byteLength":24},{"buffer":0,"byteOffset":96,"byteLength":6}],"accessors":[{"bufferView":0,"componentType":5126,"count":3,"type":"VEC3","min":[0,0,0],"max":[1,1,0]},{"bufferView":1,"componentType":5126,"count":3,"type":"VEC3"},{"bufferView":2,"componentType":5126,"count":3,"type":"VEC2"},{"bufferView":3,"componentType":5123,"count":3,"type":"SCALAR"}]}
        """;

    /// The triangle's albedo as the base colour of leaves tested at 0.5 and at 0.3.
    private const string TwoCutoffs = """
        {"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0]}],"nodes":[{"mesh":0,"name":"Tri"}],"meshes":[{"primitives":[{"attributes":{"POSITION":0,"NORMAL":1,"TEXCOORD_0":2},"indices":3,"material":0},{"attributes":{"POSITION":0,"NORMAL":1,"TEXCOORD_0":2},"indices":3,"material":1}]}],"extensionsUsed":["MSFT_texture_dds"],"materials":[{"name":"Half","alphaMode":"MASK","alphaCutoff":0.5,"pbrMetallicRoughness":{"baseColorTexture":{"index":0}}},{"name":"Low","alphaMode":"MASK","alphaCutoff":0.3,"pbrMetallicRoughness":{"baseColorTexture":{"index":0}}}],"textures":[{"source":1,"extensions":{"MSFT_texture_dds":{"source":0}}}],"images":[{"uri":"tex/albedo.dds"},{"uri":"tex/albedo.png"}],"buffers":[{"uri":"tri.bin","byteLength":102}],"bufferViews":[{"buffer":0,"byteOffset":0,"byteLength":36},{"buffer":0,"byteOffset":36,"byteLength":36},{"buffer":0,"byteOffset":72,"byteLength":24},{"buffer":0,"byteOffset":96,"byteLength":6}],"accessors":[{"bufferView":0,"componentType":5126,"count":3,"type":"VEC3","min":[0,0,0],"max":[1,1,0]},{"bufferView":1,"componentType":5126,"count":3,"type":"VEC3"},{"bufferView":2,"componentType":5126,"count":3,"type":"VEC2"},{"bufferView":3,"componentType":5123,"count":3,"type":"SCALAR"}]}
        """;

    [Fact]
    public void DdsTexturesStayOnDiskAsFileBackedAssetsAndPassThroughTheCook()
    {
        using ImportFixture fixture = new ImportFixture("scratch_dds_model");
        string dropped = WriteDdsTriangle(fixture);

        // The loader leaves both files undecoded and remembers where they are, and it takes the DDS
        // the extension names rather than the PNG the `source` does.
        {
            Models.Model loaded = new Models.Model();
            Assert.Equal(ModelLoadResult.Ok, ModelFileLoad.Load(dropped, loaded));
            Assert.Equal(2, loaded.Textures.Length);
            Assert.True(loaded.Textures[0].Data.IsEmpty);
            Assert.True(loaded.Textures[0].SourceFile.Length != 0);
            Assert.True(loaded.Textures[1].Uri == "tex/normal.dds", "the DDS, not the PNG");

            Assert.Equal(1, loaded.Materials.Length);
            ModelMaterial material = loaded.Materials[0];

            // The specular glossiness diffuse stands in for the base colour.
            Assert.Equal(0, material.BaseColorTextureIndex);
            Assert.Equal(1, material.NormalTextureIndex);
            Assert.True(Abs(material.RoughnessFactor - 0.75f) < 0.001f);
            Assert.True(Abs(material.MetallicFactor) < 0.001f);
        }

        ModelFileImporter importer = new ModelFileImporter();
        Result<Instance> imported = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, null, null, null);
        Assert.True(imported.IsOk);

        // ONE copy each, at the model relative path the sidecar pass uses, never a second flat copy
        // beside it.
        ReadOnlySpan<string> copies =
            ["Sources/tri/tex/albedo.dds", "Sources/tri/tex/normal.dds"];
        foreach (string relative in copies)
        {
            Assert.True(FileExists(fixture.SubPath(relative)), relative);
        }

        Assert.False(FileExists(fixture.SubPath("Sources/tri/albedo.dds")),
            "the sidecar pass already placed it");

        Group? modelGroup = fixture.RootGroup.GetGroup("tri");
        Assert.NotNull(modelGroup);
        Instance? albedoInstance = modelGroup.GetInstance("albedo");
        Instance? normalInstance = modelGroup.GetInstance("normal");
        Assert.NotNull(albedoInstance);
        Assert.NotNull(normalInstance);

        {
            TextureAsset? asset = ReadTextureAsset(albedoInstance);
            Assert.NotNull(asset);
            Assert.True(asset.FileName.Value == "tri/tex/albedo.dds",
                "file backed, not embedded, in the model's folder");
            Assert.Equal(0u, asset.EmbeddedWidth);
            Assert.Equal(SourceUsage.Color, asset.Usage);
            Assert.True(asset.ColorSpace == ImageColorSpace.Srgb, "the DX10 header's own fact");
            Assert.Equal("tex/albedo.dds", asset.SourceHint);
        }

        {
            TextureAsset? asset = ReadTextureAsset(normalInstance);
            Assert.NotNull(asset);
            Assert.Equal("tri/tex/normal.dds", asset.FileName.Value);
            Assert.True(asset.Usage == SourceUsage.Normal, "the material slot says so");
            Assert.Equal(ImageColorSpace.Linear, asset.ColorSpace);
        }

        // Through the cook: the albedo's BC1 chain passes through untouched, and the BC5 normal
        // decodes, the shaders reading a whole normal, and cooks by policy, which for something this
        // small is raw RGBA8 with generated mips.
        CookDriver driver = new CookDriver(fixture.Db, fixture.CookedDb, fixture.Builders,
            fixture.SourcesFs, fixture.CacheFs);
        CookPlan plan = new CookPlan();
        driver.Plan(plan);
        CookStats stats = new CookStats();
        driver.Execute(plan, stats);
        Assert.True(stats.Failed == 0, $"{stats.Failed} failed");

        {
            TextureResource? cooked = ReadCookedTexture(fixture, albedoInstance.Id);
            Assert.NotNull(cooked);
            Assert.Equal(TextureFormat.BC1RGBAUnormSrgb, cooked.Format);
            Assert.Equal(3u, cooked.MipLevels);
        }

        {
            TextureResource? cooked = ReadCookedTexture(fixture, normalInstance.Id);
            Assert.NotNull(cooked);
            Assert.Equal(TextureFormat.RGBA8Unorm, cooked.Format);
            Assert.Equal(3u, cooked.MipLevels);
        }
    }

    /// The editor's path DEFERS the bulk writes to a worker, so every queued write has to succeed:
    /// one failure fails the whole import.
    ///
    /// The PNG twins the document names but the package never shipped must therefore be warnings
    /// rather than queued copies.
    [Fact]
    public void EveryDeferredWriteOfADdsModelImportExecutes()
    {
        using ImportFixture fixture = new ImportFixture("scratch_dds_model_deferred");
        string dropped = WriteDdsTriangle(fixture);

        List<DeferredImportWrite> deferred = [];

        ModelFileImporter importer = new ModelFileImporter();
        Result<Instance> imported = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, null, null, deferred);
        Assert.True(imported.IsOk);
        Assert.NotEmpty(deferred);

        foreach (DeferredImportWrite write in deferred)
        {
            Assert.True(write.Execute().IsOk, write.Label);
        }

        ReadOnlySpan<string> expected =
        [
            "Sources/tri/tex/albedo.dds", "Sources/tri/tex/normal.dds", "Sources/tri/tri.bin",
        ];
        foreach (string relative in expected)
        {
            Assert.True(FileExists(fixture.SubPath(relative)), relative);
        }

        // The PNG the document names is not in the package, so nothing was written for it.
        Assert.False(FileExists(fixture.SubPath("Sources/tri/tex/albedo.png")));
    }

    /// A file backed base colour tested at two cutoffs is an asset per cutoff over one file: the
    /// texture's own asset keeps the lower cutoff's coverage, a copy the higher's, and each material
    /// reads the one for its cutoff.
    [Fact]
    public void AFileBackedBaseColourTestedAtTwoCutoffsIsAnAssetPerCutoffOverOneFile()
    {
        using ImportFixture fixture = new ImportFixture("scratch_dds_cutoffs");
        string dropped = WriteDdsTriangle(fixture, TwoCutoffs);
        ModelFileImporter importer = new ModelFileImporter();
        Result<Instance> imported = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, null, null, null);
        Assert.True(imported.IsOk);
        ModelManifestAsset? manifest = ImportFixture.ReadManifest(imported.Value);
        Assert.NotNull(manifest);
        Assert.Equal(2, manifest.Manifest.MaterialAlbedo.Count);
        Guid halfId = manifest.Manifest.MaterialAlbedo[0];
        Guid lowId = manifest.Manifest.MaterialAlbedo[1];
        Assert.NotEqual(lowId, halfId);
        ReadCutoff(fixture, halfId, 0.5f);
        ReadCutoff(fixture, lowId, 0.3f);
        Assert.True(FileExists(fixture.SubPath("Sources/tri/tex/albedo.dds")));
    }

    private static void PutF32(List<byte> outBytes, float value)
    {
        Span<byte> raw = stackalloc byte[sizeof(float)];
        MemoryMarshal.Write(raw, in value);
        outBytes.AddRange(raw);
    }

    private static void PutU16(List<byte> outBytes, ushort value)
    {
        outBytes.Add((byte)(value & 0xFF));
        outBytes.Add((byte)(value >> 8));
    }

    /// A solid BC1 block: one endpoint repeated with every index nought.
    private static void Bc1Solid(List<byte> outBytes, ushort rgb565)
    {
        for (int i = 0; i < 2; i++)
        {
            outBytes.Add((byte)(rgb565 & 0xFF));
            outBytes.Add((byte)(rgb565 >> 8));
        }

        for (int i = 0; i < 4; i++)
        {
            outBytes.Add(0);
        }
    }

    private static void Bc4Solid(List<byte> outBytes, byte value)
    {
        outBytes.Add(value);
        outBytes.Add(value);
        for (int i = 0; i < 6; i++)
        {
            outBytes.Add(0);
        }
    }

    private static void WriteDdsFile(DdsImage image, string path)
    {
        List<byte> bytes = [];
        Assert.True(Dds.WriteDds(image, bytes).IsOk);
        Assert.True(WriteFile(path, CollectionsMarshal.AsSpan(bytes)).IsOk);
    }

    /// A one triangle glTF whose material binds a BC1 sRGB albedo with three levels in the base
    /// colour slot and a BC5 normal with one level in the normal slot.
    private static string WriteDdsTriangle(ImportFixture fixture, string document = Document)
    {
        List<byte> bin = [];
        ReadOnlySpan<float> positions = [0, 0, 0, 1, 0, 0, 0, 1, 0];
        ReadOnlySpan<float> normals = [0, 0, 1, 0, 0, 1, 0, 0, 1];
        ReadOnlySpan<float> uvs = [0, 0, 1, 0, 0, 1];
        foreach (float v in positions)
        {
            PutF32(bin, v);
        }

        foreach (float v in normals)
        {
            PutF32(bin, v);
        }

        foreach (float v in uvs)
        {
            PutF32(bin, v);
        }

        PutU16(bin, 0);
        PutU16(bin, 1);
        PutU16(bin, 2);
        Assert.Equal(102, bin.Count);

        string dropped = fixture.WriteDroppedFile("tri.gltf", document);
        Assert.True(WriteFile(fixture.SubPath("tri.bin"),
            CollectionsMarshal.AsSpan(bin)).IsOk);

        _ = CreateDirectory(fixture.SubPath("tex"));

        DdsImage albedo = new DdsImage
        {
            Width = 4,
            Height = 4,
            MipLevels = 3,
            Format = DdsFormat.BC1Srgb,
            ColorSpaceKnown = true,
        };
        for (int level = 0; level < 3; level++)
        {
            Bc1Solid(albedo.Data, 0xF800);
        }

        WriteDdsFile(albedo, fixture.SubPath("tex/albedo.dds"));

        DdsImage normal = new DdsImage
        {
            Width = 4,
            Height = 4,
            MipLevels = 1,
            Format = DdsFormat.BC5,
            ColorSpaceKnown = true,
        };
        Bc4Solid(normal.Data, 128);
        Bc4Solid(normal.Data, 128);
        WriteDdsFile(normal, fixture.SubPath("tex/normal.dds"));
        return dropped;
    }

    private static TextureAsset? ReadTextureAsset(Instance instance) =>
        instance.ReadObject() as TextureAsset;

    private static TextureResource? ReadCookedTexture(ImportFixture fixture, Guid id) =>
        fixture.CookedDb.ReadObject(id) as TextureResource;

    private static void ReadCutoff(ImportFixture fixture, Guid id, float reference)
    {
        Instance? texture = fixture.Db.GetInstance(id);
        Assert.NotNull(texture);
        TextureAsset? asset = ReadTextureAsset(texture);
        Assert.NotNull(asset);
        Assert.True(asset.FileName.Value == "tri/tex/albedo.dds", "the one file");
        Assert.True(asset.PreserveAlphaCoverage);
        Assert.True(Abs(asset.AlphaCoverageReference - reference) < 0.01f);
    }
}
