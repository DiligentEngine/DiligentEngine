using System.Collections.Generic;
using Diligent.Core;
using Diligent.Heightfield;
using Diligent.Render;
using Diligent.Scenes;
using Xunit;

namespace Terrain.Tests;

/// The GPU splat caches: the weight and index texture PAIR per painted raster, the palette
/// array and its tile scale buffer, and what a paint or a scale edit does to each.
public class SplatTextureCacheTests
{
    [Fact]
    public void ThePairCachesByUidAndVersionAndABumpDestroysAndRebuildsIt()
    {
        using NullDeviceFixture fixture = new NullDeviceFixture();
        TerrainSplatTextureCache cache = new TerrainSplatTextureCache();

        SplatWeights weights = new SplatWeights(8, 8);
        _ = SplatBrush.Paint(weights, 0.5f, 0.5f, 0.5f, 0.5f, 3, 1.0f);

        SplatTextureViews first = cache.GetOrCreate(fixture.Device, weights, weights.Version);
        Assert.True(first.WeightView.IsValid);
        Assert.True(first.IndexView.IsValid);
        Assert.NotEqual(first.IndexView, first.WeightView);
        Assert.Equal(1, cache.Size);

        // The same identity at the same version returns the SAME views, with no rebuild.
        SplatTextureViews again = cache.GetOrCreate(fixture.Device, weights, weights.Version);
        Assert.Equal(first.WeightView, again.WeightView);
        Assert.Equal(first.IndexView, again.IndexView);
        Assert.Equal(1, cache.Size);

        // A paint bumps the version: the entry rebuilds in place and BOTH old textures and
        // their views are destroyed (the device keeps them while a submitted frame samples
        // them).
        weights.BumpVersion();
        SplatTextureViews second = cache.GetOrCreate(fixture.Device, weights, weights.Version);
        Assert.True(second.WeightView.IsValid);
        Assert.NotEqual(first.WeightView, second.WeightView);
        Assert.NotEqual(first.IndexView, second.IndexView);
        Assert.Equal(1, cache.Size);
        Assert.False(fixture.Device.IsLive(first.WeightView));
        Assert.False(fixture.Device.IsLive(first.IndexView));

        // Clear destroys the live pair too, a scene destroy mid frame being the same in flight
        // case as the rebuild.
        cache.Clear(fixture.Device);
        Assert.False(fixture.Device.IsLive(second.WeightView));
        Assert.False(fixture.Device.IsLive(second.IndexView));
    }

    [Fact]
    public void TwoDistinctRastersNeverAlias()
    {
        using NullDeviceFixture fixture = new NullDeviceFixture();
        TerrainSplatTextureCache cache = new TerrainSplatTextureCache();

        SplatWeights a = new SplatWeights(4, 4);
        SplatWeights b = new SplatWeights(4, 4);
        Assert.NotEqual(a.Uid, b.Uid);

        SplatTextureViews va = cache.GetOrCreate(fixture.Device, a, a.Version);
        SplatTextureViews vb = cache.GetOrCreate(fixture.Device, b, b.Version);
        Assert.True(va.WeightView.IsValid);
        Assert.True(vb.WeightView.IsValid);
        Assert.NotEqual(vb.WeightView, va.WeightView);
        Assert.NotEqual(vb.IndexView, va.IndexView);
        Assert.Equal(2, cache.Size);

        cache.Clear(fixture.Device);
        Assert.Equal(0, cache.Size);
    }

    [Fact]
    public void AnEmptyRasterYieldsNoTextures()
    {
        using NullDeviceFixture fixture = new NullDeviceFixture();
        TerrainSplatTextureCache cache = new TerrainSplatTextureCache();

        SplatWeights empty = new SplatWeights();
        SplatTextureViews views = cache.GetOrCreate(fixture.Device, empty, empty.Version);
        Assert.False(views.WeightView.IsValid);
        Assert.False(views.IndexView.IsValid);
        Assert.Equal(0, cache.Size);
    }

