using System;
using Diligent.Core.Serialization;
using Xunit;

namespace Terrain.Tests;

/// The painted mask: its planes and bounds, the brush operations, and the cooked round trip.
public class VegetationMaskTests
{
    /// The plugin's cooked records register by name, the terrain's, the splatmap's and the
    /// mask's: one left out reads back as nothing.
    [Fact]
    public void TheCookedRecordsAreRegistered()
    {
        SerializableRegistry registry = new SerializableRegistry();
        TerrainResources.RegisterAll(registry);
        VegetationResources.RegisterAll(registry);
        Assert.True(registry.IsRegistered(TerrainSource.StableTypeId));
        Assert.True(registry.IsRegistered(SplatWeightsSource.StableTypeId));
        Assert.True(registry.IsRegistered(VegetationMaskSource.StableTypeId));
    }

    [Fact]
    public void AFreshMaskIsEmptyEverywhereAndBoundsChecked()
    {
        VegetationMask mask = new VegetationMask(16, 8, 3);
        Assert.False(mask.IsEmpty);
        Assert.Equal(16, mask.Width);
        Assert.Equal(8, mask.Height);
        Assert.Equal(3u, mask.PlaneCount);
        Assert.Equal(16 * 8 * 3, mask.Densities.Length);
        Assert.Equal(128, mask.Plane(2).Length);

        // Out of range.
        Assert.True(mask.Plane(3).IsEmpty);

        for (uint p = 0; p < 3; p++)
        {
            Assert.Equal(0, mask.DensityAt(p, 5, 5));
            Assert.Equal(0.0f, mask.ShareAt(p, 0.3f, 0.7f));
        }

        Assert.Equal(0, mask.DensityAt(9, 0, 0));
        Assert.Equal(0, mask.DensityAt(0, -1, 0));
        Assert.Equal(0, mask.DensityAt(0, 16, 0));

        mask.SetDensity(1, 3, 2, 200);
        Assert.Equal(200, mask.DensityAt(1, 3, 2));

        // Another plane is untouched.
        Assert.Equal(0, mask.DensityAt(0, 3, 2));

        // Out of range: ignored.
        mask.SetDensity(7, 0, 0, 9);
        Assert.Equal(200.0f / 255.0f, mask.ShareAt(1, 3.0f / 15.0f, 2.0f / 7.0f), 0.005f);

        VegetationMask none = new VegetationMask();
        Assert.True(none.IsEmpty);
        Assert.True(none.Plane(0).IsEmpty);

        // The plane count is clamped to the cap, and nought means one.
        Assert.Equal(1u, new VegetationMask(2, 2, 0).PlaneCount);
        Assert.Equal(VegetationMask.MaxPlanes, new VegetationMask(2, 2, 99).PlaneCount);
    }

    [Fact]
    public void PaintingRaisesThePlaneConvergesAndReportsTheRegion()
    {
        VegetationMask mask = new VegetationMask(32, 32, 2);
        ulong v0 = mask.Version;
        MaskRegion r = MaskBrush.Paint(mask, 0, 0.5f, 0.5f, 0.25f, 0.25f, 0.5f);
        Assert.False(r.IsEmpty);
        Assert.Equal(v0 + 1, mask.Version);
        Assert.True(r.MinX >= 7);
        Assert.True(r.MaxX <= 24);
        Assert.True(r.MinY >= 7);
        Assert.True(r.MaxY <= 24);

        byte centre = mask.DensityAt(0, 16, 16);

        // Half strength over the flat core.
        Assert.True((centre >= 127) && (centre <= 129));

        // Outside the disc.
        Assert.Equal(0, mask.DensityAt(0, 2, 2));
        Assert.NotEqual(0, mask.DensityAt(0, 16, 16));

        // The other plane.
        Assert.Equal(0, mask.DensityAt(1, 16, 16));

        // The cosine skirt grades toward the rim.
        Assert.True(mask.DensityAt(0, 16, 9) < centre);
        Assert.True(mask.DensityAt(0, 16, 9) > 0);

        // Repeated full strength painting converges at the core.
        for (int i = 0; i < 4; i++)
        {
            _ = MaskBrush.Paint(mask, 0, 0.5f, 0.5f, 0.25f, 0.25f, 1.0f);
        }

        Assert.Equal(255, mask.DensityAt(0, 16, 16));

        // A saturated stamp changes nothing: an empty region and no version bump.
        ulong v1 = mask.Version;
        MaskRegion again = MaskBrush.Paint(mask, 0, 0.5f, 0.5f, 0.02f, 0.02f, 1.0f);
        Assert.True(again.IsEmpty);
        Assert.Equal(v1, mask.Version);

        // A plane out of range, no amount or no radius are all no ops.
        Assert.True(MaskBrush.Paint(mask, 5, 0.5f, 0.5f, 0.25f, 0.25f, 1.0f).IsEmpty);
        Assert.True(MaskBrush.Paint(mask, 1, 0.5f, 0.5f, 0.25f, 0.25f, 0.0f).IsEmpty);
        Assert.True(MaskBrush.Paint(mask, 1, 0.5f, 0.5f, 0.0f, 0.25f, 1.0f).IsEmpty);
        Assert.Equal(0, mask.DensityAt(1, 16, 16));
    }

