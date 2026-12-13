using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Terrain.Tests;

/// The terrain page's headless half: the cooked terrain's facts, the undo snapshot round trip
/// over every authored field, and the palette's structural verbs.
public class TerrainEditorPageTests
{
    [Fact]
    public void TheFactsSayTheGridWorldSizeChunksLayersAndShadowsOfACookedTerrain()
    {
        Diligent.Heightfield.Heightfield grid = new Diligent.Heightfield.Heightfield(129,
            new Float2(128.0f, 128.0f), 0.0f, 20.0f);
        TerrainResource res = new TerrainResource();
        res.Heightfield.SetDirect(grid);
        res.CastShadows = true;
        res.Palette.Add(new TerrainLayer());
        res.Palette.Add(new TerrainLayer());
        List<TerrainFact> facts = [];
        TerrainFact.Of(res, facts);
        Assert.Equal("129 x 129", FactOf(facts, "Grid"));
        Assert.Equal("128 x 128 m", FactOf(facts, "World"));

        // 129 is two chunks a side.
        Assert.Equal("2 x 2 (4)", FactOf(facts, "Chunks"));
        Assert.Equal("2", FactOf(facts, "Paint layers"));
        Assert.Equal("Yes", FactOf(facts, "Casts shadows"));
    }

    [Fact]
    public void TheFactsSayWhenThereIsNoHeightfield()
    {
        TerrainResource res = new TerrainResource
        {
            CastShadows = false,
        };

        List<TerrainFact> facts = [];
        TerrainFact.Of(res, facts);
        Assert.NotEmpty(facts);
        Assert.Equal("No heightfield", facts[0].Value);
        Assert.Equal("No", facts[^1].Value);
    }