    [Fact]
    public void ThePaletteKeysByDataAndTheScaleHash()
    {
        using NullDeviceFixture fixture = new NullDeviceFixture();
        TerrainPaletteTextureCache cache = new TerrainPaletteTextureCache();
        TerrainPaletteData data = MakePalette(3);

        float[] scales = [4.0f, 8.0f, 2.0f];

        PaletteGpu first = cache.GetOrCreate(fixture.Device, data, scales);
        Assert.True(first.ArrayView.IsValid);
        Assert.True(first.TileScaleBuffer.IsValid);
        Assert.Equal(1u, first.Generation);
        Assert.Equal(1, cache.Size);

        // The same data and the same scales return the SAME objects.
        PaletteGpu same = cache.GetOrCreate(fixture.Device, data, scales);
        Assert.Equal(first.ArrayView, same.ArrayView);
        Assert.Equal(first.TileScaleBuffer, same.TileScaleBuffer);
        Assert.Equal(first.Generation, same.Generation);

        // A per layer scale edit, which re-cooks nothing and so keeps the same identity,
        // rebuilds with the old set destroyed and the generation BUMPED: the material bind
        // cache keys on it.
        scales[1] = 16.0f;
        PaletteGpu second = cache.GetOrCreate(fixture.Device, data, scales);
        Assert.True(second.ArrayView.IsValid);
        Assert.Equal(2u, second.Generation);
        Assert.Equal(1, cache.Size);
        Assert.False(fixture.Device.IsLive(first.ArrayView),
            "the old array texture and view went with it");

        // A re-cook IS a new palette, and so a second entry.
        TerrainPaletteData recooked = MakePalette(3);
        Assert.NotEqual(data.Uid, recooked.Uid);

        PaletteGpu third = cache.GetOrCreate(fixture.Device, recooked, scales);
        Assert.True(third.ArrayView.IsValid);
        Assert.NotEqual(second.ArrayView, third.ArrayView);
        Assert.Equal(2, cache.Size);

        // Clear destroys both live entries; the device keeps a bound array texture until the
        // frames in flight are done with it.
        cache.Clear(fixture.Device);
        Assert.Equal(0, cache.Size);
        Assert.False(fixture.Device.IsLive(second.ArrayView));
        Assert.False(fixture.Device.IsLive(third.ArrayView));
    }

    [Fact]
    public void InvalidPaletteDataYieldsNothing()
    {
        using NullDeviceFixture fixture = new NullDeviceFixture();
        TerrainPaletteTextureCache cache = new TerrainPaletteTextureCache();

        // Zero sized, which is what an uncooked palette looks like.
        TerrainPaletteData bad = new TerrainPaletteData();
        PaletteGpu gpu = cache.GetOrCreate(fixture.Device, bad, default);
        Assert.False(gpu.ArrayView.IsValid);
        Assert.False(gpu.TileScaleBuffer.IsValid);
        Assert.Equal(0, cache.Size);
    }

    [Fact]
    public void AWeightsBearingTerrainDerivesBothOnExtract()
    {
        using NullDeviceFixture fixture = new NullDeviceFixture();

        using Scene scene = new Scene();
        TerrainScene.AddTerrainSceneManagers(scene);

        TerrainComponentManager? manager = scene.GetSystem<TerrainComponentManager>();
        Assert.NotNull(manager);
        manager.SetRenderContext(fixture.Device, 7);

        Heightfield grid = new Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);
        SplatWeights weights = new SplatWeights(32, 32);
        _ = SplatBrush.Paint(weights, 0.5f, 0.5f, 0.4f, 0.4f, 0, 1.0f);

        TerrainResource resource = new TerrainResource();
        resource.Heightfield.SetDirect(grid);
        resource.Weights.SetDirect(weights);
        resource.Palette.Add(new TerrainLayer());
        resource.PaletteData = MakePalette(1);

        EntityHandle entity = scene.CreateEntity("terrain");
        manager.Add(entity).Terrain.SetDirect(resource);
        scene.Start();

        ExtractedScene snapshot = new ExtractedScene();
        manager.ExtractRenderData(snapshot);
        Assert.Equal(1, manager.SplatTextureCount);
        Assert.Equal(1, manager.PaletteTextureCount);

        manager.ClearGpu();
        Assert.Equal(0, manager.SplatTextureCount);
        Assert.Equal(0, manager.PaletteTextureCount);
    }

    /// The smallest VALID palette blob: `slices` slices of a four by four chain, whose three
    /// mips exercise the chain arithmetic.
    private static TerrainPaletteData MakePalette(uint slices)
    {
        TerrainPaletteData data = new TerrainPaletteData
        {
            SliceSize = 4,
            MipCount = 3,
            SliceCount = slices,
        };

        int bytes = TerrainPaletteData.SliceBytes(4, 3) * (int)slices;
        for (int i = 0; i < bytes; i++)
        {
            data.Texels.Add(200);
        }

        return data;
    }
}
