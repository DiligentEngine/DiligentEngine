using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Heightfield.Pipeline;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Terrain.Tests;

/// The terrain page over its markup (Data/Editor/PreviewPage.xml) and a scratch project, without
/// a host (no preview): its rows from the asset (the terrain's, the base layer's, the paint
/// layers a list of groups that adds and removes but does not reorder), each edit one undo step,
/// a layer added and removed with every list kept in line, new splat weights made beside the
/// terrain, and a terrain with no heightfield said so.
public class TerrainPageTests
{
    [Fact]
    [RequiresUnreferencedCode("The page reads the asset's fields by reflection.")]
    public void TheTerrainsRowsItsBaseLayersAndItsPaintLayersAListOfGroupsThatDoesNotReorder()
    {
        using Bed bed = new Bed();
        TerrainEditorPage page = bed.Open(bed.Hills);
        Assert.False(page.LoadFailed);
        Assert.Equal(bed.Heights.ToString(), Value(page.TerrainRows!, "heightfield"));
        Assert.Equal(typeof(Diligent.Heightfield.Heightfield),
            page.TerrainRows!.FindInfo("heightfield")!.ReferenceType);
        Assert.Equal(typeof(SplatWeights), page.TerrainRows.FindInfo("weights")!.ReferenceType);
        Assert.True(page.TerrainRows.GetValue("castShadows", 0).AsBool);
        Assert.Equal(typeof(Diligent.Textures.Resource.Texture),
            page.BaseRows!.FindInfo("albedo")!.ReferenceType);

        PropertyInfo? list = page.LayerRows!.FindInfo("layers");
        Assert.NotNull(list);
        Assert.Equal(PropertyKind.List, list.Kind);

        // A layer's place is its weight channel.
        Assert.Equal(0, list.ListOps & Toolkit.PropertyListMove);
        Assert.NotEqual(0, list.ListOps & Toolkit.PropertyListAdd);
        Assert.Equal(2, page.LayerRows.ElementCount("layers", 0));
        List<PropertyInfo> fields = [];
        page.LayerRows.GetProperties("layers.0", fields);

        // Albedo, normal, ORM, height, coverage, tile.
        Assert.Equal(6, fields.Count);
        Assert.Equal("Albedo", fields[0].ShownName);
        Assert.Equal("Coverage", fields[4].ShownName);
        Assert.Equal(PropertyKind.Float, fields[5].Kind);
        List<PropertyInfo> layers = [];
        page.LayerRows.GetProperties("layers", layers);
        Assert.Equal(2, layers.Count);

        // Its channel, as the paint tool numbers it.
        Assert.Equal("Layer 1", layers[0].ShownName);

        // The albedo's name when the project has it.
        Assert.Equal("No albedo", layers[1].Summary);
        Assert.Equal(bed.Grass.ToString(), Value(page.LayerRows, "layers.0.albedo"));
        Assert.Equal(bed.GrassNormal.ToString(), Value(page.LayerRows, "layers.0.normal"));
        Assert.Equal(bed.Rock.ToString(), Value(page.LayerRows, "layers.1.albedo"));

        // Past the short list: none.
        Assert.Empty(Value(page.LayerRows, "layers.1.normal"));
        Assert.Equal(48.0, page.LayerRows.GetValue("layers.1.tile", 0).AsFloat, 0.001);
        Assert.Empty(page.Notice("heightfield"));
        Assert.Equal("Not cooked yet: Save to cook it", page.Fact("Grid"));

        // Opening it changes nothing; its first edit makes every layer list as long as the
        // albedos.
        TerrainAsset? asset = page.Asset;
        Assert.NotNull(asset);
        Assert.Single(asset.PaletteNormalIds);
        Assert.False(page.IsDirty);
        page.EditRow(page.LayerRows, "layers.0.tile", new Variant(20.0));
        Assert.Equal(2, page.Asset!.PaletteNormalIds.Count);
        Assert.Equal(2, page.Asset.PaletteMaskIds.Count);

        TerrainEditorPage empty = bed.Open(bed.Bare);
        Assert.NotEmpty(empty.Notice("heightfield"));
        Assert.Equal(0, empty.LayerRows!.ElementCount("layers", 0));
        empty.OnClose();
        page.OnClose();
    }