    /// Every authored field survives the blob: the references, the base maps, the parallel
    /// palette lists including the optional normal, ORM, height and mask ids, the tiling,
    /// the blend contrast and the shadow flag.
    [Fact]
    public void TheSnapshotRoundTripsEveryAuthoredField()
    {
        TerrainPipeline.RegisterAll();
        TerrainAsset a = new TerrainAsset
        {
            HeightfieldId = new Guid(11, 0, 0, 0, 0, 0, 0, 0, 0, 0, 22),
            WeightsId = new Guid(33, 0, 0, 0, 0, 0, 0, 0, 0, 0, 44),
            BaseAlbedoId = new Guid(55, 0, 0, 0, 0, 0, 0, 0, 0, 0, 66),
            BaseNormalId = new Guid(101, 0, 0, 0, 0, 0, 0, 0, 0, 0, 102),
            BaseOrmId = new Guid(103, 0, 0, 0, 0, 0, 0, 0, 0, 0, 104),
            BaseHeightId = new Guid(131, 0, 0, 0, 0, 0, 0, 0, 0, 0, 132),
            BaseTileScale = 24.0f,
            PaletteTextureSize = 512,
            HeightBlendContrast = 0.4f,
            CastShadows = false,
        };

        a.PaletteAlbedoIds.Add(new Guid(77, 0, 0, 0, 0, 0, 0, 0, 0, 0, 88));
        a.PaletteAlbedoIds.Add(Guid.Empty);
        a.PaletteTileScales.Add(16.0f);
        a.PaletteTileScales.Add(48.0f);
        a.PaletteNormalIds.Add(new Guid(201, 0, 0, 0, 0, 0, 0, 0, 0, 0, 202));
        a.PaletteNormalIds.Add(Guid.Empty);
        a.PaletteOrmIds.Add(Guid.Empty);
        a.PaletteOrmIds.Add(new Guid(203, 0, 0, 0, 0, 0, 0, 0, 0, 0, 204));
        a.PaletteHeightIds.Add(new Guid(211, 0, 0, 0, 0, 0, 0, 0, 0, 0, 212));
        a.PaletteHeightIds.Add(Guid.Empty);
        a.PaletteMaskIds.Add(new Guid(221, 0, 0, 0, 0, 0, 0, 0, 0, 0, 222));
        a.PaletteMaskIds.Add(Guid.Empty);

        List<byte> blob = [];
        TerrainAssetEdit.Snapshot(a, blob);
        Assert.NotEmpty(blob);

        TerrainAsset b = new TerrainAsset();
        Assert.True(TerrainAssetEdit.Apply(b, blob.ToArray()));
        Assert.Equal(a.HeightfieldId, b.HeightfieldId);
        Assert.Equal(a.WeightsId, b.WeightsId);
        Assert.Equal(a.BaseAlbedoId, b.BaseAlbedoId);
        Assert.Equal(a.BaseNormalId, b.BaseNormalId);
        Assert.Equal(a.BaseOrmId, b.BaseOrmId);
        Assert.Equal(a.BaseHeightId, b.BaseHeightId);
        Assert.Equal(24.0f, b.BaseTileScale, 1e-6f);
        Assert.Equal(2, b.PaletteAlbedoIds.Count);
        Assert.Equal(a.PaletteAlbedoIds[0], b.PaletteAlbedoIds[0]);
        Assert.Equal(Guid.Empty, b.PaletteAlbedoIds[1]);
        Assert.Equal(2, b.PaletteTileScales.Count);
        Assert.Equal(48.0f, b.PaletteTileScales[1], 1e-6f);
        Assert.Equal(2, b.PaletteNormalIds.Count);
        Assert.Equal(a.PaletteNormalIds[0], b.PaletteNormalIds[0]);
        Assert.Equal(Guid.Empty, b.PaletteNormalIds[1]);
        Assert.Equal(2, b.PaletteOrmIds.Count);
        Assert.Equal(Guid.Empty, b.PaletteOrmIds[0]);
        Assert.Equal(a.PaletteOrmIds[1], b.PaletteOrmIds[1]);
        Assert.Equal(2, b.PaletteHeightIds.Count);
        Assert.Equal(a.PaletteHeightIds[0], b.PaletteHeightIds[0]);
        Assert.Equal(2, b.PaletteMaskIds.Count);
        Assert.Equal(a.PaletteMaskIds[0], b.PaletteMaskIds[0]);
        Assert.Equal(512, b.PaletteTextureSize);
        Assert.Equal(0.4f, b.HeightBlendContrast, 1e-6f);
        Assert.False(b.CastShadows);

        // Applying what already matches reports nothing to do.
        Assert.False(TerrainAssetEdit.Apply(b, blob.ToArray()));
    }

    /// An asset that never populated its optional maps round trips empty lists and the
    /// default contrast; nothing is invented on the way through.
    [Fact]
    public void TheSnapshotKeepsNeverPopulatedMapsEmptyAndTheDefaultContrast()
    {
        TerrainPipeline.RegisterAll();
        TerrainAsset a = new TerrainAsset
        {
            BaseAlbedoId = new Guid(55, 0, 0, 0, 0, 0, 0, 0, 0, 0, 66),
        };

        a.PaletteAlbedoIds.Add(new Guid(77, 0, 0, 0, 0, 0, 0, 0, 0, 0, 88));
        a.PaletteTileScales.Add(16.0f);
        List<byte> blob = [];
        TerrainAssetEdit.Snapshot(a, blob);
        TerrainAsset b = new TerrainAsset();

        // Stale state the restore must clear.
        b.PaletteNormalIds.Add(Guid.Empty);
        Assert.True(TerrainAssetEdit.Apply(b, blob.ToArray()));
        Assert.Equal(Guid.Empty, b.BaseNormalId);
        Assert.Equal(Guid.Empty, b.BaseOrmId);
        Assert.Equal(Guid.Empty, b.BaseHeightId);
        Assert.Empty(b.PaletteNormalIds);
        Assert.Empty(b.PaletteOrmIds);
        Assert.Empty(b.PaletteHeightIds);
        Assert.Empty(b.PaletteMaskIds);

        // The default preserved.
        Assert.Equal(0.25f, b.HeightBlendContrast, 1e-6f);
    }

