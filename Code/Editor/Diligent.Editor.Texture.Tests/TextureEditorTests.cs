using System.Collections.Generic;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Imaging;
using Diligent.RHI;
using Diligent.Textures;
using Diligent.Textures.Compression;
using Diligent.Textures.Pipeline;
using Xunit;
using SourceUsage = Diligent.Textures.Compression.TextureUsage;

namespace Diligent.Editor.Texture.Tests;

/// The texture editor's registration, the asset's snapshot, derivations and thumbnail.
public class TextureEditorTests
{
    [Fact]
    public void TheFactoryReportsTheTextureAssetPrimaryType()
    {
        AssetPageServicesSource none = new AssetPageServicesSource();
        TextureEditorPageFactory factory = new TextureEditorPageFactory(none);
        Assert.Equal(typeof(TextureAsset), factory.PrimaryType);
    }

    [Fact]
    public void RegisteringRoutesTextureAssetToTheFactory()
    {
        // No services: the registration only, before the context it outlives.
        AssetPageServicesSource none = new AssetPageServicesSource();
        EditorContext context = new EditorContext();
        TextureEditor.Register(context, none);

        IEditorPageFactory? found = context.Pages.FindFactory(typeof(TextureAsset));
        Assert.NotNull(found);
        Assert.Equal(typeof(TextureAsset), found.PrimaryType);
    }

    [Fact]
    public void TheSnapshotRoundTripsEveryImportSetting()
    {
        TexturePipeline.RegisterAll();

        TextureAsset original = new TextureAsset
        {
            ColorSpace = ImageColorSpace.Linear,
            Shape = TextureShape.Cubemap,
            MinFilter = TextureFilter.MipmapNearest,
            MagFilter = TextureFilter.Nearest,
            WrapU = TextureWrap.MirroredRepeat,
            WrapV = TextureWrap.ClampToBorder,
            WrapW = TextureWrap.ClampToEdge,
            GenerateMipmaps = false,
            Anisotropy = 8.0f,
            Usage = SourceUsage.Normal,
            Compression = CompressionChoice.Quality,
        };

        original.FileName.Set("Textures/brick.png");

        List<byte> blob = [];
        ObjectSnapshot.Take(original, blob);

        TextureAsset restored = new TextureAsset();
        Assert.True(ObjectSnapshot.Restore(restored, [.. blob]));
        Assert.Equal("Textures/brick.png", restored.FileName.Value);
        Assert.Equal(ImageColorSpace.Linear, restored.ColorSpace);
        Assert.Equal(TextureShape.Cubemap, restored.Shape);
        Assert.Equal(TextureFilter.MipmapNearest, restored.MinFilter);
        Assert.Equal(TextureFilter.Nearest, restored.MagFilter);
        Assert.Equal(TextureWrap.MirroredRepeat, restored.WrapU);
        Assert.Equal(TextureWrap.ClampToBorder, restored.WrapV);
        Assert.Equal(TextureWrap.ClampToEdge, restored.WrapW);
        Assert.False(restored.GenerateMipmaps);
        Assert.Equal(8.0f, restored.Anisotropy);
        Assert.Equal(SourceUsage.Normal, restored.Usage);
        Assert.Equal(CompressionChoice.Quality, restored.Compression);
    }

    [Fact]
    public void TheProfilesMoveTheSamplerSettingsAProfileButtonApplies()
    {
        TextureAsset asset = new TextureAsset();
        asset.SetupFor3D();
        Assert.True(asset.GenerateMipmaps);
        Assert.Equal(16.0f, asset.Anisotropy);
        Assert.Equal(TextureWrap.Repeat, asset.WrapU);

        asset.SetupForUI();
        Assert.False(asset.GenerateMipmaps);
        Assert.Equal(TextureWrap.ClampToEdge, asset.WrapU);
        Assert.Equal(TextureFilter.Linear, asset.MinFilter);

        asset.SetupForSprite();
        Assert.Equal(TextureFilter.Nearest, asset.MinFilter);
        Assert.Equal(TextureFilter.Nearest, asset.MagFilter);
    }

    [Fact]
    public void UsageImpliesColorSpaceAndTheLintFlagsAMismatch()
    {
        Assert.Equal(ImageColorSpace.Srgb, TextureAssetEdit.ColorSpaceFor(SourceUsage.Color));
        Assert.Equal(ImageColorSpace.Linear, TextureAssetEdit.ColorSpaceFor(SourceUsage.Normal));
        Assert.Equal(ImageColorSpace.Linear, TextureAssetEdit.ColorSpaceFor(SourceUsage.Mask));
        Assert.Equal(ImageColorSpace.Linear, TextureAssetEdit.ColorSpaceFor(SourceUsage.HDR));
        Assert.StartsWith("Normal, mask and HDR maps are data",
            TextureAssetEdit.Lint(SourceUsage.Normal, ImageColorSpace.Srgb),
            System.StringComparison.Ordinal);
        Assert.Equal(string.Empty,
            TextureAssetEdit.Lint(SourceUsage.Normal, ImageColorSpace.Linear));
        Assert.Equal(string.Empty,
            TextureAssetEdit.Lint(SourceUsage.Color, ImageColorSpace.Srgb));
        Assert.StartsWith("Colour stored as Linear",
            TextureAssetEdit.Lint(SourceUsage.Color, ImageColorSpace.Linear),
            System.StringComparison.Ordinal);
        Assert.Equal(9u, TextureAssetEdit.MipLevels(256, 256));
        Assert.Equal(1u, TextureAssetEdit.MipLevels(1, 1));
        Assert.Equal(3u, TextureAssetEdit.MipLevels(4, 1));
    }

