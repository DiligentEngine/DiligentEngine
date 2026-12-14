using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Image.DDS;
using Diligent.Imaging;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.RHI;
using Diligent.Textures.Compression;
using Diligent.Textures.Resource;
using Xunit;
using static Diligent.RHI.TextureFormats;
using SourceUsage = Diligent.Textures.Compression.TextureUsage;

namespace Diligent.Textures.Pipeline.Tests;

/// A DDS source through the cook: its levels pass through byte for byte when they fit, and decode
/// and re-encode by the policy when they do not.
public sealed class TextureDdsCookTests
{
    [Fact]
    public void ABc7DdsWithItsMipChainPassesThroughByteForByte()
    {
        using TexturePipelineFixture fixture = new TexturePipelineFixture("dds_bc7");

        DdsImage source = new DdsImage();
        EncodedDds(source, 8, 4, TextureFormat.BC7RGBAUnorm, DdsFormat.BC7Srgb);
        WriteDdsFile(fixture, source, "bc7.dds");

        TextureAsset asset = new TextureAsset();
        asset.FileName.Set("bc7.dds");

        // Colour, sRGB, mips.
        asset.SetupFor3D();

        TextureResource record = new TextureResource();
        List<byte> payload = [];
        Assert.True(CookFile(fixture, asset, CookTarget.Host, record, payload).IsOk);
        Assert.Equal(TextureFormat.BC7RGBAUnormSrgb, record.Format);
        Assert.Equal(8u, record.Width);
        Assert.Equal(4u, record.MipLevels);
        Assert.Equal(source.Data.Count, payload.Count);
        Assert.True(CollectionsMarshal.AsSpan(payload)
            .SequenceEqual(CollectionsMarshal.AsSpan(source.Data)),
            "the package's own bytes, unencoded");

        // The ASSET's colour space picks the format twin: the same bytes, the linear view.
        asset.ColorSpace = ImageColorSpace.Linear;
        Assert.True(CookFile(fixture, asset, CookTarget.Host, record, payload).IsOk);
        Assert.Equal(TextureFormat.BC7RGBAUnorm, record.Format);
        Assert.Equal(source.Data.Count, payload.Count);

        // No mips asked for, which is the interface preset: level nought alone passes through.
        asset.SetupForUI();
        Assert.True(CookFile(fixture, asset, CookTarget.Host, record, payload).IsOk);
        Assert.Equal(1u, record.MipLevels);
        Assert.Equal(source.LevelSize(0), payload.Count);
        Assert.Equal(TextureFormat.BC7RGBAUnormSrgb, record.Format);

        // Compression None is the escape hatch: the blocks decode and cook raw, with mips.
        asset.SetupFor3D();
        asset.Compression = CompressionChoice.None;
        Assert.True(CookFile(fixture, asset, CookTarget.Host, record, payload).IsOk);
        Assert.Equal(TextureFormat.RGBA8UnormSrgb, record.Format);
        Assert.Equal(4u, record.MipLevels);
        Assert.Equal((64 + 16 + 4 + 1) * 4, payload.Count);
    }

    [Fact]
    public void ABc5NormalMapDdsDecodesAndReEncodesByThePolicy()
    {
        using TexturePipelineFixture fixture = new TexturePipelineFixture("dds_bc5");

        // A flat normal at 128 pixels, which clears the policy's small texture cutoff, with no mip
        // chain: a package normal map as they usually arrive.
        DdsImage source = new DdsImage
        {
            Width = 128,
            Height = 128,
            MipLevels = 1,
            Format = DdsFormat.BC5,
            ColorSpaceKnown = true,
        };
        {
            List<byte> flat = [];
            CollectionsMarshal.SetCount(flat, 128 * 128 * 4);
            Span<byte> span = CollectionsMarshal.AsSpan(flat);
            for (int i = 0; i < 128 * 128; i++)
            {
                span[(i * 4) + 0] = 128;
                span[(i * 4) + 1] = 128;
                span[(i * 4) + 2] = 255;
                span[(i * 4) + 3] = 255;
            }

            List<byte> blocks = [];
            TextureCompression.EncodeBlockCompressed(span, 128, 128,
                TextureFormat.BC5RGUnorm, 128, blocks);
            Assert.Equal(CompressedLevelBytes(TextureFormat.BC5RGUnorm, 128, 128),
                (ulong)blocks.Count);
            source.Data.AddRange(blocks);
        }

        WriteDdsFile(fixture, source, "bc5.dds");

        TextureAsset asset = new TextureAsset();
        asset.FileName.Set("bc5.dds");
        asset.SetupForNormalMap();

        TextureResource record = new TextureResource();
        List<byte> payload = [];
        Assert.True(CookFile(fixture, asset, CookTarget.Host, record, payload).IsOk);

        // Never BC5: the shaders read a whole normal, so the cooked format carries three.
        Assert.Equal(TextureFormat.BC7RGBAUnorm, record.Format);
        Assert.Equal(8u, record.MipLevels);

        ulong expected = 0;
        uint w = 128;
        for (uint level = 0; level < 8; level++)
        {
            expected += CompressedLevelBytes(TextureFormat.BC7RGBAUnorm, w, w);
            w = (w > 1) ? (w / 2) : 1;
        }

        Assert.Equal(expected, (ulong)payload.Count);
    }

