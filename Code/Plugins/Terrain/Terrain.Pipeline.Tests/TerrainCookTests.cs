using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Heightfield.Resource;
using Diligent.Resource;
using Xunit;

namespace Terrain.Tests;

/// The terrain cook: an authored terrain into a product that binds its shared grid and carries
/// every reference it was given.
public class TerrainCookTests
{
    /// Every authored reference survives the cook, and the shared grid RESOLVES.
    ///
    /// The ids matter as much as the binding: the editor walks back from a terrain to the
    /// heightfield asset through them rather than searching for it.
    [Fact]
    public void ATerrainCooksAndResolvesItsSharedHeightfield()
    {
        using TerrainFixture fixture = new TerrainFixture("scratch_terrain_cook");
        Guid heightfieldId = fixture.AddHeightfield();
        Instance product = fixture.AddTerrainProduct();
        Guid terrainId = product.Id;

        Guid weightsId = new Guid(123, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);
        Guid baseAlbedoId = new Guid(111, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2);
        Guid paletteAlbedoId = new Guid(321, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3);

        TerrainAsset asset = new TerrainAsset
        {
            HeightfieldId = heightfieldId,
            WeightsId = weightsId,
            BaseAlbedoId = baseAlbedoId,
            BaseTileScale = 16.0f,

            // A small array keeps the cook quick.
            PaletteTextureSize = 64,
            CastShadows = false,
        };

        asset.PaletteAlbedoIds.Add(paletteAlbedoId);
        asset.PaletteAlbedoIds.Add(Guid.Empty);
        asset.PaletteTileScales.Add(4.0f);
        asset.PaletteTileScales.Add(8.0f);
        fixture.Cook(asset, product);

        using ResourceManager manager = NewManager(fixture);
        TerrainResource? terrain = manager.Bind<TerrainResource>(terrainId).Get;
        Assert.NotNull(terrain);

        Assert.False(terrain.CastShadows);
        Assert.Equal(2u, terrain.PaletteCount);
        Assert.Equal(16.0f, terrain.Base.TileScale, 0.001f);
        Assert.Equal(4.0f, terrain.Palette[0].TileScale, 0.001f);
        Assert.Equal(8.0f, terrain.Palette[1].TileScale, 0.001f);

        Assert.NotNull(terrain.Heightfield.Get);
        Assert.Equal(65, terrain.Heightfield.Get!.Size);

        // A non nil id BINDS even with no texture factory present: what the reference
        // resolves to on the GPU is the backend's business, not the cook's.
        Assert.True(terrain.Weights.IsBound);
        Assert.True(terrain.Base.Albedo.IsBound);
        Assert.True(terrain.Palette[0].Albedo.IsBound);
        Assert.False(terrain.Palette[1].Albedo.IsBound, "a nil id stays unbound");

        Assert.Equal(heightfieldId, terrain.Heightfield.Id);
        Assert.Equal(weightsId, terrain.Weights.Id);
        Assert.Equal(baseAlbedoId, terrain.Base.Albedo.Id);
        Assert.Equal(paletteAlbedoId, terrain.Palette[0].Albedo.Id);
    }

