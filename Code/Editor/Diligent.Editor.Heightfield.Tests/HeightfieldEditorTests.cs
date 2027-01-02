namespace Diligent.Editor.Heightfield.Tests;

using System.Collections.Generic;
using Diligent.Core;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Heightfield.Pipeline;
using Xunit;

/// The heightfield editor's registration, the asset's snapshot and its thumbnail.
public class HeightfieldEditorTests
{
    [Fact]
    public void TheFactoryReportsTheHeightfieldAssetPrimaryType()
    {
        AssetPageServicesSource none = new AssetPageServicesSource();
        HeightfieldEditorPageFactory factory = new HeightfieldEditorPageFactory(none);
        Assert.Equal(typeof(HeightfieldAsset), factory.PrimaryType);
    }

    [Fact]
    public void RegisteringRoutesHeightfieldAssetToTheFactory()
    {
        // No services: the registration only, before the context it outlives.
        AssetPageServicesSource none = new AssetPageServicesSource();
        EditorContext context = new EditorContext();
        HeightfieldEditor.Register(context, none);

        IEditorPageFactory? found = context.Pages.FindFactory(typeof(HeightfieldAsset));
        Assert.NotNull(found);
        Assert.Equal(typeof(HeightfieldAsset), found.PrimaryType);
    }

    [Fact]
    public void TheSnapshotRoundTripsTheAuthoredFields()
    {
        HeightfieldPipeline.RegisterAll();

        HeightfieldAsset a = new HeightfieldAsset
        {
            Size = 513,
            WorldSize = new Float2(512.0f, 512.0f),
            MinY = -8.0f,
            MaxY = 96.0f,
        };

        a.FileName.Set("Terrain/island.png");

        List<byte> blob = [];
        ObjectSnapshot.Take(a, blob);

        HeightfieldAsset b = new HeightfieldAsset();
        Assert.True(ObjectSnapshot.Restore(b, [.. blob]));
        Assert.Equal("Terrain/island.png", b.FileName.Value);
        Assert.Equal(513, b.Size);
        Assert.Equal(512.0f, b.WorldSize.X);
        Assert.Equal(-8.0f, b.MinY);
        Assert.Equal(96.0f, b.MaxY);
    }

    [Fact]
    public void TheThumbnailNormalizesALowReliefGradientToTheFullRamp()
    {
        const uint Side = 64;
        List<byte> payload = [];
        HeightfieldThumbnailGenerator.WriteRawHeader(payload, Side);
        for (uint y = 0; y < Side; y++)
        {
            for (uint x = 0; x < Side; x++)
            {
                ushort sample = (ushort)(1000 + (y * 8));
                payload.Add((byte)(sample & 0xff));
                payload.Add((byte)(sample >> 8));
            }
        }

        HeightfieldThumbnailGenerator generator = new HeightfieldThumbnailGenerator();
        Diligent.Image.Image tile = new Diligent.Image.Image();
        Assert.True(generator.Generate([.. payload], tile).IsOk);
        Assert.Equal(ThumbnailService.ThumbnailSize, tile.Width);

        System.Span<byte> px = tile.PixelData;
        int lastRow = (int)(tile.Height - 1) * (int)tile.Width * 4;

        // The top of the ramp normalises to black, the bottom to white.
        Assert.True(px[0] <= 8);
        Assert.True(px[lastRow] >= 247);
        Assert.Equal(255, px[3]);
    }

    [Fact]
    public void TheThumbnailRejectsATruncatedPayload()
    {
        List<byte> payload = [];
        HeightfieldThumbnailGenerator.WriteRawHeader(payload, 64);

        // Far too few samples.
        payload.Add(0);

        HeightfieldThumbnailGenerator generator = new HeightfieldThumbnailGenerator();
        Diligent.Image.Image tile = new Diligent.Image.Image();
        Assert.True(generator.Generate([.. payload], tile).IsError);
    }
}