    [Fact]
    public void TheEraserFadesToZeroAndSmoothingFeathersAHardEdge()
    {
        VegetationMask mask = new VegetationMask(32, 32, 1);

        // A hard half: the left sixteen columns at full.
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                mask.SetDensity(0, x, y, 255);
            }
        }

        ulong v0 = mask.Version;
        MaskRegion s = MaskBrush.Smooth(mask, 0, 0.5f, 0.5f, 0.2f, 0.2f, 1.0f, 0.95f);
        Assert.False(s.IsEmpty);
        Assert.Equal(v0 + 1, mask.Version);

        // The painted side softened, the empty side gained, and they stay ordered across the
        // seam.
        Assert.True(mask.DensityAt(0, 15, 16) < 255);
        Assert.True(mask.DensityAt(0, 16, 16) > 0);
        Assert.True(mask.DensityAt(0, 15, 16) > mask.DensityAt(0, 16, 16));

        // Far from the brush: untouched.
        Assert.Equal(255, mask.DensityAt(0, 2, 16));
        Assert.Equal(0, mask.DensityAt(0, 30, 16));

        // Smoothing a uniform region is a no op.
        Assert.True(MaskBrush.Smooth(mask, 0, 0.1f, 0.1f, 0.05f, 0.05f, 1.0f).IsEmpty);

        // Erasing: half strength halves, and full strength reaches exactly nought.
        _ = MaskBrush.Erase(mask, 0, 0.25f, 0.5f, 0.1f, 0.1f, 0.5f, 0.95f);
        Assert.Equal(128, mask.DensityAt(0, 8, 16));
        for (int i = 0; i < 3; i++)
        {
            _ = MaskBrush.Erase(mask, 0, 0.25f, 0.5f, 0.1f, 0.1f, 1.0f, 0.95f);
        }

        Assert.Equal(0, mask.DensityAt(0, 8, 16));
        Assert.True(MaskBrush.Erase(mask, 3, 0.25f, 0.5f, 0.1f, 0.1f, 1.0f).IsEmpty);
    }

    [Fact]
    public void TheCookedSourceRoundTripsEveryPlaneAndABadBlobIsEmpty()
    {
        VegetationMask authored = new VegetationMask(8, 4, 3);
        _ = MaskBrush.Paint(authored, 1, 0.5f, 0.5f, 0.4f, 0.4f, 1.0f);
        _ = MaskBrush.Paint(authored, 2, 0.2f, 0.5f, 0.2f, 0.4f, 0.5f);

        VegetationMaskSource src = new VegetationMaskSource();
        VegetationMaskSource.FromMask(authored, src);
        Assert.Equal(8, src.Width);
        Assert.Equal(4, src.Height);
        Assert.Equal(3u, src.PlaneCount);

        byte[] blob = VegetationMaskSource.DensityBlob(authored).ToArray();
        Assert.Equal(8 * 4 * 3, blob.Length);

        VegetationMask loaded = src.Build(blob);
        Assert.Equal(3u, loaded.PlaneCount);
        for (uint p = 0; p < 3; p++)
        {
            for (int y = 0; y < 4; y++)
            {
                for (int x = 0; x < 8; x++)
                {
                    Assert.Equal(authored.DensityAt(p, x, y), loaded.DensityAt(p, x, y));
                }
            }
        }

        // A fresh object.
        Assert.NotEqual(authored.Uid, loaded.Uid);

        // A size mismatch or bad dimensions give an EMPTY mask, never a malformed one.
        Assert.True(src.Build(blob.AsSpan(0, blob.Length - 1)).IsEmpty);

        VegetationMaskSource bad = new VegetationMaskSource();
        VegetationMaskSource.FromMask(authored, bad);
        bad.PlaneCount = 0;
        Assert.True(bad.Build(blob).IsEmpty);

        VegetationMaskSource.FromMask(authored, bad);
        bad.Width = -1;
        Assert.True(bad.Build(blob).IsEmpty);

        // The stream name is the sidecar contract the builder and the editor persist share.
        Assert.Equal("densities", VegetationMaskSource.DensityStream);
    }
}