    [Fact]
    public void TheCooksToRowFollowsTheDesktopPolicy()
    {
        const TextureFormat Rgba8 = TextureFormat.RGBA8Unorm;
        Assert.Equal(TextureFormat.BC7RGBAUnormSrgb,
            TextureCompression.ResolveCompressedFormat(SourceUsage.Color, true, true, false,
                CompressionChoice.Default, 512, 512, TargetProfile.Desktop, Rgba8));
        Assert.Equal(Rgba8,
            TextureCompression.ResolveCompressedFormat(SourceUsage.Color, true, true, false,
                CompressionChoice.None, 512, 512, TargetProfile.Desktop, Rgba8));
        Assert.Equal(TextureFormat.BC7RGBAUnorm,
            TextureCompression.ResolveCompressedFormat(SourceUsage.Normal, false, false, false,
                CompressionChoice.Default, 512, 512, TargetProfile.Desktop, Rgba8));
        Assert.Equal(TextureFormat.BC4RUnorm,
            TextureCompression.ResolveCompressedFormat(SourceUsage.Mask, false, false, false,
                CompressionChoice.Default, 512, 512, TargetProfile.Desktop, Rgba8));
        Assert.Equal(TextureFormat.BC7RGBAUnorm,
            TextureCompression.ResolveCompressedFormat(SourceUsage.Mask, false, false, true,
                CompressionChoice.Default, 512, 512, TargetProfile.Desktop, Rgba8));
        Assert.Equal("BC4 (single channel)",
            TextureAssetEdit.CookedFormatName(TextureFormat.BC4RUnorm));
        Assert.Equal("uncompressed", TextureAssetEdit.CookedFormatName(TextureFormat.RGBA8Unorm));

        // Without a preview the row still answers, from the asset alone.
        TextureAsset asset = new TextureAsset
        {
            Compression = CompressionChoice.None,
        };

        Assert.Equal("uncompressed",
            TextureAssetEdit.ResolvedFormatText(asset, null, PixelFormat.RGBA8));
        Assert.Equal("-", TextureAssetEdit.ResolvedFormatText(null, null, PixelFormat.RGBA8));
    }

    [Fact]
    public void TheThumbnailLetterboxesAndChecksTranslucentTexels()
    {
        // A 64 x 32 opaque red image with a translucent right half.
        List<byte> payload = [];
        TextureThumbnailGenerator.WriteRawHeader(payload, 64, 32);
        for (uint y = 0; y < 32; y++)
        {
            for (uint x = 0; x < 64; x++)
            {
                payload.Add(255);
                payload.Add(0);
                payload.Add(0);
                payload.Add((byte)((x < 32) ? 255 : 0));
            }
        }

        TextureThumbnailGenerator generator = new TextureThumbnailGenerator();
        Imaging.Image tile = new Imaging.Image();
        Assert.True(generator.Generate([.. payload], tile).IsOk);

        uint size = ThumbnailService.ThumbnailSize;
        Assert.Equal(size, tile.Width);
        Assert.Equal(size, tile.Height);

        System.Span<byte> px = tile.PixelData;

        // Letterbox rows stay transparent; the fitted band's left is red, its right is checker
        // grey.
        Assert.Equal(0, px[3]);

        int mid = (int)(size / 2) * (int)size * 4;
        Assert.Equal(255, px[mid]);
        Assert.Equal(255, px[mid + 3]);

        int right = mid + (((int)size - 1) * 4);
        Assert.Equal(255, px[right + 3]);
        Assert.Equal(px[right + 1], px[right]);
        Assert.True(px[right] >= 128);

        // A truncated raw payload is refused.
        List<byte> bad = [];
        TextureThumbnailGenerator.WriteRawHeader(bad, 64, 32);
        bad.Add(0);
        Assert.True(generator.Generate([.. bad], tile).IsError);
    }

    [Fact]
    public void HdrSourcesPreviewAsClampedRgba8()
    {
        Imaging.Image hdr = new Imaging.Image(2, 1, PixelFormat.RGBA32F);
        System.Span<float> f =
            System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(hdr.PixelData);
        f[0] = 2.0f;
        f[1] = 0.5f;
        f[2] = 0.0f;
        f[3] = 1.0f;
        f[4] = -1.0f;
        f[5] = 1.0f;
        f[6] = 0.25f;
        f[7] = 1.0f;

        Imaging.Image? preview = TexturePreview.From(hdr);
        Assert.NotNull(preview);

        System.Span<byte> px = preview.PixelData;
        Assert.Equal(255, px[0]);
        Assert.Equal(128, px[1]);
        Assert.Equal(0, px[2]);
        Assert.Equal(255, px[3]);
        Assert.Equal(0, px[4]);
        Assert.Equal(255, px[5]);
        Assert.Equal(64, px[6]);

        // Another format converted; an empty one shows nothing.
        Imaging.Image odd = new Imaging.Image(2, 2, PixelFormat.R8);
        Imaging.Image? converted = TexturePreview.From(odd);
        Assert.NotNull(converted);
        Assert.Equal(PixelFormat.RGBA8, converted.Format);
        Assert.Null(TexturePreview.From(new Imaging.Image()));
    }
}