    [Fact]
    [RequiresUnreferencedCode("The page reads the asset's fields by reflection.")]
    public void AMapPickedATilingAndASwitchEachOneUndoStep()
    {
        using Bed bed = new Bed();
        TerrainEditorPage page = bed.Open(bed.Hills);
        page.EditRow(page.LayerRows!, "layers.1.normal", new Variant(bed.Moss.ToString()));
        page.EditRow(page.LayerRows!, "layers.0.tile", new Variant(24.0));
        page.EditRow(page.TerrainRows!, "castShadows", new Variant(false));
        page.EditRow(page.BaseRows!, "albedo", new Variant(bed.Grass.ToString()));
        Assert.Equal(bed.Moss, page.Asset!.PaletteNormalIds[1]);
        Assert.Equal(24.0f, page.Asset.PaletteTileScales[0], 0.001f);
        Assert.False(page.Asset.CastShadows);
        Assert.Equal(bed.Grass, page.Asset.BaseAlbedoId);
        Assert.True(page.IsDirty);

        page.Commands.Undo();
        Assert.Equal(Guid.Empty, page.Asset.BaseAlbedoId);
        page.Commands.Undo();
        Assert.True(page.Asset.CastShadows);

        // The row follows its undo.
        Assert.True(page.TerrainRows!.GetValue("castShadows", 0).AsBool);
        page.Commands.Undo();
        Assert.Equal(16.0f, page.Asset.PaletteTileScales[0], 0.001f);
        page.Commands.Undo();

        // As it was read: the short list back.
        Assert.Single(page.Asset.PaletteNormalIds);
        Assert.Empty(Value(page.LayerRows!, "layers.1.normal"));
        page.OnClose();
    }

    [Fact]
    [RequiresUnreferencedCode("The page reads the asset's fields by reflection.")]
    public void ALayerAddedAtTheEndAndOneRemovedKeepEveryListInLineEachOneUndoStep()
    {
        using Bed bed = new Bed();
        TerrainEditorPage page = bed.Open(bed.Hills);

        Assert.True(page.LayerRows!.EditList("layers",
            new ListEdit(ListEdit.ListOp.Insert, 2)));
        Assert.Equal(3, page.Asset!.PaletteAlbedoIds.Count);
        Assert.Equal(3, page.Asset.PaletteHeightIds.Count);
        Assert.Equal(3, page.Asset.PaletteTileScales.Count);
        Assert.Equal(3, page.LayerRows.ElementCount("layers", 0));

        // The first removed: those after it move down, their maps with them.
        Assert.True(page.LayerRows.EditList("layers",
            new ListEdit(ListEdit.ListOp.Remove, 0)));
        Assert.Equal(2, page.Asset.PaletteAlbedoIds.Count);
        Assert.Equal(bed.Rock, page.Asset.PaletteAlbedoIds[0]);

        // Grass's normal went with grass.
        Assert.Equal(Guid.Empty, page.Asset.PaletteNormalIds[0]);
        Assert.Equal(48.0f, page.Asset.PaletteTileScales[0], 0.001f);
        Assert.Equal(bed.Rock.ToString(), Value(page.LayerRows, "layers.0.albedo"));

        // The removal.
        page.Commands.Undo();
        Assert.Equal(3, page.Asset.PaletteAlbedoIds.Count);
        Assert.Equal(bed.Grass, page.Asset.PaletteAlbedoIds[0]);
        Assert.Equal(bed.GrassNormal, page.Asset.PaletteNormalIds[0]);

        // The add.
        page.Commands.Undo();
        Assert.Equal(2, page.Asset.PaletteAlbedoIds.Count);
        Assert.Equal(2, page.LayerRows.ElementCount("layers", 0));
        page.OnClose();
    }

    [Fact]
    [RequiresUnreferencedCode("The page reads the asset's fields by reflection.")]
    public void NewSplatWeightsMakesThemBesideTheTerrainAndGivesThemToItOnce()
    {
        using Bed bed = new Bed();
        TerrainEditorPage page = bed.Open(bed.Hills);
        Assert.NotNull(page.SplatButton);
        Assert.True(page.SplatButton.Enabled);
        Assert.True(page.CreateSplatWeights(512));
        Assert.NotEqual(Guid.Empty, page.Asset!.WeightsId);
        Instance? made = bed.Project.SourceDb.GetInstance(page.Asset.WeightsId);
        Assert.NotNull(made);
        Assert.Equal("Hills_splat", made.Name);
        Assert.Same(bed.Hills.OwningGroup, made.OwningGroup);
        SplatmapAsset? splat = made.ReadObject() as SplatmapAsset;
        Assert.NotNull(splat);
        Assert.Equal(512, splat.Width);
        Assert.Equal(page.Asset.WeightsId.ToString(), Value(page.TerrainRows!, "weights"));

        // It has some now.
        Assert.False(page.SplatButton.Enabled);
        Assert.False(page.CreateSplatWeights(1024));

        // The terrain lets them go; the asset made stays.
        page.Commands.Undo();
        Assert.Equal(Guid.Empty, page.Asset.WeightsId);
        Assert.True(page.SplatButton.Enabled);

        // Made again, they take a free name: the weights the undo left are not written over.
        Guid first = made.Id;
        Assert.True(page.CreateSplatWeights(256));
        Assert.NotEqual(Guid.Empty, page.Asset.WeightsId);
        Assert.NotEqual(first, page.Asset.WeightsId);
        Instance? again = bed.Project.SourceDb.GetInstance(page.Asset.WeightsId);
        Assert.NotNull(again);
        Assert.Equal("Hills_splat.2", again.Name);
        SplatmapAsset? kept =
            bed.Project.SourceDb.GetInstance(first)!.ReadObject() as SplatmapAsset;
        Assert.NotNull(kept);
        Assert.Equal(512, kept.Width);
        page.OnClose();
    }

