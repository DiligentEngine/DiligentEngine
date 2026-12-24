using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Xunit;
using KeyCode = Diligent.GUI.KeyCode;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.App.Tests;

/// The asset types of the asset picker's project.
///
/// The Beef marked these `[AlwaysInclude]` so its linker kept their type data. Here they are
/// serializable, as every content type is, which is how the editor finds one by its stored name
/// and reads its attributes.
[Category("Rendering")]
public class PickMeshAsset : ISerializable
{
    public void Serialize(ISerializer ar)
    {
    }
}

public class PickSoundAsset : ISerializable
{
    public void Serialize(ISerializer ar)
    {
    }
}

/// The asset picker over its markup (Data/Editor/AssetPicker.xml) and a scratch project: the
/// groups a tree (Favourites and All first, then the project's, Content at the top); the current
/// value's group chosen and its row lit, the foot saying Esc keeps it; a group holding only what
/// the slot takes; a search over every group, each match saying where it lives; Favourites; tiles
/// or a list kept with the project for the next pick; Enter picking and closing; its close keeping
/// the value. Then a type taken by its short or full name, the wildcard or none taking any; a
/// row's type glyph and tint, without the browser's state columns; and the state saying what is
/// missing.
public class AssetPickerWindowTests
{
    /// A window closing destroys its root before the editor's pickers go: the asset picker then
    /// reads as closed, and detaching it reaches no root.
    ///
    /// The Beef released the root's last reference here. This port holds the root through a weak
    /// Element, so the case closes the GUI the root lives in, which is what empties that
    /// reference.
    [Fact]
    public void AnAssetPickerOutlivesTheRootItOpenedOver()
    {
        using Bed bed = new Bed();
        bed.Open(bed.Barrel.Id);
        Assert.True(bed.Picker.IsOpen);

        bed.CloseGui();
        Assert.False(bed.Picker.IsOpen);
        bed.Picker.Detach();
    }

    [Fact]
    public void TheGroupsATreeFavouritesAndAllFirstTheCurrentValuesGroupChosenItsRowLit()
    {
        using Bed bed = new Bed();
        bed.Open(bed.Barrel.Id);
        Assert.True(bed.Picker.IsOpen);
        Assert.Equal("Favourites | All PickMeshAssets | Content | Models | Town | Sounds",
            bed.Picker.Groups());
        Assert.Equal("Barrel | Bucket", bed.Picker.Rows());
        Assert.Equal("Barrel", bed.Picker.LitName);
        Assert.Equal("Town  ·  2 pickmeshassets", bed.Picker.Where);
        Assert.Equal("Enter picks, Esc keeps Barrel", bed.Picker.Hint);

        // In the window's middle, as every picker opens.
        Rect frame = bed.Picker.Content!.ScreenBounds;
        Assert.True(System.Math.Abs(frame.X + (frame.Width * 0.5f) - 450.0f) < 4.0f);
        Assert.True(System.Math.Abs(frame.Y + (frame.Height * 0.5f) - 300.0f) < 3.0f);
    }

    [Fact]
    public void AGroupHoldsWhatItHoldsAllEveryGroupsASearchEveryGroupsSayingWhereEachLives()
    {
        using Bed bed = new Bed();
        bed.Open(Guid.Empty);
        Assert.Equal("Crate | Barrel | Bucket", bed.Picker.Rows());
        Assert.Equal("Crate", bed.Picker.LitName);
        Assert.Equal("Enter picks, Esc closes", bed.Picker.Hint);
        Assert.True(bed.Picker.ChooseSource("Content"));
        Assert.Equal("Crate", bed.Picker.Rows());
        Assert.True(bed.Picker.ChooseSource("Sounds"));
        Assert.Equal(string.Empty, bed.Picker.Rows());
        Assert.Equal("No pickmeshassets here.", bed.Picker.StateText);
        Assert.False(bed.Picker.ChooseSource("Attic"), "no such group");

        bed.Picker.Search("bu");
        Assert.Equal("Bucket", bed.Picker.Rows());
        Assert.Equal("In every group  ·  1 pickmeshassets", bed.Picker.Where);

        bed.SizeList();
        AssetCell? cell = bed.Cell(0);
        Assert.NotNull(cell);
        Assert.Equal("PickMeshAsset in Content/Models/Town", cell.Kind);
        Assert.Equal("Content/Models/Town/Bucket (PickMeshAsset)", cell.Tooltip);

        bed.Picker.Search("zz");
        Assert.Equal("No pickmeshassets match \"zz\".", bed.Picker.StateText);
        bed.Picker.Search(string.Empty);
        Assert.Equal(string.Empty, bed.Picker.Rows());
    }