    [Fact]
    public void AnAstcTargetDecodesABcDdsAndACubemapIsRefused()
    {
        using TexturePipelineFixture fixture = new TexturePipelineFixture("dds_astc");

        DdsImage source = new DdsImage();
        EncodedDds(source, 128, 1, TextureFormat.BC1RGBAUnorm, DdsFormat.BC1Srgb);
        WriteDdsFile(fixture, source, "bc1.dds");

        TextureAsset asset = new TextureAsset();
        asset.FileName.Set("bc1.dds");
        asset.SetupFor3D();

        TextureResource record = new TextureResource();
        List<byte> payload = [];

        // A target that reads ASTC and not BC: the blocks cannot pass through, so they decode and
        // re-encode.
        CookTarget mobile = new CookTarget("web-astc", false, true, false);
        Assert.True(CookFile(fixture, asset, mobile, record, payload).IsOk);
        Assert.Equal(TextureFormat.ASTC4x4UnormSrgb, record.Format);
        Assert.Equal(8u, record.MipLevels);

        // A cubemap DDS is refused rather than cooked wrong: only two dimensional sources cook.
        DdsImage cube = new DdsImage();
        EncodedDds(cube, 4, 1, TextureFormat.BC1RGBAUnorm, DdsFormat.BC1);
        cube.Cubemap = true;
        cube.ArrayLayers = 6;
        List<byte> face = [.. cube.Data];
        for (uint f = 1; f < 6; f++)
        {
            cube.Data.AddRange(face);
        }

        WriteDdsFile(fixture, cube, "cube.dds");

        asset.FileName.Set("cube.dds");
        Result cooked = CookFile(fixture, asset, CookTarget.Host, record, payload);
        Assert.False(cooked.IsOk);
        Assert.Equal(ErrorCode.NotSupported, cooked.Error);
    }