    [Fact]
    [RequiresUnreferencedCode("The page reads the asset's fields by reflection.")]
    public void NewSplatWeightsNeverWritesOverAnotherAssetHoldingTheirName()
    {
        using Bed bed = new Bed();

        // A terrain named as the splat weights would be: the weights must not land in it.
        Instance? holder = bed.Bare.OwningGroup!.CreateInstance("Bare_splat",
            typeof(TerrainAsset).FullName!);
        Assert.NotNull(holder);
        TerrainAsset holderAsset = new TerrainAsset
        {
            HeightfieldId = bed.Heights,
        };

        Assert.True(holder.WriteObject(holderAsset).IsOk);

        TerrainEditorPage page = bed.Open(bed.Bare);
        Assert.True(page.CreateSplatWeights(128));
        Instance? made = bed.Project.SourceDb.GetInstance(page.Asset!.WeightsId);
        Assert.NotNull(made);
        Assert.NotSame(holder, made);
        Assert.Equal("Bare_splat.2", made.Name);
        TerrainAsset? still = holder.ReadObject() as TerrainAsset;
        Assert.NotNull(still);
        Assert.Equal(bed.Heights, still.HeightfieldId);
        page.OnClose();
    }

    private static string Value(PropertyBag rows, string path) =>
        rows.GetValue(path, 0).AsString;

    /// Markup under the data root, with the elements the editor's window registers.
    private static Node? LoadMarkup(string relative)
    {
        string data = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, data);

        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(CorePath.Join(data, relative), bytes).IsOk);

        ElementTypes.RegisterGuiElements();
        Toolkit.RegisterToolkitElements();
        MarkupLoader loader = new MarkupLoader(ElementSet.All());
        return loader.LoadFromString(System.Text.Encoding.UTF8.GetString([.. bytes]));
    }

    /// A project with a terrain ("Hills": a heightfield, two layers, only the first with a normal
    /// map, as an older terrain keeps them) and one with nothing ("Bare").
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_terrain_page_project";

        [RequiresUnreferencedCode("Writes the assets through the serializable registry.")]
        internal Bed()
        {
            // The instances' types, written and read back.
            TerrainPipeline.RegisterAll();
            HeightfieldPipeline.RegisterAll();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);

            string typeName = typeof(TerrainAsset).FullName!;
            Instance? hills = Project.SourceDb.RootGroup!.CreateInstance("Hills", typeName);
            Instance? bare = Project.SourceDb.RootGroup.CreateInstance("Bare", typeName);
            Assert.NotNull(hills);
            Assert.NotNull(bare);
            Hills = hills;
            Bare = bare;

            TerrainAsset terrain = new TerrainAsset();
            Assert.True(Bare.WriteObject(terrain).IsOk);
            terrain.HeightfieldId = Heights;
            terrain.PaletteAlbedoIds.Add(Grass);
            terrain.PaletteAlbedoIds.Add(Rock);
            terrain.PaletteTileScales.Add(16.0f);
            terrain.PaletteTileScales.Add(48.0f);

            // Ragged: rock has none, nor any ORM.
            terrain.PaletteNormalIds.Add(GrassNormal);
            Assert.True(Hills.WriteObject(terrain).IsOk);
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal Instance Hills { get; }

        internal Instance Bare { get; }

        internal Guid Heights { get; } = new Guid(0x7e, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);

        internal Guid Grass { get; } = new Guid(0x7e, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2);

        internal Guid Rock { get; } = new Guid(0x7e, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3);

        internal Guid GrassNormal { get; } = new Guid(0x7e, 0, 0, 0, 0, 0, 0, 0, 0, 0, 4);

        internal Guid Moss { get; } = new Guid(0x7e, 0, 0, 0, 0, 0, 0, 0, 0, 0, 5);

        /// The page over `instance`.
        [RequiresUnreferencedCode("The page reads the asset's fields by reflection.")]
        internal TerrainEditorPage Open(Instance instance) =>
            new TerrainEditorPage(Context, new AssetPageServices { LoadMarkup = LoadMarkup },
                instance);

        public void Dispose()
        {
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
