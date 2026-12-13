using System;
using Diligent.Core;
using Diligent.Heightfield;
using Diligent.Resource;
using Xunit;

namespace Terrain.Tests;

/// The terrain as a cooked resource: what it references, and how the factory resolves it.
public class TerrainResourceTests
{
    /// The whole path: a cooked heightfield, a terrain referencing it, and a bind that
    /// resolves the two through ONE manager.
    [Fact]
    public void ATerrainResolvesItsSharedHeightfield()
    {
        using TerrainFixture fixture = new TerrainFixture("scratch_terrain_resource");

        Heightfield grid = new Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);
        Guid heightfieldId = fixture.AuthorHeightfield("hf", grid);

        TerrainSource source = new TerrainSource
        {
            HeightfieldId = heightfieldId,
            BaseTileScale = 16.0f,
            CastShadows = false,
        };

        // Unset albedos: there is no GPU factory here, and the terrain still has its shape.
        source.PaletteAlbedoIds.Add(Guid.Empty);
        source.PaletteAlbedoIds.Add(Guid.Empty);
        source.PaletteTileScales.Add(4.0f);
        source.PaletteTileScales.Add(8.0f);
        Guid terrainId = fixture.AuthorTerrain("terrain", source);

        using ResourceManager manager = fixture.CreateManager();

        Proxy<TerrainResource> bound = manager.Bind<TerrainResource>(terrainId);
        TerrainResource? terrain = bound.Get;
        Assert.NotNull(terrain);

        Assert.False(terrain.CastShadows);
        Assert.Equal(2u, terrain.PaletteCount);
        Assert.Equal(16.0f, terrain.Base.TileScale, 0.01f);
        Assert.Equal(4.0f, terrain.Palette[0].TileScale, 0.01f);
        Assert.Equal(8.0f, terrain.Palette[1].TileScale, 0.01f);

