using System;
using System.Collections.Generic;
using Diligent.Editor.Core;
using Diligent.Imaging;
using Xunit;

namespace Terrain.Tests;

/// The splatmap thumbnail: the raw payload path, one hue per dominant slot.
public class SplatmapThumbnailTests
{
    [Fact]
    public void GivesEachDominantSlotADistinctHue()
    {
        const uint Side = 32;
        List<byte> payload = [];
        SplatmapThumbnailGenerator.WriteRawHeader(payload, Side, Side);
        for (uint y = 0; y < Side; y++)
        {
            for (uint x = 0; x < Side; x++)
            {
                // One slot per quadrant.
                uint slot = ((x < (Side / 2)) ? 0u : 1u) + ((y < (Side / 2)) ? 0u : 2u);
                for (uint k = 0; k < 4; k++)
                {
                    payload.Add((k == slot) ? (byte)255 : (byte)0);
                }
            }
        }

        SplatmapThumbnailGenerator generator = new SplatmapThumbnailGenerator();
        List<string> names = [];
        generator.AssetTypeNames(names);
        Assert.Single(names);
        Assert.Equal("SplatmapAsset", names[0]);
        Image tile = new Image();
        Assert.True(generator.Generate(payload.ToArray(), tile).IsOk);
        Assert.Equal(ThumbnailService.ThumbnailSize, tile.Width);
        Assert.Equal(ThumbnailService.ThumbnailSize, tile.Height);
        uint[] quadrant =
        [
            TexelAt(tile, 32, 32), TexelAt(tile, 96, 32), TexelAt(tile, 32, 96),
            TexelAt(tile, 96, 96),
        ];

        for (int i = 0; i < 4; i++)
        {
            for (int j = i + 1; j < 4; j++)
            {
                Assert.NotEqual(quadrant[i], quadrant[j]);
            }
        }
    }

    [Fact]
    public void ATruncatedRawPayloadIsRefused()
    {
        List<byte> payload = [];
        SplatmapThumbnailGenerator.WriteRawHeader(payload, 4, 4);

        // Far short of the sixty four bytes four by four needs.
        payload.Add(0);
        Image tile = new Image();
        Assert.True(new SplatmapThumbnailGenerator().Generate(payload.ToArray(), tile).IsError);
    }

    private static uint TexelAt(Image tile, uint x, uint y)
    {
        ReadOnlySpan<byte> px = tile.PixelData;
        int p = (((int)y * (int)tile.Width) + (int)x) * 4;
        return ((uint)px[p] << 16) | ((uint)px[p + 1] << 8) | px[p + 2];
    }
}