    [Fact]
    public void FavouritesHoldsTheStarredAssetsItTakes()
    {
        using Bed bed = new Bed();
        bed.Context.ToggleFavorite(bed.Bucket.Id);

        // Not a type it takes.
        bed.Context.ToggleFavorite(bed.Bell.Id);
        bed.Open(Guid.Empty);
        Assert.True(bed.Picker.ChooseSource("Favourites"));
        Assert.Equal("Bucket", bed.Picker.Rows());

        bed.Context.ToggleFavorite(bed.Bucket.Id);
        Assert.True(bed.Picker.ChooseSource("Favourites"));
        Assert.Equal("No favourite pickmeshassets: star one in the Assets panel.",
            bed.Picker.StateText);
    }

    [Fact]
    public void TilesOrAListKeptWithTheProjectForTheNextPick()
    {
        using Bed bed = new Bed();
        bed.Open(Guid.Empty);
        Assert.False(bed.Picker.ShowsTiles, "a list until the project says otherwise");
        Assert.Equal(ItemLayout.List, bed.Picker.List!.LayoutMode);

        bed.Picker.SetTiles(true);
        Assert.Equal(ItemLayout.Grid, bed.Picker.List.LayoutMode);
        Assert.True(bed.Picker.List.HasClass("asset-tiles"));

        EditorAssetBrowserSettings? saved = bed.Store.Find<EditorAssetBrowserSettings>();
        Assert.NotNull(saved);
        Assert.True(saved.PickerGridMode);
        Assert.False(saved.GridMode, "the browser's own choice untouched");
        Assert.Equal(1, bed.Saves);

        bed.Picker.Close();
        bed.Open(Guid.Empty);
        Assert.True(bed.Picker.ShowsTiles);
    }

    [Fact]
    public void DownThenEnterPicksTheNextRowAndClosesNonePicksNothing()
    {
        using Bed bed = new Bed();
        bed.Open(bed.Barrel.Id);
        _ = bed.Press(KeyCode.Down);
        Assert.Equal("Bucket", bed.Picker.LitName);

        // The last: kept.
        _ = bed.Press(KeyCode.Down);
        Assert.Equal("Bucket", bed.Picker.LitName);
        _ = bed.Press(KeyCode.Return);
        Assert.Single(bed.Chosen);
        Assert.Equal(bed.Bucket.Id, bed.Chosen[0]);
        Assert.False(bed.Picker.IsOpen);

        bed.Open(bed.Barrel.Id);
        Assert.NotNull(bed.Picker.CloseButton);
        Assert.True(bed.Picker.CloseButton.HandleActivate());

        // Nothing picked: the value stays.
        Assert.Single(bed.Chosen);
        Assert.False(bed.Picker.IsOpen);
    }

    [Fact]
    public void ATypeTakenByItsShortOrFullNameTheWildcardOrNoneTakingAny()
    {
        using Bed bed = new Bed();
        bed.Open(Guid.Empty, [bed.MeshName]);
        Assert.Equal("Crate | Barrel | Bucket", bed.Picker.Rows());
        bed.Picker.Close();

        bed.Open(Guid.Empty, ["PickSoundAsset"]);
        Assert.Equal("Bell", bed.Picker.Rows());
        bed.Picker.Close();

        bed.Open(Guid.Empty, ["PickSoundAsset", AssetPickerSlot.AnyAsset]);
        Assert.Equal("Crate | Barrel | Bell | Bucket", bed.Picker.Rows());
        Assert.StartsWith("Favourites | All Assets |", bed.Picker.Groups(),
            StringComparison.Ordinal);

        string[] meshes = ["PickMeshAsset"];
        Assert.True(AssetPickerWindow.Takes(bed.MeshName, meshes));
        Assert.False(AssetPickerWindow.Takes(bed.SoundName, meshes));
        Assert.True(AssetPickerWindow.Takes(bed.SoundName, []), "none named takes any");
    }

    [Fact]
    public void ARowsTypeGlyphAndTintWithoutTheBrowsersStateColumns()
    {
        using Bed bed = new Bed();
        bed.Open(Guid.Empty, [AssetPickerSlot.AnyAsset]);
        bed.SizeList();

        AssetCell? crate = bed.Cell(0);
        Assert.NotNull(crate);
        Assert.Equal("Crate", crate.Name);
        Assert.Equal("Editor/Icons/Types/PickMeshAsset.svg", crate.Glyph);
        Assert.Equal("cat-rendering", crate.GlyphClass);
        Assert.Equal("PickMeshAsset in Content", crate.Kind);
        Assert.False(crate.AlwaysExportPart.Displayed, "a pick asks nothing of its export");
        Assert.False(crate.ShowsBadge);

        AssetCell? bell = bed.Cell(2);
        Assert.NotNull(bell);
        Assert.Equal("Bell", bell.Name);
        Assert.Equal("Editor/Icons/Types/Asset.svg", bell.Glyph);
        Assert.Equal(string.Empty, bell.GlyphClass);
    }