    /// A DDS imports with the facts its OWN header names: the block format says what the file holds,
    /// and a DX10 header settles the colour space.
    [Fact]
    public void ADdsImportsWithTheFactsItsHeaderNames()
    {
        using TexturePipelineFixture fixture = new TexturePipelineFixture("dds_import");
        TextureFileImporter importer = new TextureFileImporter();
        Assert.True(importer.Accepts("dds"));

        TextureAsset ImportOne(string fileName)
        {
            string loose = fixture.PathIn(fileName);
            ImportContext context = new ImportContext(fixture.Mount);
            Result<Instance> instance = importer.Import(loose, context,
                fixture.Database.RootGroup, null, null, null);
            Assert.True(instance.IsOk);
            TextureAsset? asset = instance.Value.ReadObject() as TextureAsset;
            Assert.NotNull(asset);
            return asset;
        }

        // BC5 is a normal map, whatever the name happens to say.
        DdsImage normal = new DdsImage();
        EncodedDds(normal, 4, 1, TextureFormat.BC5RGUnorm, DdsFormat.BC5);
        WriteDdsFile(fixture, normal, "thing.dds");
        {
            TextureAsset asset = ImportOne("thing.dds");
            Assert.Equal(SourceUsage.Normal, asset.Usage);
            Assert.Equal(ImageColorSpace.Linear, asset.ColorSpace);
            Assert.Equal("thing.dds", asset.FileName.Value);
        }

        // BC4 is a data mask.
        DdsImage mask = new DdsImage();
        EncodedDds(mask, 4, 1, TextureFormat.BC4RUnorm, DdsFormat.BC4);
        WriteDdsFile(fixture, mask, "stuff.dds");
        {
            TextureAsset asset = ImportOne("stuff.dds");
            Assert.Equal(SourceUsage.Mask, asset.Usage);
        }

        // And a DX10 colour format settles the colour space either way.
        DdsImage linear = new DdsImage();
        EncodedDds(linear, 4, 1, TextureFormat.BC7RGBAUnorm, DdsFormat.BC7);
        WriteDdsFile(fixture, linear, "wall.dds");
        {
            TextureAsset asset = ImportOne("wall.dds");
            Assert.Equal(SourceUsage.Color, asset.Usage);
            Assert.Equal(ImageColorSpace.Linear, asset.ColorSpace);
            Assert.True(asset.GenerateMipmaps, "the surface preset");
        }

        DdsImage srgb = new DdsImage();
        EncodedDds(srgb, 4, 1, TextureFormat.BC1RGBAUnorm, DdsFormat.BC1Srgb);
        WriteDdsFile(fixture, srgb, "brick.dds");
        {
            TextureAsset asset = ImportOne("brick.dds");
            Assert.Equal(ImageColorSpace.Srgb, asset.ColorSpace);
        }
    }

    /// A deterministic gradient level, which is what the encoder is fed.
    private static void GradientLevel(List<byte> pixels, uint size)
    {
        CollectionsMarshal.SetCount(pixels, (int)size * (int)size * 4);
        Span<byte> span = CollectionsMarshal.AsSpan(pixels);
        for (uint y = 0; y < size; y++)
        {
            for (uint x = 0; x < size; x++)
            {
                int p = (int)(((y * size) + x) * 4);
                span[p + 0] = (byte)((x * 255) / uint.Max(size - 1, 1));
                span[p + 1] = (byte)((y * 255) / uint.Max(size - 1, 1));
                span[p + 2] = 128;
                span[p + 3] = 255;
            }
        }
    }

    /// A DDS whose every level is that gradient, encoded by the engine's own encoder.
    private static void EncodedDds(DdsImage outImage, uint size, uint levels,
        TextureFormat blockFormat, DdsFormat ddsFormat)
    {
        outImage.Width = size;
        outImage.Height = size;
        outImage.MipLevels = levels;
        outImage.Format = ddsFormat;
        outImage.ColorSpaceKnown = true;

        uint w = size;
        List<byte> pixels = [];
        List<byte> blocks = [];
        for (uint level = 0; level < levels; level++)
        {
            GradientLevel(pixels, w);
            blocks.Clear();
            TextureCompression.EncodeBlockCompressed(CollectionsMarshal.AsSpan(pixels), w, w,
                blockFormat, 128, blocks);
            Assert.Equal(CompressedLevelBytes(blockFormat, w, w), (ulong)blocks.Count);
            outImage.Data.AddRange(blocks);
            w = (w > 1) ? (w / 2) : 1;
        }

        Assert.Equal(outImage.LayerSize(), outImage.Data.Count);
    }

    private static void WriteDdsFile(TexturePipelineFixture fixture, DdsImage image,
        string fileName)
    {
        List<byte> bytes = [];
        Assert.True(Dds.WriteDds(image, bytes).IsOk);
        Assert.True(Core.IO.FileSystem.WriteFile(fixture.PathIn(fileName),
            CollectionsMarshal.AsSpan(bytes)).IsOk);
    }

    /// Cooks a file backed asset against a target, reading back the record and the payload.
    private static Result CookFile(TexturePipelineFixture fixture, TextureAsset asset,
        CookTarget target, TextureResource outRecord, List<byte> outPayload)
    {
        Instance output =
            fixture.CreateOutput($"out_{fixture.Database.RootGroup.Instances.Count}");
        fixture.Context.Source = null;
        fixture.Context.Output = output;
        fixture.Context.Target = target;

        Result built = new TextureAssetBuilder().Build(asset, fixture.Context);
        if (!built.IsOk)
        {
            return built;
        }

        return TexturePipelineFixture.ReadCooked(output, outRecord, outPayload);
    }
}