        // The grid resolved through the same manager, which is what makes it shared.
        Assert.NotNull(terrain.Heightfield.Get);
        Assert.Equal(65, terrain.Heightfield.Get!.Size);
        Assert.Equal(0.0f, terrain.Heightfield.Get!.GetHeightAt(0.0f, 0.0f), 0.01f);
        Assert.Equal(heightfieldId, terrain.Heightfield.Id);
    }

    /// The splat weights resolve the same way, and their absence is pure base rather than a
    /// failure.
    [Fact]
    public void TheSplatWeightsResolveWhenThereAreSome()
    {
        using TerrainFixture fixture = new TerrainFixture("scratch_terrain_weights");

        SplatWeights weights = new SplatWeights(16, 16);
        _ = SplatBrush.Paint(weights, 0.5f, 0.5f, 0.5f, 0.5f, 3, 1.0f);
        Guid weightsId = fixture.AuthorSplatWeights("weights", weights);

        TerrainSource source = new TerrainSource { WeightsId = weightsId };
        Guid terrainId = fixture.AuthorTerrain("terrain", source);

        using ResourceManager manager = fixture.CreateManager();

        TerrainResource? terrain = manager.Bind<TerrainResource>(terrainId).Get;
        Assert.NotNull(terrain);
        Assert.NotNull(terrain.Weights.Get);
        Assert.Equal(16, terrain.Weights.Get!.Width);
        Assert.Equal(weights.WeightOfLayer(8, 8, 3), terrain.Weights.Get!.WeightOfLayer(8, 8, 3));
    }

    /// A terrain referencing NOTHING still builds: an unbound reference is the renderer's
    /// stand in, and a terrain that failed to build is a hole in the world.
    [Fact]
    public void ATerrainWithNoReferencesStillBuilds()
    {
        using TerrainFixture fixture = new TerrainFixture("scratch_terrain_bare");

        TerrainSource source = new TerrainSource();
        Guid terrainId = fixture.AuthorTerrain("bare", source);

        using ResourceManager manager = fixture.CreateManager();

        TerrainResource? terrain = manager.Bind<TerrainResource>(terrainId).Get;
        Assert.NotNull(terrain);
        Assert.Null(terrain.Heightfield.Get);
        Assert.Null(terrain.Weights.Get);
        Assert.Equal(0u, terrain.PaletteCount);
        Assert.Null(terrain.PaletteData);
        Assert.True(terrain.CastShadows, "and the defaults survived");
        Assert.Equal(0.25f, terrain.HeightBlendContrast, 0.01f);
    }

    /// A palette layer with FEWER tile scales than albedos falls back to one rather than
    /// reading past the end of the list.
    [Fact]
    public void AMissingTileScaleFallsBackToOne()
    {
        using TerrainFixture fixture = new TerrainFixture("scratch_terrain_scales");

        TerrainSource source = new TerrainSource();
        source.PaletteAlbedoIds.Add(Guid.Empty);
        source.PaletteAlbedoIds.Add(Guid.Empty);
        source.PaletteTileScales.Add(4.0f);
        Guid terrainId = fixture.AuthorTerrain("terrain", source);

        using ResourceManager manager = fixture.CreateManager();

        TerrainResource? terrain = manager.Bind<TerrainResource>(terrainId).Get;
        Assert.NotNull(terrain);
        Assert.Equal(2u, terrain.PaletteCount);
        Assert.Equal(4.0f, terrain.Palette[0].TileScale, 0.01f);
        Assert.Equal(1.0f, terrain.Palette[1].TileScale, 0.01f);
    }

    /// The cooked source round trips through the database, which is what the cook writes.
    [Fact]
    public void TheSourceRoundTripsThroughTheDatabase()
    {
        using TerrainFixture fixture = new TerrainFixture("scratch_terrain_roundtrip");

        TerrainSource written = new TerrainSource
        {
            HeightfieldId = new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11),
            WeightsId = new Guid(2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12),
            BaseAlbedoId = new Guid(3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13),
            BaseTileScale = 16.0f,
            HeightBlendContrast = 0.75f,
            CastShadows = false,
        };

        written.PaletteAlbedoIds.Add(new Guid(4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14));
        written.PaletteAlbedoIds.Add(new Guid(5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15));
        written.PaletteTileScales.Add(4.0f);
        written.PaletteTileScales.Add(8.0f);

        Guid id = fixture.AuthorTerrain("roundtrip", written);
        TerrainSource? read = fixture.Database.GetInstance(id)!.ReadObject() as TerrainSource;
        Assert.NotNull(read);
        Assert.Equal(written.HeightfieldId, read.HeightfieldId);
        Assert.Equal(written.WeightsId, read.WeightsId);
        Assert.Equal(written.BaseAlbedoId, read.BaseAlbedoId);
        Assert.Equal(16.0f, read.BaseTileScale, 0.01f);
        Assert.Equal(0.75f, read.HeightBlendContrast, 0.01f);
        Assert.False(read.CastShadows);
        Assert.Equal(2, read.PaletteAlbedoIds.Count);
        Assert.Equal(written.PaletteAlbedoIds[1], read.PaletteAlbedoIds[1]);
        Assert.Equal(4.0f, read.PaletteTileScales[0], 0.01f);
    }

    // ---- the palette sidecars ----

    [Fact]
    public void ThePaletteArrayIsReadFromItsSidecar()
    {
        using TerrainFixture fixture = new TerrainFixture("scratch_terrain_palette");

        TerrainSource source = new TerrainSource();
        source.PaletteAlbedoIds.Add(Guid.Empty);
        Guid terrainId = fixture.AuthorTerrain("terrain", source);

        // Two slices of a two by two albedo with two mips: 2x2 plus 1x1, four bytes a texel.
        int bytes = TerrainPaletteData.SliceBytes(2, 2) * 2;
        fixture.WritePalette(terrainId, TerrainPaletteData.AlbedoStream, 2, 2, 2,
            Filled(bytes, 7));

        using ResourceManager manager = fixture.CreateManager();

        TerrainResource? terrain = manager.Bind<TerrainResource>(terrainId).Get;
        Assert.NotNull(terrain);
        TerrainPaletteData? palette = terrain.PaletteData;
        Assert.NotNull(palette);
        Assert.True(palette.IsValid);
        Assert.Equal(2u, palette.SliceSize);
        Assert.Equal(2u, palette.MipCount);
        Assert.Equal(2u, palette.SliceCount);
        Assert.Equal(bytes, palette.Texels.Count);
        Assert.Equal(7, palette.Texels[0]);

        // The other maps were never cooked, so the renderer binds its stand ins.
        Assert.False(palette.HasNormal);
        Assert.False(palette.HasOrm);
        Assert.False(palette.HasHeight);
        Assert.False(palette.HasMask);
    }

    [Fact]
    public void TheSecondaryArraysAreReadWhenTheyWereCooked()
    {
        using TerrainFixture fixture = new TerrainFixture("scratch_terrain_palette_maps");

        TerrainSource source = new TerrainSource();
        source.PaletteAlbedoIds.Add(Guid.Empty);
        Guid terrainId = fixture.AuthorTerrain("terrain", source);

        int bytes = TerrainPaletteData.SliceBytes(2, 2);
        fixture.WritePalette(terrainId, TerrainPaletteData.AlbedoStream, 2, 2, 1,
            Filled(bytes, 1));
        fixture.WritePalette(terrainId, TerrainPaletteData.NormalStream, 2, 2, 1,
            Filled(bytes, 2));
        fixture.WritePalette(terrainId, TerrainPaletteData.MaskStream, 2, 2, 1,
            Filled(bytes, 3));

        using ResourceManager manager = fixture.CreateManager();

        TerrainPaletteData? palette = manager.Bind<TerrainResource>(terrainId).Get!.PaletteData;
        Assert.NotNull(palette);
        Assert.True(palette.HasNormal);
        Assert.Equal(2, palette.NormalTexels[0]);
        Assert.True(palette.HasMask);
        Assert.Equal(3, palette.MaskTexels[0]);
        Assert.False(palette.HasOrm, "that one was never cooked");
    }

    /// A secondary array whose GEOMETRY does not match the albedo's is REFUSED: binding it
    /// beside the albedo would sample a different slice for the same layer, which is a stale
    /// or truncated cook rather than a usable one.
    [Fact]
    public void AMismatchedSecondaryArrayIsRefused()
    {
        using TerrainFixture fixture = new TerrainFixture("scratch_terrain_palette_mismatch");

        TerrainSource source = new TerrainSource();
        source.PaletteAlbedoIds.Add(Guid.Empty);
        Guid terrainId = fixture.AuthorTerrain("terrain", source);

        fixture.WritePalette(terrainId, TerrainPaletteData.AlbedoStream, 2, 2, 1,
            Filled(TerrainPaletteData.SliceBytes(2, 2), 1));

        // A different slice size, and the bytes to match it.
        fixture.WritePalette(terrainId, TerrainPaletteData.NormalStream, 4, 3, 1,
            Filled(TerrainPaletteData.SliceBytes(4, 3), 2));

        using ResourceManager manager = fixture.CreateManager();

        TerrainPaletteData? palette = manager.Bind<TerrainResource>(terrainId).Get!.PaletteData;
        Assert.NotNull(palette);
        Assert.True(palette.IsValid);
        Assert.False(palette.HasNormal);
        Assert.Empty(palette.NormalTexels);
    }

    /// A palette whose texels do not match its own header is NOT valid, and says so rather
    /// than being uploaded as whatever length it happens to be.
    [Fact]
    public void ATruncatedPaletteIsNotValid()
    {
        using TerrainFixture fixture = new TerrainFixture("scratch_terrain_palette_short");

        TerrainSource source = new TerrainSource();
        Guid terrainId = fixture.AuthorTerrain("terrain", source);

        fixture.WritePalette(terrainId, TerrainPaletteData.AlbedoStream, 8, 4, 3, Filled(16, 5));

        using ResourceManager manager = fixture.CreateManager();

        TerrainPaletteData? palette = manager.Bind<TerrainResource>(terrainId).Get!.PaletteData;
        Assert.NotNull(palette);
        Assert.False(palette.IsValid);
    }

    /// The slice geometry: a full mip chain down to one by one, four bytes a texel.
    [Fact]
    public void SliceBytesCountTheWholeMipChain()
    {
        Assert.Equal(4, TerrainPaletteData.SliceBytes(1, 1));
        Assert.Equal((4 + 1) * 4, TerrainPaletteData.SliceBytes(2, 2));
        Assert.Equal((16 + 4 + 1) * 4, TerrainPaletteData.SliceBytes(4, 3));
        Assert.Equal(16 * 4, TerrainPaletteData.SliceBytes(4, 1));
        Assert.Equal(0, TerrainPaletteData.SliceBytes(0, 0));
    }

    /// The cooked records carry EXPLICIT data versions: the terrain's layout has grown five
    /// times, and a payload from before any of those additions is refused rather than read
    /// as though the fields were there.
    [Fact]
    public void TheCookedRecordsAreVersioned()
    {
        Assert.Equal(5u, TerrainSource.DataVersion);
        Assert.Equal(1u, SplatWeightsSource.DataVersion);
    }

    private static byte[] Filled(int bytes, byte value)
    {
        byte[] texels = new byte[bytes];
        texels.AsSpan().Fill(value);
        return texels;
    }
}