    /// A long where gives way, never the name, nor is it drawn over it: in the picker it is cut in
    /// the middle, the type and the asset's own folder kept. Each where starts in one column.
    [Fact]
    public void ALongWhereGivesWayNeverTheNameNorDrawnOverItEachWhereStartsInOneColumn()
    {
        using Bed bed = new Bed();
        Group? deep = bed.Project.SourceDb.RootGroup.GetGroup("Models");
        Assert.NotNull(deep);
        foreach (string name in new[]
        {
            "Mechanics", "Bridge_Modular_With_A_Long_Name", "Bridge_Modular_Pieces_Also_Long",
        })
        {
            deep = deep!.CreateGroup(name);
        }

        Assert.NotNull(bed.Project.SourceDb.RootGroup.CreateInstance("Cube.051", bed.MeshName));
        Assert.NotNull(deep!.CreateInstance("Cube.051", bed.MeshName));

        // Goes first, while the tree it styled is there.
        EditorSheet sheet = new EditorSheet(true);

        bed.Open(Guid.Empty);

        // Every group's, each row saying where it lives.
        bed.Picker.Search("Cube");
        Assert.Equal("Cube.051 | Cube.051", bed.Picker.Rows());
        sheet.Apply(bed.Root!);

        // The rows made, then styled too.
        AssetCell? near = bed.Cell(0);
        AssetCell? far = bed.Cell(1);
        Assert.NotNull(near);
        Assert.NotNull(far);
        sheet.Apply(bed.Root!);
        bed.Layout();
        Assert.True(far.Kind.Length > near.Kind.Length, "the deep one's where is the long one");
        Assert.Equal(TextOverflow.EllipsisMiddle, far.KindLabel.TextOverflow);

        Rect farName = far.NameLabel.ScreenBounds;
        Rect farKind = far.KindLabel.ScreenBounds;
        Rect farRow = far.ScreenBounds;
        Assert.True(far.KindLabel.MeasureText().X > farKind.Width, "the where is cut");
        Assert.True(farName.Width >= far.NameLabel.MeasureText().X - 0.5f,
            "the name keeps its room");
        Assert.True(farKind.X >= farName.X + farName.Width - 0.5f, "the where after it");
        Assert.True(farKind.X + farKind.Width <= farRow.X + farRow.Width + 0.5f);

        // A column: where each asset lives starts at one x, whatever its name or its path.
        Assert.True(System.Math.Abs(near.KindLabel.ScreenBounds.X - farKind.X) < 0.5f);
        bed.Picker.Close();
    }

    [Fact]
    public void ARowsMenuPinsItAsAFavouriteOrUnpinsIt()
    {
        using Bed bed = new Bed();
        bed.Open(Guid.Empty);
        Assert.True(bed.Picker.ChooseSource("Favourites"));
        Assert.Equal(string.Empty, bed.Picker.Rows());
        Assert.True(bed.Picker.ChooseSource("All PickMeshAssets"));

        // Crate.
        bed.Picker.ShowRowMenu(0, new Float2(20.0f, 10.0f));
        Menu? menu = bed.Picker.RowMenu;
        Assert.NotNull(menu);

        MenuItem? pin = MenuRows.ItemNamed(menu, "Pin as Favourite");
        Assert.NotNull(pin);
        Assert.True(pin.HandleActivate());
        Assert.True(bed.Context.IsFavorite(bed.Crate.Id));
        Assert.True(bed.Picker.ChooseSource("Favourites"));
        Assert.Equal("Crate", bed.Picker.Rows());

        bed.Picker.ShowRowMenu(0, new Float2(20.0f, 10.0f));
        menu = bed.Picker.RowMenu;
        Assert.NotNull(menu);

        MenuItem? unpin = MenuRows.ItemNamed(menu, "Unpin Favourite");
        Assert.NotNull(unpin);
        Assert.True(unpin.HandleActivate());
        Assert.False(bed.Context.IsFavorite(bed.Crate.Id));

        // It left the Favourites shown.
        Assert.Equal(string.Empty, bed.Picker.Rows());
    }

    [Fact]
    public void AWholeGuidOfAnAssetTheSlotDoesNotTakeSaysWhatItIs()
    {
        using Bed bed = new Bed();
        bed.Open(Guid.Empty);
        bed.Picker.Search(bed.Bell.Id.ToString());
        Assert.Equal(string.Empty, bed.Picker.Rows());
        Assert.Equal("'Bell' is a PickSoundAsset, which this slot does not take.",
            bed.Picker.StateText);

        bed.Picker.Search("nothing like it");
        Assert.Equal("No pickmeshassets match \"nothing like it\".", bed.Picker.StateText);
    }