    /// A palette array is built ON DEMAND: one only exists when some layer authored that map.
    ///
    /// Otherwise every terrain would carry four full arrays of defaults, which is most of a
    /// terrain's memory spent on maps nothing samples.
    [Fact]
    public void APaletteArrayIsOnlyBuiltWhenALayerUsesIt()
    {
        using TerrainFixture fixture = new TerrainFixture("scratch_terrain_normal");
        Guid heightfieldId = fixture.AddHeightfield();
        Instance product = fixture.AddTerrainProduct();
        Guid terrainId = product.Id;

        Guid baseNormalId = new Guid(11, 0, 0, 0, 0, 0, 0, 0, 0, 0, 4);
        Guid paletteNormalId = new Guid(55, 0, 0, 0, 0, 0, 0, 0, 0, 0, 5);

        TerrainAsset asset = new TerrainAsset
        {
            HeightfieldId = heightfieldId,
            BaseAlbedoId = new Guid(111, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2),
            BaseNormalId = baseNormalId,
            BaseOrmId = new Guid(33, 0, 0, 0, 0, 0, 0, 0, 0, 0, 6),
            BaseTileScale = 16.0f,
            PaletteTextureSize = 64,
        };

        asset.PaletteAlbedoIds.Add(new Guid(321, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3));
        asset.PaletteAlbedoIds.Add(Guid.Empty);

        // Layer nought has one; layer one does not.
        asset.PaletteNormalIds.Add(paletteNormalId);
        asset.PaletteNormalIds.Add(Guid.Empty);
        asset.PaletteTileScales.Add(4.0f);
        asset.PaletteTileScales.Add(8.0f);
        fixture.Cook(asset, product);

        Assert.True(TerrainFixture.HasStream(product, TerrainPaletteData.NormalStream));

        // No layer authored an occlusion map, so no array was built for one.
        Assert.False(TerrainFixture.HasStream(product, TerrainPaletteData.OrmStream));

        // The layer with NO normal still gets a slice, and it is the flat one, so sampling the
        // array is uniform whatever a layer authored.
        List<byte> texels = [];
        TerrainFixture.ReadPalette(product, TerrainPaletteData.NormalStream, texels,
            out uint sliceSize, out uint mipCount, out uint sliceCount);
        Assert.Equal(2u, sliceCount);
        int secondSlice = TerrainPaletteData.SliceBytes(sliceSize, mipCount);
        Assert.Equal(128, texels[secondSlice + 0]);
        Assert.Equal(128, texels[secondSlice + 1]);
        Assert.Equal(255, texels[secondSlice + 2]);
        Assert.Equal(255, texels[secondSlice + 3]);

        using ResourceManager manager = NewManager(fixture);
        TerrainResource? terrain = manager.Bind<TerrainResource>(terrainId).Get;
        Assert.NotNull(terrain);

        Assert.True(terrain.Base.Normal.IsBound);
        Assert.Equal(baseNormalId, terrain.Base.Normal.Id);
        Assert.True(terrain.Base.Orm.IsBound);
        Assert.True(terrain.Palette[0].Normal.IsBound);
        Assert.Equal(paletteNormalId, terrain.Palette[0].Normal.Id);
        Assert.False(terrain.Palette[1].Normal.IsBound);
        Assert.False(terrain.Palette[0].Orm.IsBound, "none were authored");

        Assert.True(terrain.PaletteData!.HasNormal);
        Assert.False(terrain.PaletteData.HasOrm);
    }

    /// An albedo only terrain carries ONE array and nothing else.
    [Fact]
    public void AnAlbedoOnlyTerrainBuildsNoOtherArrays()
    {
        using TerrainFixture fixture = new TerrainFixture("scratch_terrain_albedo_only");
        Guid heightfieldId = fixture.AddHeightfield();
        Instance product = fixture.AddTerrainProduct();
        Guid terrainId = product.Id;

        TerrainAsset asset = new TerrainAsset
        {
            HeightfieldId = heightfieldId,
            BaseAlbedoId = new Guid(111, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2),
            PaletteTextureSize = 64,
        };

        asset.PaletteAlbedoIds.Add(new Guid(321, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3));
        asset.PaletteTileScales.Add(4.0f);
        fixture.Cook(asset, product);

        Assert.False(TerrainFixture.HasStream(product, TerrainPaletteData.NormalStream));
        Assert.False(TerrainFixture.HasStream(product, TerrainPaletteData.OrmStream));

        using ResourceManager manager = NewManager(fixture);
        TerrainPaletteData? palette = manager.Bind<TerrainResource>(terrainId).Get!.PaletteData;
        Assert.NotNull(palette);
        Assert.True(palette.IsValid);
        Assert.False(palette.HasNormal);
        Assert.False(palette.HasOrm);
        Assert.False(palette.HasHeight);
        Assert.False(palette.HasMask);
    }