    [Fact]
    public void AddAndRemoveLayerKeepTheParallelListsAligned()
    {
        TerrainAsset a = new TerrainAsset();
        TerrainAssetEdit.AddLayer(a);
        TerrainAssetEdit.AddLayer(a);
        Assert.Equal(2, a.PaletteAlbedoIds.Count);
        Assert.Equal(2, a.PaletteTileScales.Count);
        Assert.Equal(2, a.PaletteNormalIds.Count);
        Assert.Equal(2, a.PaletteOrmIds.Count);
        Assert.Equal(2, a.PaletteHeightIds.Count);
        Assert.Equal(2, a.PaletteMaskIds.Count);
        Assert.Equal(TerrainAssetEdit.NewLayerTileScale, a.PaletteTileScales[1]);

        a.PaletteAlbedoIds[1] = new Guid(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);
        Assert.True(TerrainAssetEdit.RemoveLayer(a, 0));
        Assert.Single(a.PaletteAlbedoIds);

        // The survivor shifted down.
        Assert.Equal(new Guid(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1), a.PaletteAlbedoIds[0]);
        Assert.Single(a.PaletteMaskIds);

        // No such layer.
        Assert.False(TerrainAssetEdit.RemoveLayer(a, 5));
        Assert.False(TerrainAssetEdit.RemoveLayer(a, -1));
    }

    /// An asset authored before a map kind existed has a short list; setting a map grows it
    /// to the albedo count rather than indexing past the end.
    [Fact]
    public void SettingAPaletteMapGrowsAShortListLazily()
    {
        TerrainAsset a = new TerrainAsset();
        a.PaletteAlbedoIds.Add(Guid.Empty);
        a.PaletteAlbedoIds.Add(Guid.Empty);
        a.PaletteAlbedoIds.Add(Guid.Empty);
        Assert.Empty(a.PaletteHeightIds);
        Assert.Equal(Guid.Empty, TerrainAssetEdit.MapId(a, PaletteMap.Height, 2));
        Guid id = new Guid(9, 0, 0, 0, 0, 0, 0, 0, 0, 0, 9);
        Assert.True(TerrainAssetEdit.SetPaletteMap(a, PaletteMap.Height, 2, id));
        Assert.Equal(3, a.PaletteHeightIds.Count);
        Assert.Equal(Guid.Empty, a.PaletteHeightIds[0]);
        Assert.Equal(id, a.PaletteHeightIds[2]);
        Assert.Equal(id, TerrainAssetEdit.MapId(a, PaletteMap.Height, 2));
        Assert.Same(a.PaletteNormalIds, TerrainAssetEdit.MapIds(a, PaletteMap.Normal));
        Assert.Same(a.PaletteOrmIds, TerrainAssetEdit.MapIds(a, PaletteMap.Orm));
        Assert.Same(a.PaletteMaskIds, TerrainAssetEdit.MapIds(a, PaletteMap.Mask));

        // Past the palette.
        Assert.False(TerrainAssetEdit.SetPaletteMap(a, PaletteMap.Mask, 3, id));
        Assert.Empty(a.PaletteMaskIds);
    }

    [Fact]
    public void TheFactoryReportsTheTerrainAssetPrimaryType()
    {
        // No services: the factory only.
        Diligent.Editor.App.AssetPageServicesSource none =
            new Diligent.Editor.App.AssetPageServicesSource();
        TerrainEditorPageFactory factory = new TerrainEditorPageFactory(none);
        Assert.Equal(typeof(TerrainAsset), factory.PrimaryType);
    }

    private static string FactOf(List<TerrainFact> facts, string name)
    {
        foreach (TerrainFact fact in facts)
        {
            if (fact.Name == name)
            {
                return fact.Value;
            }
        }

        return "?";
    }
}