    [Fact]
    public void ARowShowsTheAssetsThumbnailSmallInItsIconsPlaceAsATileDoes()
    {
        using Bed bed = new Bed();
        bed.Picture = SvgDrawable.FromText(
            "<svg xmlns='http://www.w3.org/2000/svg' width='8' height='8'>"
            + "<rect width='8' height='8'/></svg>");
        bed.Open(Guid.Empty);
        Assert.True(bed.Picker.ChooseSource("All PickMeshAssets"));
        Assert.False(bed.Picker.ShowsTiles);
        bed.SizeList();

        AssetCell? crate = bed.Cell(0);
        Assert.NotNull(crate);
        Assert.True(crate.ShowsPicture);

        AssetCell? barrel = bed.Cell(1);
        Assert.NotNull(barrel);

        // None yet: its glyph.
        Assert.False(barrel.ShowsPicture);
    }

    /// Content (Crate, Models (Town (Barrel, Bell, Bucket)), Sounds) in an editor context with a
    /// project editor store; the picker over a root of a GUI of its own, 900 by 600.
    private sealed class Bed : IDisposable
    {
        private const string Dir = "scratch_asset_picker";

        internal Bed()
        {
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "Pick").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;

            MeshName = typeof(PickMeshAsset).FullName!;
            SoundName = typeof(PickSoundAsset).FullName!;

            Group top = Project.SourceDb.RootGroup;
            Crate = top.CreateInstance("Crate", MeshName)!;

            Group town = top.CreateGroup("Models")!.CreateGroup("Town")!;
            Barrel = town.CreateInstance("Barrel", MeshName)!;
            Bell = town.CreateInstance("Bell", SoundName)!;
            Bucket = town.CreateInstance("Bucket", MeshName)!;
            Assert.NotNull(top.CreateGroup("Sounds"));
            Assert.NotNull(Crate);
            Assert.NotNull(Barrel);
            Assert.NotNull(Bell);
            Assert.NotNull(Bucket);

            Context.SetProject(Project);
            Context.ProjectEditorSettings = Store;
            Context.OnProjectEditorSettingsSaveRequested = () => Saves++;

            // The mesh has an icon of its own; the sound takes the generic asset's.
            Icons = new EditorIcons(path =>
                (path == "Editor/Icons/Types/PickMeshAsset.svg")
                || (path == "Editor/Icons/Types/Asset.svg"));

            Root = GuiFixtures.NewScene(900.0f, 600.0f);
            Picker = new AssetPickerWindow(
                new AssetPickerServices
                {
                    Context = Context,
                    Icons = Icons,
                    Picture = id => (id == Crate.Id) ? Picture : null,
                },
                MarkupFixtures.LoadMarkup(AssetPickerWindow.MarkupPath));
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal SettingsStore Store { get; } = new SettingsStore();

        internal EditorIcons Icons { get; }

        internal SceneRoot? Root { get; private set; }

        internal AssetPickerWindow Picker { get; }

        internal string MeshName { get; }

        internal string SoundName { get; }

        internal Instance Crate { get; }

        internal Instance Barrel { get; }

        internal Instance Bell { get; }

        internal Instance Bucket { get; }

        internal List<Guid> Chosen { get; } = [];

        internal int Saves { get; private set; }

        /// The crate's thumbnail, once "generated".
        internal Drawable? Picture { get; set; }

        /// A slot of `types` (none given: the mesh, by its short name) holding `current`, opened.
        internal void Open(Guid current, params string[] types)
        {
            AssetPickRequest request = new AssetPickRequest
            {
                Current = current,
                Chosen = Chosen.Add,
            };

            if (types.Length == 0)
            {
                request.Types.Add("PickMeshAsset");
            }

            foreach (string type in types)
            {
                request.Types.Add(type);
            }

            Assert.True(Picker.Open(Root!, request));
            Layout();
        }

        /// Twice: the popup is sized by what it holds, then what it holds is placed in it.
        internal void Layout()
        {
            Root!.UpdateLayout();
            Root.UpdateLayout();
        }

        internal bool Press(KeyCode key) => Root!.EventDispatcher.InjectKeyDown((uint)key);

        /// The cell a row is drawn by, once laid out; null when it is not realised.
        internal AssetCell? Cell(int row)
        {
            Layout();
            ItemRow? holder = Picker.List!.RowForItem(row);
            return holder?.Content as AssetCell;
        }

        /// The GUI the root lives in, closed: every weak reference to the root empties.
        internal void CloseGui()
        {
            Root!.Context.Dispose();
            Root = null;
        }

        /// The list a fixed 400 by 300, so it realises its rows without the sheet.
        internal void SizeList()
        {
            Picker.List!.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(400.0f);
                s.Height = LayoutLength.Px(300.0f);
            });

            Layout();
        }

        public void Dispose()
        {
            // The picker closed while the root is there, the context before the store it borrows.
            Picker.Detach();
            Context.ProjectEditorSettings = null;
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