    /// Height maps drive the blend between layers, so the authored CONTRAST has to survive with
    /// them, and a layer without one gets the mid height that blends neutrally.
    [Fact]
    public void HeightMapsAndTheirContrastSurviveTheCook()
    {
        using TerrainFixture fixture = new TerrainFixture("scratch_terrain_height");
        Guid heightfieldId = fixture.AddHeightfield();
        Instance product = fixture.AddTerrainProduct();
        Guid terrainId = product.Id;

        Guid baseHeightId = new Guid(77, 0, 0, 0, 0, 0, 0, 0, 0, 0, 7);
        Guid paletteHeightId = new Guid(55, 0, 0, 0, 0, 0, 0, 0, 0, 0, 8);

        TerrainAsset asset = new TerrainAsset
        {
            HeightfieldId = heightfieldId,
            BaseAlbedoId = new Guid(111, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2),
            BaseHeightId = baseHeightId,
            HeightBlendContrast = 0.4f,
            BaseTileScale = 16.0f,
            PaletteTextureSize = 64,
        };

        asset.PaletteAlbedoIds.Add(new Guid(321, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3));
        asset.PaletteAlbedoIds.Add(Guid.Empty);
        asset.PaletteHeightIds.Add(paletteHeightId);
        asset.PaletteHeightIds.Add(Guid.Empty);
        asset.PaletteTileScales.Add(4.0f);
        asset.PaletteTileScales.Add(8.0f);
        fixture.Cook(asset, product);

        Assert.True(TerrainFixture.HasStream(product, TerrainPaletteData.HeightStream));
        Assert.False(TerrainFixture.HasStream(product, TerrainPaletteData.NormalStream));

        List<byte> texels = [];
        TerrainFixture.ReadPalette(product, TerrainPaletteData.HeightStream, texels,
            out uint sliceSize, out uint mipCount, out uint sliceCount);
        Assert.Equal(2u, sliceCount);
        int secondSlice = TerrainPaletteData.SliceBytes(sliceSize, mipCount);
        for (int c = 0; c < 3; c++)
        {
            // Mid height, so neutral.
            Assert.Equal(128, texels[secondSlice + c]);
        }

        Assert.Equal(255, texels[secondSlice + 3]);

        using ResourceManager manager = NewManager(fixture);
        TerrainResource? terrain = manager.Bind<TerrainResource>(terrainId).Get;
        Assert.NotNull(terrain);
        Assert.True(terrain.Base.Height.IsBound);
        Assert.Equal(baseHeightId, terrain.Base.Height.Id);
        Assert.True(terrain.Palette[0].Height.IsBound);
        Assert.Equal(paletteHeightId, terrain.Palette[0].Height.Id);
        Assert.False(terrain.Palette[1].Height.IsBound);
        Assert.Equal(0.4f, terrain.HeightBlendContrast, 0.001f);
    }

    /// A mask cuts a layer away, so a layer WITHOUT one has to default to fully opaque: a
    /// transparent default would erase every layer that authored no mask.
    [Fact]
    public void AMaskLessLayerDefaultsToOpaque()
    {
        using TerrainFixture fixture = new TerrainFixture("scratch_terrain_mask");
        Guid heightfieldId = fixture.AddHeightfield();
        Instance product = fixture.AddTerrainProduct();
        Guid terrainId = product.Id;

        Guid paletteMaskId = new Guid(91, 0, 0, 0, 0, 0, 0, 0, 0, 0, 9);

        TerrainAsset asset = new TerrainAsset
        {
            HeightfieldId = heightfieldId,
            BaseAlbedoId = new Guid(111, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2),
            PaletteTextureSize = 64,
        };

        asset.PaletteAlbedoIds.Add(new Guid(321, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3));
        asset.PaletteAlbedoIds.Add(Guid.Empty);
        asset.PaletteMaskIds.Add(paletteMaskId);
        asset.PaletteMaskIds.Add(Guid.Empty);
        asset.PaletteTileScales.Add(4.0f);
        asset.PaletteTileScales.Add(8.0f);
        fixture.Cook(asset, product);

        Assert.True(TerrainFixture.HasStream(product, TerrainPaletteData.MaskStream));
        Assert.False(TerrainFixture.HasStream(product, TerrainPaletteData.HeightStream));

        List<byte> texels = [];
        TerrainFixture.ReadPalette(product, TerrainPaletteData.MaskStream, texels,
            out uint sliceSize, out uint mipCount, out uint sliceCount);
        Assert.Equal(2u, sliceCount);
        int secondSlice = TerrainPaletteData.SliceBytes(sliceSize, mipCount);
        for (int c = 0; c < 4; c++)
        {
            // Fully opaque.
            Assert.Equal(255, texels[secondSlice + c]);
        }

        using ResourceManager manager = NewManager(fixture);
        TerrainResource? terrain = manager.Bind<TerrainResource>(terrainId).Get;
        Assert.NotNull(terrain);
        Assert.True(terrain.Palette[0].Mask.IsBound);
        Assert.Equal(paletteMaskId, terrain.Palette[0].Mask.Id);
        Assert.False(terrain.Palette[1].Mask.IsBound);
        Assert.True(terrain.PaletteData!.HasMask);
    }

    /// Re-cooking without a map DELETES the sidecar it used to write.
    ///
    /// A left behind array would keep loading, so a map the author removed would go on being
    /// sampled with nothing on the page to say so.
    [Fact]
    public void ReCookingWithoutAMapDeletesItsStaleSidecar()
    {
        using TerrainFixture fixture = new TerrainFixture("scratch_terrain_stale");
        Guid heightfieldId = fixture.AddHeightfield();
        Instance product = fixture.AddTerrainProduct();
        Guid terrainId = product.Id;

        TerrainAsset withMask = new TerrainAsset
        {
            HeightfieldId = heightfieldId,
            BaseAlbedoId = new Guid(111, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2),
            PaletteTextureSize = 64,
        };

        withMask.PaletteAlbedoIds.Add(new Guid(321, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3));
        withMask.PaletteMaskIds.Add(new Guid(91, 0, 0, 0, 0, 0, 0, 0, 0, 0, 9));
        withMask.PaletteTileScales.Add(4.0f);
        fixture.Cook(withMask, product);
        Assert.True(TerrainFixture.HasStream(product, TerrainPaletteData.MaskStream));

        TerrainAsset withoutMask = new TerrainAsset
        {
            HeightfieldId = heightfieldId,
            BaseAlbedoId = new Guid(111, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2),
            PaletteTextureSize = 64,
        };

        withoutMask.PaletteAlbedoIds.Add(new Guid(321, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3));
        withoutMask.PaletteTileScales.Add(4.0f);
        fixture.Cook(withoutMask, product);
        Assert.False(TerrainFixture.HasStream(product, TerrainPaletteData.MaskStream));

        using ResourceManager manager = NewManager(fixture);
        TerrainPaletteData? palette = manager.Bind<TerrainResource>(terrainId).Get!.PaletteData;
        Assert.NotNull(palette);

        // The albedo array is still there.
        Assert.True(palette.IsValid);
        Assert.False(palette.HasMask);
    }

    /// A manager over the fixture's database with the heightfield and terrain factories. The
    /// fixture outlives it, and the terrain BORROWS from both.
    private static ResourceManager NewManager(TerrainFixture fixture)
    {
        ResourceManager manager = new ResourceManager(fixture.Database);
        manager.AddFactory(new HeightfieldFactory());
        manager.AddFactory(new TerrainFactory());
        return manager;
    }
}
