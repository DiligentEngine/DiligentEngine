using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Pipeline.Core;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using Label = Diligent.GUI.Label;
using SettingsStore = Diligent.Settings.Settings;
using Thread = System.Threading.Thread;

namespace Diligent.Editor.App.Tests;

/// The asset types of the browser's project. The mesh has a category and no display name; the
/// sound a display name and no category.
[Category("Rendering")]
public class BrowserMesh
{
}

[DisplayName("Browser Sound")]
public class BrowserSound
{
}

/// A builder for BrowserMesh, so the cook service badges a mesh; never run.
public sealed class BrowserMeshBuilder : IAssetBuilder
{
    public Type AssetType => typeof(BrowserMesh);

    public Type ProductType => typeof(BrowserMesh);

    public Result Build(Asset asset, AssetBuildContext context) =>
        Result.Fail(ErrorCode.Unknown);
}

/// The Assets panel over its markup (Data/Editor/Assets.xml) and a scratch project: the group tree
/// and the breadcrumb following where it is; a group's subgroups then its assets, each by name,
/// what it is and its star; entering a group and opening an asset; the search over every group
/// saying where each match is, and the type filter, each with its state when nothing is left and
/// the way back; tiles or a list kept with the project; building again when the database's shape
/// moves; Reveal; a drag of the selection carrying its assets; assets dropped on a group's row or
/// a group in the tree moving into it, one already there or taken there refused, saying why; and,
/// under the editor's sheet, the toolbar keeping its height, the type menu opening below its
/// button, and a list row's kind on its name's baseline, ending where every other row's does; a
/// tile showing its type's glyph until its thumbnail is ready, then the thumbnail. Then the tree's
/// click and Enter navigating, the breadcrumb's tooltip, a guid typed whole, braced or bare
/// selecting its asset, the clear button and the state's verb, the type filter's menu and a type's
/// display name, the toggles' checks, a type's glyph and tint, the cook badges and the cells drawn
/// again when a cook lands, another project's view starting at its top, and the filter's matching
/// itself (AssetFilter). And the verbs, AssetOperations': an asset's menu, a group's and the shown
/// group's with New, each item reaching what it names, opened by a right click on the list or the
/// tree; Delete asking, naming what goes, Cancel keeping it; and a row's or a tree group's name
/// edited in place, a refused name saying why and keeping the edit open; and a drag of the assets
/// dropped by the pointer on a group's row, the tree and a breadcrumb segment.
public class AssetsViewTests
{
    /// Content at the top, its subgroups then its assets; entering a group (as Enter or a double
    /// click, by a row's activation and by Enter on the list) moves the breadcrumb and the tree;
    /// an asset opens; the breadcrumb climbs back; a click on a group in the tree goes there.
    [Fact]
    public void AGroupsSubgroupsThenItsAssetsEnteringAGroupMovesTheBreadcrumbAnAssetOpens()
    {
        using Bed bed = new Bed("scratch_assets_view_browse");
        AssetsView view = bed.View;
        Assert.Same(bed.Top, view.CurrentGroup);
        Assert.Equal("/Models /Sounds Crate", bed.Rows());
        Assert.Equal(1, view.Crumbs!.ItemCount);
        Assert.Equal("Content", view.Crumbs.ItemAt(0)!.Text);

        TreeView tree = view.Tree!;
        Assert.Equal(4, tree.GetItemCount());
        Assert.Equal(0, bed.TreeItem("Content"));
        Assert.Equal(0, tree.SelectedItem);

        // As Enter or a double click.
        view.OpenRow(bed.RowOf("Models"));
        Assert.Same(bed.Models, view.CurrentGroup);
        Assert.Equal("/Town", bed.Rows());
        view.List!.SelectedItem = bed.RowOf("Town");
        Assert.True(view.List.HandleActivate(), "Enter on the list");
        Assert.Same(bed.Town, view.CurrentGroup);
        Assert.Equal("Barrel Bell", bed.Rows());
        Assert.Equal(3, view.Crumbs.ItemCount);
        Assert.Equal("Models", view.Crumbs.ItemAt(1)!.Text);
        Assert.Equal("Town", view.Crumbs.ItemAt(2)!.Text);
        Assert.Equal("Content/Models/Town", view.Crumbs.ItemAt(2)!.Tooltip);
        Assert.Equal(bed.TreeItem("Town"), tree.SelectedItem);

        view.OpenRow(bed.RowOf("Barrel"));
        Assert.Single(bed.Opened);
        Assert.Equal(bed.Barrel.Id, bed.Opened[0]);
        view.List.SelectedItem = bed.RowOf("Bell");
        Assert.True(view.List.HandleActivate());
        Assert.Equal(2, bed.Opened.Count);
        Assert.Equal(bed.Bell.Id, bed.Opened[1]);
        Assert.Same(bed.Town, view.CurrentGroup);

        // The breadcrumb climbs back.
        Assert.True(view.Crumbs.Navigate(0));
        Assert.Same(bed.Top, view.CurrentGroup);
        Assert.Equal(0, tree.SelectedItem);

        // A click on a group in the tree goes there.
        bed.Click(bed.Middle(tree, bed.TreeItem("Sounds")));
        Assert.Same(bed.Sounds, view.CurrentGroup);
        Assert.Equal(2, view.Crumbs.ItemCount);
    }

    /// The search looks in the group shown and every group under it, by name in any case, a match
    /// saying where it is, by its type's display name where it has one, and is kept as the group
    /// changes; a guid's start finds its asset, a whole guid (braced or bare) selects it; nothing
    /// matching says so (naming the group when it is not the top), and its verb or the clear
    /// button clears the search; Reveal ends it.
    [Fact]
    public void ASearchLooksInTheGroupShownAndUnderItNothingMatchingSaysSoAndClears()
    {
        using Bed bed = new Bed("scratch_assets_view_search");
        AssetsView view = bed.View;
        TextField field = bed.Part<TextField>("assets-search")!;
        Button clear = bed.Part<Button>("assets-clear-search")!;
        Assert.False(clear.Visible, "nothing to clear");
        view.SetTiles(false);

        // Searched from a group: in it and under it.
        view.Navigate(bed.Models);
        view.SetSearch("BAR");
        Assert.Equal("Barrel", bed.Rows());
        Assert.Equal("BAR", field.Text);
        Assert.True(clear.Visible);

        AssetCell? cell = bed.Cell(0);
        Assert.NotNull(cell);
        Assert.Equal("BrowserMesh in Content/Models/Town", cell.Kind);

        // The rest from the top.
        view.Navigate(bed.Top);
        view.SetSearch("bell");
        cell = bed.Cell(0);
        Assert.Equal("Bell", bed.Rows());
        Assert.NotNull(cell);
        Assert.Equal("Browser Sound in Content/Models/Town", cell.Kind);

        // A guid's start finds it, and leaves the choosing to the user; a whole one selects it.
        string guid = bed.Crate.Id.ToString();
        view.SetSearch(guid[..8]);
        Assert.Equal("Crate", bed.Rows());
        Assert.Equal(-1, view.List!.SelectedItem);

        view.SetSearch(string.Create(CultureInfo.InvariantCulture, $"{{{guid}}}")
            .ToUpperInvariant());
        Assert.Equal("Crate", bed.Rows());
        Assert.Equal(0, view.List.SelectedItem);

        view.SetSearch(guid.Replace("-", string.Empty, StringComparison.Ordinal));
        Assert.Equal("Crate", bed.Rows());
        Assert.Equal(0, view.List.SelectedItem);

        view.SetSearch("crate4");
        Assert.Equal(0, view.RowCount);
        Assert.True(view.ShowsState);
        Assert.False(view.List.Displayed);
        Assert.Equal("Nothing matches crate4", view.StateTitle);

        Button verb = bed.Part<Button>("assets-state-verb")!;
        Assert.True(verb.Displayed);
        Assert.Equal("Clear the search", verb.Text);
        Assert.True(verb.HandleActivate());
        Assert.Equal(string.Empty, view.SearchText);
        Assert.Equal(string.Empty, field.Text);
        Assert.False(view.ShowsState);
        Assert.True(view.List.Displayed);
        Assert.Equal("/Models /Sounds Crate", bed.Rows());

        // The clear button clears it.
        view.SetSearch("Crate");
        Assert.True(clear.HandleActivate());
        Assert.Equal(string.Empty, view.SearchText);
        Assert.Equal(string.Empty, field.Text);
        Assert.False(clear.Visible);
        Assert.Equal("/Models /Sounds Crate", bed.Rows());

        // Another group chosen keeps the search, looking there and under it.
        view.SetSearch("e");
        Assert.Equal("Crate Barrel Bell", bed.Rows());
        view.Navigate(bed.Models);
        Assert.Equal("e", view.SearchText);
        Assert.Equal("Barrel Bell", bed.Rows());
        view.SetSearch("crate");
        Assert.Equal("Nothing matches crate in Content/Models", view.StateTitle);
        view.Navigate(bed.Top);
        Assert.Equal("Crate", bed.Rows());

        // Reveal shows an asset where it lives, so it ends the search.
        Assert.True(view.Reveal(bed.Barrel.Id));
        Assert.Equal(string.Empty, view.SearchText);
        Assert.Equal(string.Empty, field.Text);
        Assert.Same(bed.Town, view.CurrentGroup);
    }

    /// The type filter keeps one type, by its full name or its short one; groups go while it does,
    /// its button checked and saying which; with none here it says so and shows every type again.
    /// Its menu lists the types the project has by what each is called, the kept one checked. An
    /// empty group says so.
    [Fact]
    public void TheTypeFilterKeepsOneTypeFromTheTypesTheProjectHasAnEmptyGroupSaysSo()
    {
        using Bed bed = new Bed("scratch_assets_view_types");
        AssetsView view = bed.View;
        Button types = bed.Part<Button>("assets-types")!;
        Assert.False(types.HasClass("checked"));
        Assert.Equal("Filter by type", types.Tooltip);

        view.OpenRow(bed.RowOf("Models"));
        view.OpenRow(bed.RowOf("Town"));
        view.SetTypeFilter(bed.SoundName);
        Assert.Equal("Bell", bed.Rows());
        Assert.True(types.HasClass("checked"));
        Assert.Equal("Showing Browser Sound only", types.Tooltip);
        view.Navigate(bed.Top);
        Assert.Equal(0, view.RowCount);
        Assert.Equal("No Browser Sound here", view.StateTitle);

        Button verb = bed.Part<Button>("assets-state-verb")!;
        Assert.True(verb.Displayed);
        Assert.Equal("Show every type", verb.Text);
        Assert.True(verb.HandleActivate());
        Assert.Equal(string.Empty, view.TypeFilter);
        Assert.False(types.HasClass("checked"));
        Assert.Equal("/Models /Sounds Crate", bed.Rows());

        // Its short name.
        view.SetTypeFilter("BrowserMesh");
        Assert.Equal("Crate", bed.Rows());
        view.SetTypeFilter(string.Empty);
        Assert.Equal("/Models /Sounds Crate", bed.Rows());

        view.Navigate(bed.Sounds);
        Assert.Equal("Nothing in Content/Sounds yet", view.StateTitle);

        Label text = bed.Part<Label>("assets-state-text")!;
        Assert.True(text.Displayed);
        Assert.Equal("Create an asset or import files into it.", text.Text);
        Assert.False(verb.Displayed, "nothing to clear");
        view.Navigate(bed.Top);

        // The menu: every type, then each the project has, by what it is called.
        Assert.True(types.HandleActivate());

        Menu? menu = view.TypeMenu;
        Assert.NotNull(menu);
        Assert.Equal("Every type|-|Browser Sound|BrowserMesh", MenuRows.Labels(menu));
        Assert.True(MenuRows.ItemNamed(menu, "Every type")!.Checked);
        Assert.False(MenuRows.ItemNamed(menu, "BrowserMesh")!.Checked);
        Assert.True(MenuRows.ItemNamed(menu, "BrowserMesh")!.HandleActivate());
        Assert.Equal(bed.MeshName, view.TypeFilter);
        Assert.Equal("Crate", bed.Rows());

        Assert.True(types.HandleActivate());
        menu = view.TypeMenu;
        Assert.NotNull(menu);
        Assert.True(MenuRows.ItemNamed(menu, "BrowserMesh")!.Checked);
        Assert.False(MenuRows.ItemNamed(menu, "Every type")!.Checked);
        Assert.True(MenuRows.ItemNamed(menu, "Every type")!.HandleActivate());
        Assert.Equal(string.Empty, view.TypeFilter);
        Assert.Equal("/Models /Sounds Crate", bed.Rows());
    }

    /// Tiles until the project says otherwise; the toggles switch and show which, the choice kept
    /// with the project, a view opened later taking it. A cell shows its type's glyph in its
    /// category's tint (else the generic asset's), a group its folder and what it holds, a tile
    /// its name and what it is as its tooltip, and a favourite its star.
    [Fact]
    public void TilesOrAListKeptWithTheProjectAFavouriteStarred()
    {
        using Bed bed = new Bed("scratch_assets_view_tiles");
        AssetsView view = bed.View;
        Button tiles = bed.Part<Button>("assets-tiles")!;
        Button list = bed.Part<Button>("assets-list")!;
        Assert.True(view.ShowsTiles, "tiles until the project says otherwise");
        Assert.Equal(ItemLayout.Grid, view.List!.LayoutMode);
        Assert.True(tiles.HasClass("checked"));
        Assert.False(list.HasClass("checked"));

        AssetCell? crate = bed.Cell(bed.RowOf("Crate"));
        Assert.NotNull(crate);
        Assert.True(crate.IsTile);
        Assert.Equal("Editor/Icons/Types/BrowserMesh.svg", crate.Glyph);
        Assert.Equal("cat-rendering", crate.GlyphClass);
        Assert.Equal("Crate (BrowserMesh)", crate.Tooltip);

        AssetCell? models = bed.Cell(bed.RowOf("Models"));
        Assert.NotNull(models);
        Assert.True(models.HasClass("group"));
        Assert.Equal("Editor/Icons/folder.svg", models.Glyph);
        Assert.Equal(string.Empty, models.Kind);
        Assert.Equal("Models", models.Tooltip);
        Assert.Equal(string.Empty, bed.Cell(bed.RowOf("Sounds"))!.Kind);

        Assert.True(list.HandleActivate());
        Assert.False(view.ShowsTiles);
        Assert.Equal(ItemLayout.List, view.List.LayoutMode);
        Assert.True(view.List.HasClass("asset-list"));
        Assert.False(view.List.HasClass("asset-tiles"));
        Assert.False(tiles.HasClass("checked"));
        Assert.True(list.HasClass("checked"));

        EditorAssetBrowserSettings? saved = bed.Store.Find<EditorAssetBrowserSettings>();
        Assert.NotNull(saved);
        Assert.False(saved.GridMode);
        Assert.Equal(1, bed.Saves);
        Assert.True(list.HandleActivate());
        Assert.Equal(1, bed.Saves);

        bed.Context.ToggleFavorite(bed.Crate.Id);
        view.Rebuild();
        crate = bed.Cell(bed.RowOf("Crate"));
        Assert.NotNull(crate);
        Assert.False(crate.IsTile);
        Assert.True(crate.ShowsStar);
        Assert.Equal(string.Empty, crate.Tooltip);
        Assert.Equal("BrowserMesh", crate.Kind);
        Assert.False(bed.Cell(bed.RowOf("Models"))!.ShowsStar);

        view.Navigate(bed.Town);
        AssetCell? bell = bed.Cell(bed.RowOf("Bell"));
        Assert.NotNull(bell);
        Assert.Equal("Editor/Icons/Types/Asset.svg", bell.Glyph);
        Assert.Equal(string.Empty, bell.GlyphClass);
        Assert.False(bell.ShowsStar);

        // A view opened later takes the project's choice, and keeps a change back.
        AssetsView again = bed.MakeView();
        Assert.False(again.ShowsTiles);
        Assert.Equal(ItemLayout.List, again.List!.LayoutMode);
        again.SetTiles(true);
        Assert.True(saved.GridMode);
        Assert.Equal(2, bed.Saves);
        again.Detach();
    }

    /// A cell's cook badge: an asset a builder cooks, never cooked, is stale, on a tile and a row;
    /// one no builder cooks has none. A tile marks only what needs a look: a cooked one is a row's
    /// word alone, a failed one marked on both.
    [Fact]
    public void ACellsCookBadgeATileMarkingOnlyStaleOrFailed()
    {
        using Bed bed = new Bed("scratch_assets_view_badges", true, true);
        AssetsView view = bed.View;
        AssetCell? crate = bed.Cell(bed.RowOf("Crate"));
        Assert.NotNull(crate);
        Assert.True(crate.IsTile);
        Assert.Equal("Stale", crate.Badge);
        Assert.Equal("warning", crate.BadgeClass);
        Assert.True(crate.ShowsBadge);

        view.Navigate(bed.Town);
        AssetCell? bell = bed.Cell(bed.RowOf("Bell"));
        Assert.NotNull(bell);
        Assert.Equal(string.Empty, bell.Badge);
        Assert.False(bell.ShowsBadge, "no builder: no badge");

        view.SetTiles(false);
        AssetCell? barrel = bed.Cell(bed.RowOf("Barrel"));
        Assert.NotNull(barrel);
        Assert.False(barrel.IsTile);
        Assert.True(barrel.ShowsBadge);
        Assert.Equal("Stale", barrel.Badge);

        AssetCell tile = new AssetCell(true);
        AssetCell row = new AssetCell(false);
        AssetCell.Shown shown = new AssetCell.Shown
        {
            Glyph = "Editor/Icons/file.svg",
            Name = "Crate",
            Kind = "Mesh",
            Badge = "Cooked",
            BadgeClass = "success",
        };

        tile.Show(shown);
        row.Show(shown);
        Assert.Equal("Cooked", tile.Badge);
        Assert.False(tile.ShowsBadge, "a tile leaves a cooked one unmarked");
        Assert.True(row.ShowsBadge);
        Assert.Equal("success", row.BadgeClass);

        shown.Badge = "Failed";
        shown.BadgeClass = "danger";
        tile.Show(shown);
        Assert.True(tile.ShowsBadge);
        Assert.Equal("danger", tile.BadgeClass);

        shown.Badge = string.Empty;
        shown.BadgeClass = string.Empty;
        row.Show(shown);
        Assert.False(row.ShowsBadge);
        Assert.Equal(string.Empty, row.BadgeClass);
    }

    /// The cells are drawn again when a cook lands (the badges it moved), though the database's
    /// shape did not move: a star given since shows then.
    [Fact]
    public void ItDrawsItsCellsAgainWhenACookLands()
    {
        using Bed bed = new Bed("scratch_assets_view_cook", true);
        AssetsView view = bed.View;
        int crate = bed.RowOf("Crate");
        Assert.False(bed.Cell(crate)!.ShowsStar);

        // Nothing tells the view.
        bed.Context.ToggleFavorite(bed.Crate.Id);
        view.Refresh();
        Assert.False(bed.Cell(crate)!.ShowsStar, "nothing moved: nothing drawn again");

        ulong shape = bed.Project.SourceDb.Revision;
        bed.Cook!.RequestCook(false);

        Stopwatch watch = Stopwatch.StartNew();
        while (((bed.Cook.Revision == 0) || !bed.Cook.IsIdle)
            && (watch.ElapsedMilliseconds < 60000))
        {
            bed.Cook.Update();
            Thread.Sleep(1);
        }

        Assert.Equal(1ul, bed.Cook.Revision);
        Assert.Equal(shape, bed.Project.SourceDb.Revision);
        view.Refresh();
        Assert.True(bed.Cell(crate)!.ShowsStar, "a cook landed: drawn again");
    }

    /// It builds again when the database's shape moves, however it moved (the tree too); Reveal
    /// shows an asset where it lives, the search and the type filter cleared; another project (or
    /// none) starts at its top.
    [Fact]
    public void ItBuildsAgainWhenTheDatabasesShapeMovesRevealShowsAnAssetWhereItLives()
    {
        using Bed bed = new Bed("scratch_assets_view_rebuild");
        AssetsView view = bed.View;

        // As an agent's write would.
        Assert.NotNull(bed.Top.CreateInstance("Anvil", bed.MeshName));
        Assert.NotNull(bed.Top.CreateGroup("Props"));
        view.Refresh();
        Assert.Equal("/Models /Props /Sounds Anvil Crate", bed.Rows());
        Assert.True(bed.TreeItem("Props") >= 0);

        view.SetSearch("Crate");
        view.SetTypeFilter(bed.MeshName);
        Assert.True(view.Reveal(bed.Barrel.Id));
        Assert.Same(bed.Town, view.CurrentGroup);
        Assert.Equal(string.Empty, view.SearchText);
        Assert.Equal(string.Empty, view.TypeFilter);
        Assert.False(bed.Part<Button>("assets-types")!.HasClass("checked"));
        Assert.True(view.List!.SelectedItem >= 0);
        Assert.Equal("Barrel", view.RowName(view.List.SelectedItem));

        List<Instance> chosen = [];
        view.SelectedAssets(chosen);
        Assert.Single(chosen);
        Assert.Same(bed.Barrel, chosen[0]);
        Assert.Equal(bed.TreeItem("Town"), view.Tree!.SelectedItem);
        Assert.False(view.Reveal(new Guid(9, 9, 0, [0, 0, 0, 0, 0, 0, 0, 0])));
        Assert.Same(bed.Town, view.CurrentGroup);

        // No project: it says so; the project again: at its top, the search gone.
        view.SetSearch("Bell");
        bed.Context.SetProject(null);
        view.Refresh();
        Assert.Equal(0, view.RowCount);
        Assert.Null(view.CurrentGroup);
        Assert.Equal("No project is open", view.StateTitle);
        Assert.Equal(0, view.Tree.GetItemCount());
        bed.Context.SetProject(bed.Project);
        view.Refresh();
        Assert.Same(bed.Top, view.CurrentGroup);
        Assert.Equal(string.Empty, view.SearchText);
        Assert.Equal("/Models /Props /Sounds Anvil Crate", bed.Rows());
    }

    /// Files dropped on the editor go into the group the panel shows, else the top (no panel, or
    /// no group shown).
    [Fact]
    public void FilesDroppedGoIntoTheGroupThePanelShowsElseTheTop()
    {
        using Bed bed = new Bed("scratch_assets_view_drop_group");
        AssetsView view = bed.View;
        ContentDatabase sources = bed.Project.SourceDb;
        Assert.Same(bed.Top, ImportWindow.DropGroup(view, sources));
        view.Navigate(bed.Town);
        Assert.Same(bed.Town, ImportWindow.DropGroup(view, sources));
        Assert.Same(bed.Top, ImportWindow.DropGroup(null, sources));
        bed.Context.SetProject(null);
        view.Refresh();
        Assert.Null(view.CurrentGroup);
        Assert.Same(bed.Top, ImportWindow.DropGroup(view, sources));
        bed.Context.SetProject(bed.Project);
    }

    /// Another project's database replaces the one shown (a project opened, or the same one opened
    /// again): the view lets go of the old rows before it asks its list to reset, since the list
    /// reads the rows it keeps selected and the old rows point into a database already gone.
    [Fact]
    public void AnotherProjectsDatabaseShownAfterTheFirstIsGoneWithAGroupSelectedBuildsAnew()
    {
        using Bed bed = new Bed("scratch_assets_view_second");
        AssetsView view = bed.View;
        int models = bed.RowOf("Models");
        Assert.True(models >= 0);
        view.List!.SelectedItem = models;
        Assert.Equal(models, view.List.SelectedItem);

        // The second project inside the bed's folder, which goes with it.
        string secondDir = CorePath.Join(bed.Dir, "Second");
        Assert.True(EditorProject.Create(secondDir, "Second").IsOk);

        EditorProject? second = EditorProject.Open(secondDir);
        Assert.NotNull(second);
        Assert.NotNull(second.SourceDb.RootGroup.CreateGroup("Levels"));

        EditorProject first = bed.Project;
        bed.Context.SetProject(second);

        // The bed's to dispose now; the first project's groups go with it.
        bed.Project = second;
        first.Dispose();
        view.Refresh();
        Assert.True(bed.RowOf("Levels") >= 0);
        Assert.True(bed.RowOf("Models") < 0);
    }

    /// A drag of the selection carries its assets, in their order, labelled by how many; a group's
    /// row carries none.
    [Fact]
    public void ADragOfTheSelectionCarriesItsAssets()
    {
        using Bed bed = new Bed("scratch_assets_view_drag");
        AssetsView view = bed.View;
        view.SetTiles(false);
        view.OpenRow(bed.RowOf("Models"));
        view.OpenRow(bed.RowOf("Town"));
        view.List!.SelectAll();

        EventDispatcher d = bed.Root.EventDispatcher;
        List<AssetDrag> carried = [];

        Float2 press = bed.Middle(view.List, 0);
        _ = d.InjectMouseDown(press, MouseButton.Left);
        _ = d.InjectMouseMove(new Float2(press.X + 12.0f, press.Y + 30.0f));
        _ = d.InjectMouseMove(new Float2(press.X + 40.0f, press.Y + 80.0f));
        Assert.True(d.IsDragging);
        Assert.True(AssetDrag.ReadAll(d.DragPayload!, carried));
        Assert.Equal(2, carried.Count);
        Assert.Equal("Barrel", carried[0].Name);
        Assert.Equal(bed.Barrel.Id, carried[0].Id);
        Assert.Equal(bed.MeshName, carried[0].TypeName);
        Assert.Equal("Bell", carried[1].Name);
        Assert.Equal(bed.Bell.Id, carried[1].Id);
        Assert.Equal("2 assets", d.DragPayload!.Label);
        _ = d.InjectMouseUp(new Float2(press.X + 40.0f, press.Y + 80.0f), MouseButton.Left);

        // At the top, all selected: the groups' rows carry nothing, the asset itself.
        view.Navigate(bed.Top);
        view.List.SelectAll();

        // A while after the first press, so this one at the same place is no double click (which
        // would enter the group under it).
        d.Tick(1.0f);
        press = bed.Middle(view.List, bed.RowOf("Models"));
        _ = d.InjectMouseDown(press, MouseButton.Left);
        _ = d.InjectMouseMove(new Float2(press.X + 12.0f, press.Y + 30.0f));
        _ = d.InjectMouseMove(new Float2(press.X + 40.0f, press.Y + 80.0f));
        Assert.True(d.IsDragging);
        Assert.True(AssetDrag.ReadAll(d.DragPayload!, carried));
        Assert.Single(carried);
        Assert.Equal(bed.Crate.Id, carried[0].Id);
        Assert.Equal("Crate", d.DragPayload!.Label);
        _ = d.InjectMouseUp(new Float2(press.X + 40.0f, press.Y + 80.0f), MouseButton.Left);
    }

    /// The filter finds a name by any part of it, or a guid whole or by its first digits.
    [Fact]
    public void TheFilterFindsANameOrAGuidWholeOrByItsStart()
    {
        using Bed bed = new Bed("scratch_assets_view_filter");
        Instance crate = bed.Crate;
        string guid = crate.Id.ToString();

        Assert.True(AssetFilter.Matches(crate, string.Empty));
        Assert.True(AssetFilter.Matches(crate, "rat"), "a part of Crate, any case");
        Assert.True(AssetFilter.Matches(crate, "CRATE"));
        Assert.False(AssetFilter.Matches(crate, "barrel"));

        // The guid whole, upper case, braced, without dashes, or its first digits.
        Assert.True(AssetFilter.Matches(crate, guid));
        Assert.True(AssetFilter.Matches(crate, guid.ToUpperInvariant()));
        Assert.True(AssetFilter.Matches(crate,
            string.Create(CultureInfo.InvariantCulture, $"{{{guid}}}")));

        string bare = guid.Replace("-", string.Empty, StringComparison.Ordinal);
        Assert.True(AssetFilter.Matches(crate, bare));
        Assert.True(AssetFilter.Matches(crate, guid[..6]));

        // Too short to read as a guid, or a different one.
        Assert.False(AssetFilter.Matches(crate, "zz"));
        Assert.False(AssetFilter.Matches(crate,
            guid[..35] + ((guid[35] == '0') ? "1" : "0")));

        // AsGuid reads a whole guid only.
        Assert.True(AssetFilter.AsGuid(bare, out Guid parsed));
        Assert.Equal(crate.Id, parsed);
        Assert.False(AssetFilter.AsGuid(guid[..6], out _));
        Assert.False(AssetFilter.AsGuid("Crate", out _));
    }

    /// Under the editor's sheet the toolbar keeps its height however full the body (a short panel:
    /// the body wants more room than it has, and a toolbar that shrank was squeezed to its search
    /// box); the type menu opens below its button, not at the window's corner.
    [Fact]
    public void UnderTheEditorsSheetTheToolbarKeepsItsHeightTheTypeMenuOpensBelowItsButton()
    {
        using Bed bed = new Bed("scratch_assets_view_sheet", false, false, true);
        AssetsView view = bed.View;
        bed.StyleAsTheEditor();

        // A short panel: the panel fills its window, so the window is made short, and the toolbar
        // must keep its height over a body that wants more room than there is.
        bed.Root.Size = new Float2(900.0f, 120.0f);
        view.Content!.EditLayoutStyle(s => s.MinHeight = LayoutLength.Px(0.0f));
        bed.Layout();
        Assert.True(view.Content.Size.Y < 130.0f);

        Node? bar = view.Crumbs!.Parent;
        Assert.NotNull(bar);

        // The default density's --bar, its search inside it with room above and below.
        Assert.True(System.Math.Abs(bar.Size.Y - 34.0f) < 0.5f);

        Button types = bed.Part<Button>("assets-types")!;
        Assert.True(types.HandleActivate());
        bed.Layout();

        Menu? menu = view.TypeMenu;
        Assert.NotNull(menu);

        Rect button = types.ScreenBounds;
        Rect at = menu.ScreenBounds;
        Assert.True(at.Y >= button.Y + button.Height - 1.0f, "below the button");
        Assert.True(at.X >= button.X - at.Width);
    }

    /// Under the editor's sheet a list row's kind is on its name's baseline (a smaller text
    /// centred on its own sat higher) and ends where every other row's does: the name takes the
    /// room, the kind hugs its text at the end, and the badge and the star keep their columns on a
    /// row without them. Two rows of names and kinds of different lengths, one starred and badged
    /// and one with neither; the editor's faces loaded, as text with no font measures nothing.
    [Fact]
    public void UnderTheEditorsSheetAListRowsKindIsOnItsNamesBaselineAndEndsWhereOthersDo()
    {
        using Bed bed = new Bed("scratch_assets_view_row_kind", true, true, true);
        AssetsView view = bed.View;

        // A fine device grid: every edge rounds to its pixel on its own, and a whole pixel would
        // hide the third of one between the baselines the row's centring left.
        bed.Root.DisplayScale = 16.0f;
        view.SetTiles(false);

        // One row starred, one not; and always exported, one not.
        bed.Context.ToggleFavorite(bed.Barrel.Id);
        bed.Ops.ToggleAlwaysExport(bed.Barrel.Id);
        view.OpenRow(bed.RowOf("Models"));
        view.OpenRow(bed.RowOf("Town"));
        bed.StyleAsTheEditor(true);

        // The cells the first pass realised.
        bed.Sheet!.Apply(bed.Root);
        bed.Layout();

        AssetCell? barrel = bed.Cell(bed.RowOf("Barrel"));
        AssetCell? bell = bed.Cell(bed.RowOf("Bell"));
        Assert.NotNull(barrel);
        Assert.NotNull(bell);
        Assert.True(barrel.ShowsStar);
        Assert.True(barrel.ShowsBadge);
        Assert.False(bell.ShowsStar);
        Assert.False(bell.ShowsBadge);
        Assert.NotEqual(bell.Kind, barrel.Kind);
        Assert.True(barrel.NameLabel.GetTextLayout().HasFont, "the sheet's faces");
        Assert.True(barrel.KindLabel.GetTextLayout().HasFont);
        Assert.True(barrel.NameLabel.Size.Y > barrel.KindLabel.Size.Y);

        // Every row's Always Export and star in the same columns, each an icon's width.
        for (int i = 0; i < System.Math.Min(barrel.ChildCount, bell.ChildCount); i++)
        {
            Rect a = barrel.GetChildAt(i)!.ScreenBounds;
            Rect b = bell.GetChildAt(i)!.ScreenBounds;
            Assert.True(System.Math.Abs(a.X - b.X) < 0.1f);
            Assert.True(System.Math.Abs(a.Width - b.Width) < 0.1f);
        }

        Assert.True(System.Math.Abs(
            barrel.GetChildAt(barrel.ChildCount - 2)!.Size.X - 14.0f) < 0.1f);
        Assert.True(barrel.ShowsAlwaysExport);
        Assert.False(bell.ShowsAlwaysExport);

        // Lit, a favourite's star is gold (its token defined: an undefined one left it white),
        // and greyed when not.
        GUI.Image StarOf(AssetCell cell) => (GUI.Image)cell.GetChildAt(cell.ChildCount - 1)!;
        Color gold = StarOf(barrel).ImageColor;
        Assert.True(gold.R > gold.B + 0.3f, "yellow: red and green well over blue");
        Assert.True(gold.G > gold.B + 0.2f);
        Assert.True(StarOf(bell).ImageColor.R < gold.R);

        // In the root's own units, which the display scale maps to device pixels.
        float KindRight(AssetCell cell) =>
            cell.KindLabel.ConvertToRootSpace(new Float2(cell.KindLabel.Size.X, 0.0f)).X;

        Assert.True(System.Math.Abs(KindRight(barrel) - KindRight(bell)) < 0.1f,
            "the badge's, the export's and the star's columns kept on the row without them");

        // Each kind as wide as its text, which so ends where the kind does, not where its name
        // did.
        void HugsItsText(AssetCell cell)
        {
            Label kind = cell.KindLabel;
            float room = kind.Size.X - kind.Chrome.TotalHorizontal;
            float text = kind.GetTextLayout().Width;
            Assert.True(System.Math.Abs(room - text) < 0.1f,
                $"the kind '{cell.Kind}' has {room} for {text} of text");
        }

        HugsItsText(barrel);
        HugsItsText(bell);

        // On one baseline: the name's and the kind's text baselines at the same height.
        float BaselineOf(Label label) =>
            label.ConvertToRootSpace(new Float2(0.0f, label.Baseline)).Y;

        Assert.True(
            System.Math.Abs(BaselineOf(barrel.NameLabel) - BaselineOf(barrel.KindLabel)) < 0.1f);
    }

    /// At a UI scale a row's menu opens at the point asked for, not at that point scaled again:
    /// the point is a pointer's, in world space (device pixels), and a menu opens in the root's.
    [Fact]
    public void AtAUIScaleARowsMenuOpensAtThePointAskedNotAtThatPointScaledAgain()
    {
        using Bed bed = new Bed("scratch_assets_view_menu_scale");

        // World space is device pixels, the root's units times 1.25.
        bed.Root.DisplayScale = 1.25f;
        bed.Layout();

        // Where ShowMenuFor opens it.
        Float2 at = bed.View.List!.ConvertToWorldSpace(new Float2(4.0f, 4.0f));
        Menu? menu = bed.MenuFor(bed.RowOf("Crate"));
        Assert.NotNull(menu);

        Rect bounds = menu.ScreenBounds;
        Assert.True(System.Math.Abs(bounds.X - at.X) < 0.5f);
        Assert.True(System.Math.Abs(bounds.Y - at.Y) < 0.5f);
    }

    /// An asset's menu: what acts on it, then what acts on the selection holding it (else on it
    /// alone), each item reaching what it names (the copies on the clipboard, the guid hyphened;
    /// the star and the export flag shown after); a group's row's; the shown group's, with New
    /// from the creators by category into it, New Group (made, shown, in the tree, a folder) and
    /// Import... (files asked for into it), Content's cooking all and neither renamed, flagged nor
    /// deleted. A right click on a row, on the list's empty room or on the tree opens them.
    [Fact]
    public void AnAssetsMenuAGroupsAndTheShownGroupsWithNewEachItemReachingWhatItNames()
    {
        using Bed bed = new Bed("scratch_assets_view_menus");
        AssetsView view = bed.View;
        ListView list = view.List!;
        int crate = bed.RowOf("Crate");
        list.SelectedItem = crate;

        Menu? menu = bed.MenuFor(crate);
        Assert.NotNull(menu);
        Assert.Equal(
            "Open|-|Rename|Duplicate|-|Copy GUID|Copy Path|Pin as Favourite|Always Export|-"
            + "|Cook|Rebuild|-|Delete...", MenuRows.Labels(menu));
        Assert.Equal("F2", MenuRows.ItemNamed(menu, "Rename")!.Shortcut);
        Assert.Equal("Del", MenuRows.ItemNamed(menu, "Delete...")!.Shortcut);

        MenuItem always = MenuRows.ItemNamed(menu, "Always Export")!;
        Assert.True(always.Checkable);
        Assert.False(always.Checked);
        Assert.True(MenuRows.ItemNamed(menu, "Open")!.HandleActivate());
        Assert.Single(bed.Opened);
        Assert.Equal(bed.Crate.Id, bed.Opened[0]);

        bed.Choose(crate, "Copy GUID");
        Assert.Equal(bed.Crate.Id.ToString("D", CultureInfo.InvariantCulture),
            bed.Clipboard.Held);
        Assert.Equal("Copied GUID", bed.LastSaid);
        bed.Choose(crate, "Copy Path");
        Assert.Equal("Crate", bed.Clipboard.Held);
        Assert.Equal("Copied path", bed.LastSaid);
        bed.Choose(crate, "Pin as Favourite");
        Assert.True(bed.Context.IsFavorite(bed.Crate.Id));
        Assert.True(bed.Cell(crate)!.ShowsStar, "its star at once");
        bed.Choose(crate, "Always Export");
        Assert.True(bed.Project.ExportRoots.HasInstance(bed.Crate.Id));
        Assert.Equal("Crate is always exported.", bed.LastSaid);

        menu = bed.MenuFor(crate);
        Assert.NotNull(menu);
        Assert.NotNull(MenuRows.ItemNamed(menu, "Unpin Favourite"));
        Assert.True(MenuRows.ItemNamed(menu, "Always Export")!.Checked);
        menu.Close();

        bed.Choose(crate, "Duplicate");
        Assert.Equal("The duplicate failed (see the Console).", bed.LastSaid);
        bed.Choose(crate, "Delete...");

        MessageBox? confirm = view.OpenConfirm;
        Assert.NotNull(confirm);
        Assert.StartsWith("Delete Crate?", confirm.Message, StringComparison.Ordinal);

        // Cancel.
        Assert.True(confirm.ButtonAt(0)!.HandleActivate());
        Assert.NotNull(bed.Project.SourceDb.GetInstance(bed.Crate.Id));

        // The selection holding the row, else the row alone.
        view.Navigate(bed.Town);
        list.SelectAll();
        menu = bed.MenuFor(bed.RowOf("Barrel"));
        Assert.NotNull(menu);
        Assert.Equal(
            "Open|-|Rename|Duplicate|-|Copy GUID|Copy Path|Pin as Favourite|Always Export|-"
            + "|Cook 2 Assets|Rebuild 2 Assets|-|Delete 2 Assets...", MenuRows.Labels(menu));
        Assert.True(MenuRows.ItemNamed(menu, "Delete 2 Assets...")!.HandleActivate());
        confirm = view.OpenConfirm;
        Assert.NotNull(confirm);
        Assert.Equal("Delete 2 Assets", confirm.Title);
        Assert.Equal(
            "Delete Barrel and Bell? Their source files and cooked products go, and their open "
            + "pages close.", confirm.Message);
        Assert.True(confirm.ButtonAt(0)!.HandleActivate());

        list.SelectedItem = bed.RowOf("Bell");
        menu = bed.MenuFor(bed.RowOf("Barrel"));
        Assert.NotNull(menu);
        Assert.NotNull(MenuRows.ItemNamed(menu, "Cook"));
        Assert.NotNull(MenuRows.ItemNamed(menu, "Delete..."));
        menu.Close();

        // A group's row.
        view.Navigate(bed.Top);
        int models = bed.RowOf("Models");
        menu = bed.MenuFor(models);
        Assert.NotNull(menu);
        Assert.Equal(
            "Open|-|Rename|Always Export Its Contents|-|Cook Group|Rebuild Group|-"
            + "|Delete Group...", MenuRows.Labels(menu));
        Assert.Equal("F2", MenuRows.ItemNamed(menu, "Rename")!.Shortcut);
        Assert.False(MenuRows.ItemNamed(menu, "Always Export Its Contents")!.Checked);
        menu.Close();

        bed.Choose(models, "Always Export Its Contents");
        Assert.True(bed.Project.ExportRoots.HasGroup("Models"));
        Assert.Equal("Everything in Models is always exported.", bed.LastSaid);
        menu = bed.MenuFor(models);
        Assert.NotNull(menu);
        Assert.True(MenuRows.ItemNamed(menu, "Always Export Its Contents")!.Checked);
        menu.Close();

        bed.Choose(models, "Delete Group...");
        confirm = view.OpenConfirm;
        Assert.NotNull(confirm);
        Assert.Equal("Delete Group", confirm.Title);
        Assert.True(confirm.ButtonAt(0)!.HandleActivate());
        bed.Choose(models, "Open");
        Assert.Same(bed.Models, view.CurrentGroup);

        // The group shown: Content's makes new things and cooks all.
        view.Navigate(bed.Top);
        menu = bed.MenuFor(-1);
        Assert.NotNull(menu);
        Assert.Equal("New>|New Group...|Import...|-|Cook All|Rebuild All",
            MenuRows.Labels(menu));

        Menu? create = MenuRows.SubMenuNamed(menu, "New");
        Assert.NotNull(create);
        Assert.Equal("Material|-|Primitives>", MenuRows.Labels(create));

        Menu? primitives = MenuRows.SubMenuNamed(create, "Primitives");
        Assert.NotNull(primitives);
        Assert.Equal("Cube", MenuRows.Labels(primitives));
        Assert.True(MenuRows.ItemNamed(create, "Material")!.HandleActivate());
        Assert.Single(bed.Created);
        Assert.Equal("Material", bed.Created[0]);
        Assert.Same(bed.Top, bed.CreatedIn[0]);

        // Another's, into it.
        view.Navigate(bed.Town);
        menu = bed.MenuFor(-1);
        Assert.NotNull(menu);
        Assert.Equal(
            "New>|New Group...|Import...|-|Rename|Always Export Its Contents|-|Cook Group"
            + "|Rebuild Group|-|Delete Group...", MenuRows.Labels(menu));
        Assert.True(MenuRows.ItemNamed(
            MenuRows.SubMenuNamed(MenuRows.SubMenuNamed(menu, "New")!, "Primitives")!,
            "Cube")!.HandleActivate());
        Assert.Equal(2, bed.Created.Count);
        Assert.Equal("Cube", bed.Created[1]);
        Assert.Same(bed.Town, bed.CreatedIn[1]);

        bed.Choose(-1, "Import...");
        Assert.Single(bed.ImportInto);
        Assert.Same(bed.Town, bed.ImportInto[0]);

        bed.Choose(-1, "New Group...");
        Group? made = view.CurrentGroup;
        Assert.NotNull(made);
        Assert.Equal("Group", made.Name);
        Assert.Same(bed.Town, made.Parent);
        Assert.True(bed.TreeItem("Group") >= 0, "in the tree");
        Assert.Equal(bed.TreeItem("Group"), view.Tree!.SelectedItem);
        Assert.True(bed.Project.SourceDb.Mount.Exists("Models/Town/Group"));

        // A right click: on a row its menu, on the list's empty room and on the tree the shown
        // group's.
        view.Navigate(bed.Top);

        // The menus and questions closed, out of the tree.
        bed.Root.MutationQueue!.Drain();
        bed.Layout();
        bed.RightClick(bed.Middle(list, bed.RowOf("Crate")));
        menu = view.OpenMenu;
        Assert.NotNull(menu);
        Assert.NotNull(MenuRows.ItemNamed(menu, "Duplicate"));
        menu.Close();
        bed.Root.MutationQueue.Drain();
        bed.Layout();

        Float2 room = list.ConvertToWorldSpace(
            new Float2(list.Size.X - 8.0f, list.Size.Y - 8.0f));
        Assert.True(list.ItemAt(room) < 0, "no row there");
        bed.RightClick(room);
        menu = view.OpenMenu;
        Assert.NotNull(menu);
        Assert.Equal("New>|New Group...|Import...|-|Cook All|Rebuild All",
            MenuRows.Labels(menu));
        menu.Close();
        bed.Root.MutationQueue.Drain();

        // Content, the group shown.
        bed.RightClick(bed.Middle(view.Tree, 0));
        menu = view.OpenMenu;
        Assert.NotNull(menu);
        Assert.NotNull(MenuRows.ItemNamed(menu, "New Group..."));
        menu.Close();
    }

    /// With a name to ask with, New Group... and New > (an asset) ask for the name first: a
    /// group's refused when one of that name is there, an asset's as Create Asset refuses it; the
    /// name given is what is made.
    [Fact]
    public void NewGroupAndNewAssetAskForTheNameFirstTheNameGivenIsWhatIsMade()
    {
        using Bed bed = new Bed("scratch_assets_view_names", false, false, false, true);
        AssetsView view = bed.View;
        bed.Choose(-1, "New Group...");
        Assert.Single(bed.Asked);

        NameRequest group = bed.Asked[0];
        Assert.Equal("New Group in Content", group.Title);
        Assert.Equal("Create", group.Accept);
        Assert.Equal("Group", group.Suggested);
        Assert.NotEqual(string.Empty, Refused(group, "Models"));
        Assert.Equal(string.Empty, Refused(group, "Props"));
        Assert.Equal(string.Empty, Refused(group, "Crate"));
        group.Accepted!("Props");

        Group? made = view.CurrentGroup;
        Assert.NotNull(made);
        Assert.Equal("Props", made.Name);
        Assert.Same(bed.Top, made.Parent);

        view.Navigate(bed.Top);
        bed.Root.MutationQueue!.Drain();
        bed.Layout();

        Menu? menu = bed.MenuFor(-1);
        Assert.NotNull(menu);
        Assert.True(MenuRows.ItemNamed(MenuRows.SubMenuNamed(menu, "New")!, "Material")!
            .HandleActivate());
        Assert.Empty(bed.Created);
        Assert.Equal(2, bed.Asked.Count);

        NameRequest asset = bed.Asked[1];
        Assert.Equal("New Material in Content", asset.Title);
        Assert.Equal("Material", asset.Suggested);
        Assert.Equal("Crate is already in Content.", Refused(asset, "Crate"));
        asset.Accepted!("Lamp");
        Assert.Single(bed.Created);
        Assert.Equal("Material", bed.Created[0]);
        Assert.Same(bed.Top, bed.CreatedIn[0]);
        Assert.Equal("Lamp", bed.CreatedNames[0]);
    }

    /// Delete asks first, naming what goes and what follows: on the list the selected assets,
    /// else the selected group's row (what it holds counted); on the tree the group shown, Content
    /// never. Cancel keeps them; Delete deletes, what showed a deleted group moving to its parent.
    [Fact]
    public void DeleteAsksNamingWhatGoesCancelKeepsThemDeleteDeletes()
    {
        using Bed bed = new Bed("scratch_assets_view_delete");
        AssetsView view = bed.View;
        ListView list = view.List!;
        list.SelectedItem = bed.RowOf("Crate");
        Assert.True(list.FocusElement());
        _ = bed.Press(KeyCode.Delete);

        MessageBox? confirm = view.OpenConfirm;
        Assert.NotNull(confirm);
        Assert.Equal("Delete Asset", confirm.Title);
        Assert.Equal(
            "Delete Crate? Its source file and cooked product go, and its open pages close.",
            confirm.Message);
        Assert.Equal(2, confirm.ButtonCount);
        Assert.Equal("Cancel", confirm.ButtonAt(0)!.Text);
        Assert.Equal("Delete", confirm.ButtonAt(1)!.Text);
        Assert.Equal(DialogRole.Destructive, confirm.GetButtonRole(1));

        // Cancel.
        Assert.True(confirm.ButtonAt(0)!.HandleActivate());
        Assert.Null(view.OpenConfirm);

        Guid crate = bed.Crate.Id;
        Assert.NotNull(bed.Project.SourceDb.GetInstance(crate));
        Assert.True(list.FocusElement());
        _ = bed.Press(KeyCode.Delete);
        confirm = view.OpenConfirm;
        Assert.NotNull(confirm);

        // Delete.
        Assert.True(confirm.ButtonAt(1)!.HandleActivate());
        Assert.Null(bed.Project.SourceDb.GetInstance(crate));
        view.Refresh();
        Assert.Equal("/Models /Sounds", bed.Rows());

        // A group's row, what it holds all the way down counted.
        view.Navigate(bed.Town);
        list.SelectedItem = bed.RowOf("Bell");
        Assert.True(list.FocusElement());
        _ = bed.Press(KeyCode.Delete);
        confirm = view.OpenConfirm;
        Assert.NotNull(confirm);
        Assert.True(confirm.ButtonAt(1)!.HandleActivate());

        view.Navigate(bed.Top);
        list.SelectedItem = bed.RowOf("Models");
        Assert.True(list.FocusElement());
        _ = bed.Press(KeyCode.Delete);
        confirm = view.OpenConfirm;
        Assert.NotNull(confirm);
        Assert.Equal("Delete Group", confirm.Title);
        Assert.Equal(
            "Delete the group Models and the asset in it? Its source file and cooked product "
            + "go, and its open page closes.", confirm.Message);
        Assert.True(confirm.ButtonAt(0)!.HandleActivate());

        Assert.NotNull(bed.Town.CreateInstance("Keg", bed.MeshName));
        view.Refresh();
        list.SelectedItem = bed.RowOf("Models");
        Assert.True(list.FocusElement());
        _ = bed.Press(KeyCode.Delete);
        confirm = view.OpenConfirm;
        Assert.NotNull(confirm);
        Assert.Equal(
            "Delete the group Models and the 2 assets in it? Their source files and cooked "
            + "products go, and their open pages close.", confirm.Message);

        Guid barrel = bed.Barrel.Id;

        // Shown inside it: moved out before it goes.
        view.Navigate(bed.Town);
        Assert.True(confirm.ButtonAt(1)!.HandleActivate());
        Assert.Null(bed.Top.GetGroup("Models"));
        Assert.Null(bed.Project.SourceDb.GetInstance(barrel));
        Assert.Same(bed.Top, view.CurrentGroup);
        view.Refresh();
        Assert.Equal("/Sounds", bed.Rows());
        Assert.True(bed.TreeItem("Models") < 0);

        // The tree: the group shown, an empty one said so; Content never.
        Assert.True(view.Tree!.FocusElement());
        _ = bed.Press(KeyCode.Delete);
        Assert.Null(view.OpenConfirm);

        view.Navigate(bed.Sounds);
        Assert.True(view.Tree.FocusElement());
        _ = bed.Press(KeyCode.Delete);
        confirm = view.OpenConfirm;
        Assert.NotNull(confirm);
        Assert.Equal("Delete the empty group Sounds?", confirm.Message);
        Assert.True(confirm.ButtonAt(1)!.HandleActivate());
        Assert.Null(bed.Top.GetGroup("Sounds"));
        Assert.Same(bed.Top, view.CurrentGroup);
    }

    /// A row's name edited in place renames its asset or its group, a tree node's its group,
    /// through the models; a refused name says why and keeps the edit open, as F2's edit shows;
    /// the menu's Rename edits once the menu has closed, a shown group's in the tree; Content's
    /// node is not edited, nor the rows or the tree of a database moved since, until they are
    /// built again.
    [Fact]
    public void ARowsNameAndATreeGroupsEditedInPlaceRenameThemARefusedNameSayingWhyAndKept()
    {
        using Bed bed = new Bed("scratch_assets_view_rename");
        AssetsView view = bed.View;
        IModel rows = view.List!.Model!;
        int crate = bed.RowOf("Crate");
        Assert.True(rows.IsEditable(rows.Index(crate)));
        Assert.True(rows.SetData(rows.Index(crate), new Variant("Box")));
        Assert.Equal("Box", bed.Crate.Name);
        Assert.False(rows.IsEditable(rows.Index(crate)), "the database moved");
        view.Refresh();

        int boxRow = bed.RowOf("Box");
        Assert.True(rows.IsEditable(rows.Index(boxRow)));
        Assert.False(rows.SetData(rows.Index(boxRow), new Variant("a:b")));
        Assert.Equal("A name cannot hold :.", bed.LastSaid);
        Assert.Equal("Box", bed.Crate.Name);

        // A group's row.
        Assert.True(rows.SetData(rows.Index(bed.RowOf("Models")), new Variant("Props")));
        Assert.Equal("Props", bed.Models.Name);
        view.Refresh();
        Assert.False(rows.SetData(rows.Index(bed.RowOf("Props")), new Variant("Sounds")));
        Assert.Equal("Sounds is already there.", bed.LastSaid);

        // The tree's nodes.
        TreeView tree = view.Tree!;
        IModel groups = tree.Model!;
        Assert.False(groups.IsEditable(tree.GetItemIndex(0)), "Content");

        int town = bed.TreeItem("Town");
        Assert.True(town >= 0);
        Assert.True(groups.IsEditable(tree.GetItemIndex(town)));
        Assert.True(groups.SetData(tree.GetItemIndex(town), new Variant("Village")));
        Assert.Equal("Village", bed.Town.Name);
        Assert.False(groups.IsEditable(tree.GetItemIndex(town)));
        view.Refresh();

        int village = bed.TreeItem("Village");
        Assert.True(village >= 0);
        Assert.False(groups.SetData(tree.GetItemIndex(village), new Variant("a*b")));
        Assert.Equal("A name cannot hold *.", bed.LastSaid);
        Assert.Equal("Village", bed.Town.Name);

        // F2 on the list: a refused name keeps the edit open, marked.
        view.SetTiles(false);
        bed.Layout();

        ListView list = view.List!;
        list.SelectedItem = bed.RowOf("Box");
        Assert.True(list.FocusElement());
        _ = bed.Press(KeyCode.F2);
        Assert.True(list.IsEditing);
        Assert.Equal("Box", list.Editor!.Text);
        list.Editor.Text = "a/b";
        Assert.False(list.EndEdit(true));
        Assert.True(list.IsEditing);
        Assert.True(list.Editor.HasClass("invalid"), "kept open, marked");
        Assert.Equal("A name cannot hold /.", bed.LastSaid);
        list.Editor.Text = "Anvil";
        Assert.True(list.EndEdit(true));
        Assert.False(list.IsEditing);
        Assert.Equal("Anvil", bed.Crate.Name);
        view.Refresh();

        // F2 on the tree.
        tree.SelectedItem = bed.TreeItem("Village");
        Assert.True(tree.FocusElement());
        _ = bed.Press(KeyCode.F2);
        Assert.True(tree.IsEditing);
        tree.Editor!.Text = "Hamlet";
        Assert.True(tree.EndEdit(true));
        Assert.Equal("Hamlet", bed.Town.Name);
        view.Refresh();

        // The menu's Rename, once the menu has closed (its close gives the list the focus back).
        bed.Layout();
        bed.Choose(bed.RowOf("Anvil"), "Rename");
        Assert.False(list.IsEditing, "not while the menu closes");
        bed.Root.MutationQueue!.Drain();
        Assert.True(list.IsEditing);
        Assert.Equal("Anvil", list.Editor!.Text);
        Assert.True(list.EndEdit(false));
        Assert.Equal("Anvil", bed.Crate.Name);

        // The shown group's, in the tree.
        view.Navigate(bed.Town);
        bed.Choose(-1, "Rename");
        Assert.False(tree.IsEditing);
        bed.Root.MutationQueue.Drain();
        Assert.True(tree.IsEditing);
        Assert.Equal("Hamlet", tree.Editor!.Text);
        Assert.True(tree.EndEdit(false));
    }

    /// Assets dropped on a group's row or a group in the tree move into it, the drop saying "Move
    /// into ..."; between rows is no move; one already there, or whose name is taken there, is
    /// refused, saying why.
    [Fact]
    public void AssetsDroppedOnAGroupsRowOrInTheTreeMoveIntoItOneAlreadyThereIsRefused()
    {
        using Bed bed = new Bed("scratch_assets_view_drop_model");
        AssetsView view = bed.View;
        IModel rows = view.List!.Model!;

        DragPayload crate = new DragPayload();
        AssetDrag.Payload(bed.Crate.Id, bed.MeshName, "Crate", crate);

        // Onto the Models row: moved.
        StringBuilder why = new StringBuilder();
        ModelDrop drop = new ModelDrop
        {
            Payload = crate,
            Index = rows.Index(bed.RowOf("Models")),
            Place = DropPlace.On,
        };

        Assert.Equal(DropEffect.Move, rows.CanDrop(drop, why));
        Assert.Equal("Move into Models", why.ToString());

        // Between rows: not a move.
        drop.Place = DropPlace.After;
        _ = why.Clear();
        Assert.Equal(DropEffect.None, rows.CanDrop(drop, why));
        Assert.Equal(string.Empty, why.ToString());

        drop.Index = rows.Index(bed.RowOf("Crate"));
        drop.Place = DropPlace.On;
        Assert.Equal(DropEffect.None, rows.CanDrop(drop, why));
        drop.Index = rows.Index(bed.RowOf("Models"));
        Assert.True(rows.Drop(drop));
        Assert.Same(bed.Models, bed.Crate.OwningGroup);
        Assert.Equal("Models/Crate", bed.Crate.GetPath());
        view.Refresh();

        // Into Town through the tree; then back where it is: refused.
        TreeView tree = view.Tree!;
        IModel groups = tree.Model!;
        Assert.True(bed.TreeItem("Town") >= 0);
        Assert.True(bed.TreeItem("Models") >= 0);

        ModelDrop onto = new ModelDrop
        {
            Payload = crate,
            Index = tree.GetItemIndex(bed.TreeItem("Town")),
            Place = DropPlace.On,
        };

        _ = why.Clear();
        Assert.Equal(DropEffect.Move, groups.CanDrop(onto, why));
        Assert.Equal("Move into Town", why.ToString());
        Assert.True(groups.Drop(onto));
        Assert.Same(bed.Town, bed.Crate.OwningGroup);
        view.Refresh();

        onto.Index = tree.GetItemIndex(bed.TreeItem("Town"));
        _ = why.Clear();
        Assert.Equal(DropEffect.None, groups.CanDrop(onto, why));
        Assert.Equal("Already in Models/Town", why.ToString());
        Assert.False(groups.Drop(onto));

        // Text, which TreeModel's own drop would make a node of: the tree is the database's.
        DragPayload text = new DragPayload
        {
            Type = "text",
            Label = "Loose",
        };

        onto.Payload = text;
        _ = why.Clear();
        Assert.Equal(DropEffect.None, groups.CanDrop(onto, why));
        Assert.False(groups.Drop(onto));
        Assert.Equal(4, tree.GetItemCount());

        // A name taken where it would go: refused, saying so.
        Assert.NotNull(bed.Models.CreateInstance("Barrel", bed.MeshName));
        view.Refresh();

        DragPayload barrel = new DragPayload();
        AssetDrag.Payload(bed.Barrel.Id, bed.MeshName, "Barrel", barrel);
        onto.Payload = barrel;
        onto.Index = tree.GetItemIndex(bed.TreeItem("Models"));
        _ = why.Clear();
        Assert.Equal(DropEffect.None, groups.CanDrop(onto, why));
        Assert.Equal("Barrel is already in Models", why.ToString());
        Assert.False(groups.Drop(onto));
        Assert.Same(bed.Town, bed.Barrel.OwningGroup);
    }

    /// The pointer's drag of the browser's assets, over a group's row, a group in the tree or a
    /// breadcrumb segment, says "Move into ..." and moves them there when let go; over the group
    /// they are in it says so and moves nothing; the current segment takes none.
    [Fact]
    public void APointersDragOfAssetsOntoAGroupsRowTheTreeOrABreadcrumbSegmentMovesThem()
    {
        using Bed bed = new Bed("scratch_assets_view_drag_move");
        AssetsView view = bed.View;
        view.SetTiles(false);

        // Onto the Models row.
        Assert.Equal(DropEffect.Move, bed.DragRowTo(bed.RowOf("Crate"),
            bed.Middle(view.List!, bed.RowOf("Models")), out string reason));
        Assert.Equal("Move into Models", reason);
        Assert.Same(bed.Models, bed.Crate.OwningGroup);
        view.Refresh();

        // Onto Town in the tree.
        view.Navigate(bed.Models);
        Assert.Equal("/Town Crate", bed.Rows());
        Assert.Equal(DropEffect.Move, bed.DragRowTo(bed.RowOf("Crate"),
            bed.Middle(view.Tree!, bed.TreeItem("Town")), out reason));
        Assert.Equal("Move into Town", reason);
        Assert.Same(bed.Town, bed.Crate.OwningGroup);
        view.Refresh();

        // Onto the group it is in: refused, saying so.
        view.Navigate(bed.Town);
        Assert.Equal("Barrel Bell Crate", bed.Rows());
        Assert.Equal(DropEffect.None, bed.DragRowTo(bed.RowOf("Crate"),
            bed.Middle(view.Tree!, bed.TreeItem("Town")), out reason));
        Assert.Equal("Already in Models/Town", reason);
        Assert.Same(bed.Town, bed.Crate.OwningGroup);

        // Onto Content's breadcrumb segment: up to the top. The current segment takes none.
        Assert.Equal(3, view.Crumbs!.ItemCount);

        // A segment sized as the editor's sheet would (no sheet, so no font, is loaded here); the
        // bar makes its segments again as the view moves, so each is sized as it is used.
        Node Segment(int index)
        {
            Node segment = view.Crumbs!.SegmentAt(index)!;
            segment.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(80.0f);
                s.Height = LayoutLength.Px(20.0f);
            });

            return segment;
        }

        Assert.NotEqual(DropEffect.None, bed.DragRowTo(bed.RowOf("Crate"),
            bed.MiddleOf(Segment(0)), out reason));
        Assert.Same(bed.Top, bed.Crate.OwningGroup);
        view.Refresh();
        Assert.Equal("Barrel Bell", bed.Rows());
        Assert.Equal(DropEffect.None, bed.DragRowTo(bed.RowOf("Bell"),
            bed.MiddleOf(Segment(2)), out reason));
        Assert.Same(bed.Town, bed.Bell.OwningGroup);
    }

    /// A tile shows its type's glyph until its thumbnail is ready, then the thumbnail in its
    /// place: drawn again when the context says one is ready (as the thumbnail service tells it),
    /// not before. One with none keeps its glyph, a list row always does, and a tile whose
    /// thumbnail goes shows its glyph again. The view hears the context while it lives.
    [Fact]
    public void ATileShowsItsTypesGlyphUntilItsThumbnailIsReadyThenTheThumbnail()
    {
        using Bed bed = new Bed("scratch_assets_view_thumbnails");
        AssetsView view = bed.View;
        Assert.True(view.ShowsTiles);
        Assert.Equal(1, bed.Context.ThumbnailListenerCount);

        AssetCell? crate = bed.Cell(bed.RowOf("Crate"));
        Assert.NotNull(crate);
        Assert.False(crate.ShowsPicture);
        Assert.True(crate.ShowsGlyph, "none yet: its glyph");

        bed.Picture = SvgDrawable.FromText(
            "<svg xmlns='http://www.w3.org/2000/svg' width='8' height='8'>"
            + "<rect width='8' height='8'/></svg>");
        Assert.NotNull(bed.Picture);
        bed.Pictured = bed.Crate.Id;
        crate = bed.Cell(bed.RowOf("Crate"));
        Assert.NotNull(crate);
        Assert.False(crate.ShowsPicture, "nothing told the view: nothing drawn again");

        // As the thumbnail service tells it.
        bed.Context.NotifyThumbnailReady(bed.Crate.Id);
        crate = bed.Cell(bed.RowOf("Crate"));
        Assert.NotNull(crate);
        Assert.True(crate.ShowsPicture);
        Assert.False(crate.ShowsGlyph);
        Assert.False(bed.Cell(bed.RowOf("Models"))!.ShowsPicture, "a group: its folder");

        view.Navigate(bed.Town);
        AssetCell? bell = bed.Cell(bed.RowOf("Bell"));
        Assert.NotNull(bell);
        Assert.False(bell.ShowsPicture);
        Assert.True(bell.ShowsGlyph, "no thumbnail: its glyph stays");

        // A list row shows the thumbnail small, in its icon's place.
        view.Navigate(bed.Top);
        view.SetTiles(false);
        crate = bed.Cell(bed.RowOf("Crate"));
        Assert.NotNull(crate);
        Assert.False(crate.IsTile);
        Assert.True(crate.ShowsPicture);

        // A tile whose thumbnail goes shows its glyph again.
        AssetCell tile = new AssetCell(true);
        AssetCell.Shown shown = new AssetCell.Shown
        {
            Glyph = "Editor/Icons/file.svg",
            Name = "Crate",
            Picture = bed.Picture,
        };

        tile.Show(shown);
        Assert.True(tile.ShowsPicture);
        Assert.False(tile.ShowsGlyph);
        shown.Picture = null;
        tile.Show(shown);
        Assert.False(tile.ShowsPicture);
        Assert.True(tile.ShowsGlyph);

        // Another view hears too, and stops when it goes.
        AssetsView again = bed.MakeView();
        Assert.Equal(2, bed.Context.ThumbnailListenerCount);
        again.Detach();
        Assert.Equal(1, bed.Context.ThumbnailListenerCount);

        // Nothing of it left to call into.
        bed.Context.NotifyThumbnailReady(bed.Crate.Id);
    }

    /// A right click on a group in the tree opens its menu; a browser with no verbs opens none
    /// (once a crash).
    [Fact]
    public void ARightClickOnATreeGroupOpensItsMenuABrowserWithNoVerbsOpensNone()
    {
        using Bed bed = new Bed("scratch_assets_view_tree_menu");
        AssetsView view = bed.View;
        bed.RightClick(bed.Middle(view.Tree!, bed.TreeItem("Town")));

        Menu? menu = view.OpenMenu;
        Assert.NotNull(menu);
        Assert.Same(bed.Town, view.CurrentGroup);
        Assert.NotNull(MenuRows.ItemNamed(menu, "Delete Group..."));
        menu.Close();
        bed.Root.MutationQueue!.Drain();

        // The same browser with no verbs: no menu, and no crash.
        AssetsView plain = new AssetsView(
            new AssetsViewServices
            {
                Context = bed.Context,
                Icons = bed.Icons,
            },
            MarkupFixtures.LoadMarkup(AssetsView.MarkupPath));

        bed.Root.RemoveChild(view.Content!);
        plain.Content!.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(900.0f);
            s.Height = LayoutLength.Px(600.0f);
        });

        plain.Content.GetChildAt(0)!.EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Row;
            s.Height = LayoutLength.Px(30.0f);
        });

        plain.Tree!.Parent!.EditLayoutStyle(s => s.Direction = FlexDirection.Row);
        plain.Tree.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(200.0f);
            s.Height = LayoutLength.Px(300.0f);
        });

        bed.Root.AddChild(plain.Content);
        plain.Rebuild();
        bed.RightClick(bed.Middle(plain.Tree, 0));
        Assert.Null(plain.OpenMenu);

        // Before the plain view goes.
        bed.Root.RemoveChild(plain.Content);
        plain.Detach();
        bed.Root.AddChild(view.Content!);
    }

    /// The project's code is browsed as Content is: Code before Content and Plugins after it, once
    /// the folder is there; the tree holds the code folders, the top ones open and the rest as the
    /// user leaves them. A folder chosen shows its folders then its files, the breadcrumb following;
    /// a folder's row enters it and a file's opens where the preference says. A file's menu opens it
    /// in the other editor, reveals it and copies its path; a folder row's opens it; the empty area's
    /// reveals the folder shown. The search looks under the folder shown; the type filter hides.
    /// Code rows do not rename, delete or drag.
    [Fact]
    public void TheProjectsCodeIsBrowsedAsContentIsCodeFirst()
    {
        using Bed bed = new Bed("scratch_assets_view_code");
        WriteFile(bed.Dir, "Code/Lantern/Plugin.xml");
        WriteFile(bed.Dir, "Code/Lantern/Lantern.Engine/Lamp.cs");
        CodeTree tree = new CodeTree(bed.Dir);
        tree.Load();
        bed.Code = tree;
        AssetsView view = bed.View;
        view.Refresh();
        bed.Layout();

        // Code, then Content; the folders only.
        TreeView shown = view.Tree!;
        Assert.Equal(0, bed.TreeItem("Code"));
        Assert.True(bed.TreeItem("Content") > bed.TreeItem("Lantern"));
        Assert.Equal(-1, bed.TreeItem("Plugins"));
        int lantern = bed.TreeItem("Lantern");
        Assert.True(lantern >= 0);
        shown.ExpandItem(lantern);
        bed.Layout();
        Assert.True(bed.TreeItem("Lantern.Engine") >= 0);
        Assert.Equal(-1, bed.TreeItem("Plugin.xml"));
        Assert.Equal(-1, bed.TreeItem("Lamp.cs"));
        Assert.Null(view.CodeFolder);

        // Code chosen in the tree: its folders then files on the right, the breadcrumb on it, no
        // type filter.
        bed.Click(bed.Middle(shown, bed.TreeItem("Code")));
        Assert.Equal("Code", view.CodeFolder);
        Assert.Equal("/Lantern", bed.Rows());
        Assert.Equal(1, view.Crumbs!.ItemCount);
        Assert.Equal("Code", view.Crumbs.ItemAt(0).Text);
        Assert.False(bed.Part<Button>("assets-types")!.Displayed);

        // A folder's row enters it, its tree row selected.
        view.OpenRow(bed.RowOf("Lantern"));
        Assert.Equal("Code/Lantern", view.CodeFolder);
        Assert.Equal("/Lantern.Engine Plugin.xml", bed.Rows());
        Assert.Equal(lantern, shown.SelectedItem);
        Assert.Equal(2, view.Crumbs.ItemCount);
        Assert.Equal("Lantern", view.Crumbs.ItemAt(1).Text);

        // A file's row opens where the preference says.
        string onDisk = CorePath.Join(bed.Project.Directory, "Code/Lantern/Plugin.xml");
        int manifest = bed.RowOf("Plugin.xml");
        view.OpenRow(manifest);
        Assert.Equal([(onDisk, false)], bed.CodeOpened);
        Assert.False(view.RowCode(manifest)!.IsFolder);
        Assert.Null(view.RowAsset(manifest));

        // Its menu: the other editor (the desktop's program, the preference being the built-in
        // page), the file manager at its folder, its path within the project; no asset verbs.
        Menu? menu = bed.MenuFor(manifest);
        Assert.NotNull(menu);
        Assert.Null(MenuRows.ItemNamed(menu, "Rename"));
        Assert.Null(MenuRows.ItemNamed(menu, "Delete..."));
        Assert.Null(MenuRows.ItemNamed(menu, "Open in Built-in Editor"));
        Assert.True(MenuRows.ItemNamed(menu, "Open in Outside Editor")!.HandleActivate());
        Assert.Equal([onDisk], bed.PathsOpened);
        bed.Choose(manifest, "Reveal in File Manager");
        Assert.Equal(CorePath.Join(bed.Project.Directory, "Code/Lantern"), bed.PathsOpened[^1]);
        bed.Choose(manifest, "Copy Path");
        Assert.Equal("Code/Lantern/Plugin.xml", bed.Clipboard.Held);

        // An outside editor preferred: the menu offers the built-in one.
        bed.CodeOutside = true;
        Assert.Null(MenuRows.ItemNamed(bed.MenuFor(manifest)!, "Open in Outside Editor"));
        bed.Choose(manifest, "Open in Built-in Editor");
        Assert.Equal((onDisk, true), bed.CodeOpened[^1]);

        // The empty area's: the folder shown, revealed or its path copied; nothing made here.
        Menu? area = bed.MenuFor(-1);
        Assert.NotNull(area);
        Assert.Null(MenuRows.ItemNamed(area, "New"));
        Assert.Null(MenuRows.ItemNamed(area, "Open"));
        bed.Choose(-1, "Copy Path");
        Assert.Equal("Code/Lantern", bed.Clipboard.Held);

        // A folder row's opens it.
        bed.Choose(bed.RowOf("Lantern.Engine"), "Open");
        Assert.Equal("Code/Lantern/Lantern.Engine", view.CodeFolder);
        Assert.Equal("Lamp.cs", bed.Rows());
        view.OpenMenu?.Close();
        bed.Root.MutationQueue!.Drain();

        // A code row is not renamed, deleted or dragged.
        view.List!.SelectedItem = 0;
        Assert.True(view.List.FocusElement());
        _ = bed.Press(KeyCode.F2);
        Assert.False(view.List.IsEditing);
        _ = bed.Press(KeyCode.Delete);
        Assert.Null(view.OpenConfirm);
        EventDispatcher d = bed.Root.EventDispatcher;
        d.Tick(1.0f);
        Float2 from = bed.Middle(view.List, 0);
        _ = d.InjectMouseMove(from);
        _ = d.InjectMouseDown(from, MouseButton.Left);
        _ = d.InjectMouseMove(new Float2(from.X + 40.0f, from.Y + 40.0f));
        Assert.False(d.IsDragging);
        _ = d.InjectMouseUp(new Float2(from.X + 40.0f, from.Y + 40.0f), MouseButton.Left);

        // The breadcrumb goes back up; the search looks under the folder shown, each match saying
        // where it is.
        Assert.True(view.Crumbs.Navigate(0));
        Assert.Equal("Code", view.CodeFolder);
        view.SetSearch("lamp");
        Assert.Equal("Lamp.cs", bed.Rows());
        Assert.Equal("in Code/Lantern/Lantern.Engine", bed.Cell(0)!.Kind);
        view.SetSearch("nothing");
        Assert.True(view.ShowsState);
        Assert.Equal("Nothing matches nothing in Code", view.StateTitle);
        view.SetSearch(string.Empty);

        // Content chosen: its groups again, the type filter back.
        bed.Click(bed.Middle(shown, bed.TreeItem("Content")));
        Assert.Null(view.CodeFolder);
        Assert.Same(bed.Top, view.CurrentGroup);
        Assert.True(bed.Part<Button>("assets-types")!.Displayed);
        Assert.Contains("/Models", bed.Rows(), StringComparison.Ordinal);

        // A change: Plugins shows after Content, open, and Lantern stays as the user left it.
        WriteFile(bed.Dir, "Plugins/Weather/Plugin.xml");
        Assert.True(tree.Apply(["Plugins/Weather/Plugin.xml"]));
        view.Refresh();
        bed.Layout();
        Assert.True(bed.TreeItem("Plugins") > bed.TreeItem("Content"));
        Assert.True(bed.TreeItem("Weather") >= 0);
        Assert.True(bed.TreeItem("Lantern.Engine") >= 0, "Lantern still open");

        // The folder shown gone from disk: the nearest one around it shows.
        Assert.True(view.NavigateCode("Code/Lantern/Lantern.Engine"));
        string lamp = CorePath.Join(bed.Dir, "Code/Lantern/Lantern.Engine/Lamp.cs");
        Assert.True(FileSystem.RemoveDirectoryRecursive(new string(CorePath.Parent(lamp))));
        Assert.True(tree.Apply(["Code/Lantern/Lantern.Engine/Lamp.cs"]));
        view.Refresh();
        Assert.Equal("Code/Lantern", view.CodeFolder);
        Assert.Equal("Plugin.xml", bed.Rows());
        Assert.False(view.NavigateCode("Code/Lantern/Plugin.xml"));
    }

    private static void WriteFile(string projectDirectory, string path)
    {
        string full = CorePath.Join(projectDirectory, path);
        Assert.True(FileSystem.CreateDirectory(new string(CorePath.Parent(full))));
        Assert.True(FileSystem.WriteFile(full, "x"u8).IsOk);
    }

    /// An asset or a group always exported is marked: a tile's dot in its picture's corner (its
    /// tooltip saying what it means), a row's Always Export icon, lit when so and greyed when not,
    /// on every row; the menus' toggles draw the cell again at once.
    [Fact]
    public void AnAssetOrAGroupAlwaysExportedIsMarkedTheMenusToggleRedrawsIt()
    {
        using Bed bed = new Bed("scratch_assets_view_always_export");
        AssetsView view = bed.View;
        Assert.True(view.ShowsTiles);

        AssetCell? crate = bed.Cell(bed.RowOf("Crate"));
        Assert.NotNull(crate);
        Assert.False(crate.ShowsAlwaysExport);

        // A tile's mark: a dot in its picture, out of the layout till flagged, reached by the
        // pointer for its tooltip.
        UIWidget mark = crate.AlwaysExportPart;
        Assert.True(mark.HasClass("export-mark"));
        Assert.NotSame(crate, mark.Parent);
        Assert.False(mark.Displayed);
        Assert.Equal("Always exported", mark.Tooltip);
        Assert.True(mark.HitTestVisible, "its tooltip");

        // Through the asset's menu, as a user does: the cell redraws with its mark, unasked.
        bed.Choose(bed.RowOf("Crate"), "Always Export");
        crate = bed.Cell(bed.RowOf("Crate"));
        Assert.NotNull(crate);
        Assert.True(crate.ShowsAlwaysExport, "its mark at once");
        Assert.True(crate.AlwaysExportPart.Displayed);

        // A group's contents, and the list's icon.
        bed.Ops.ToggleAlwaysExport(bed.Models);
        view.SetTiles(false);

        AssetCell? models = bed.Cell(bed.RowOf("Models"));
        Assert.NotNull(models);
        Assert.False(models.IsTile);
        Assert.True(models.ShowsAlwaysExport, "a group marked");

        UIWidget icon = models.AlwaysExportPart;
        Assert.True(icon.HasClass("badge-icon"));
        Assert.True(icon.HasClass("always-export"));
        Assert.False(icon.HasClass("export"));
        Assert.True(icon.HasClass("on"), "lit");
        Assert.Equal("Always exported", icon.Tooltip);
        Assert.Same(models, icon.Parent);

        crate = bed.Cell(bed.RowOf("Crate"));
        Assert.NotNull(crate);
        Assert.True(crate.ShowsAlwaysExport);

        // A row not flagged shows the icon greyed, so every row's name stays in line.
        AssetCell? sounds = bed.Cell(bed.RowOf("Sounds"));
        Assert.NotNull(sounds);
        Assert.False(sounds.ShowsAlwaysExport);
        Assert.True(sounds.AlwaysExportPart.Displayed);
        Assert.True(sounds.AlwaysExportPart.Visible);
        Assert.False(sounds.AlwaysExportPart.HasClass("on"), "shown, greyed");
        Assert.Equal("Exported when something it ships uses it",
            sounds.AlwaysExportPart.Tooltip);

        // Through the group's menu: its mark goes at once.
        bed.Choose(bed.RowOf("Models"), "Always Export Its Contents");
        Assert.False(bed.Project.ExportRoots.HasGroup("Models"));
        Assert.False(bed.Cell(bed.RowOf("Models"))!.ShowsAlwaysExport, "its mark gone at once");

        // Off again.
        bed.Ops.ToggleAlwaysExport(bed.Crate.Id);
        view.Rebuild();
        crate = bed.Cell(bed.RowOf("Crate"));
        Assert.NotNull(crate);
        Assert.False(crate.ShowsAlwaysExport);
        Assert.True(crate.AlwaysExportPart.Displayed, "its column kept");
    }

    /// Why `request` refuses `name`.
    private static string Refused(NameRequest request, string name)
    {
        StringBuilder why = new StringBuilder();
        request.Refusal!(name, why);
        return why.ToString();
    }

    /// Content (Crate, Models (Town (Barrel, Bell)), Sounds) open in an editor context with a
    /// project editor store; the view in a root of a GUI of its own, 900 by 600, what it opened in
    /// Opened. With a cook, a cook service over no builders, or the mesh's (`cooksMeshes`). For
    /// the editor's sheet (`forSheet`), the toolbar and the group tree are left to it.
    private sealed class Bed : IDisposable
    {
        internal Bed(string dir, bool withCook = false, bool cooksMeshes = false,
            bool forSheet = false, bool asksNames = false)
        {
            Dir = dir;
            ForSheet = forSheet;

            // Before the view is made: its services read it.
            AsksNames = asksNames;
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "Browse").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;

            MeshName = typeof(BrowserMesh).FullName!;
            SoundName = typeof(BrowserSound).FullName!;
            Top = Project.SourceDb.RootGroup;
            Crate = Top.CreateInstance("Crate", MeshName)!;
            Models = Top.CreateGroup("Models")!;
            Town = Models.CreateGroup("Town")!;
            Barrel = Town.CreateInstance("Barrel", MeshName)!;
            Bell = Town.CreateInstance("Bell", SoundName)!;
            Sounds = Top.CreateGroup("Sounds")!;
            Assert.NotNull(Crate);
            Assert.NotNull(Barrel);
            Assert.NotNull(Bell);
            Assert.NotNull(Sounds);

            Context.SetProject(Project);
            Context.ProjectEditorSettings = Store;
            Context.OnProjectEditorSettingsSaveRequested = () => Saves++;
            Context.OnNotice = (kind, message) => Said.Add(message);

            // New's creators: one with no category, one in a submenu.
            Context.Creators.Register(new AssetCreator("Material", string.Empty,
                typeof(BrowserMesh), at => null));
            Context.Creators.Register(new AssetCreator("Cube", "Primitives",
                typeof(BrowserMesh), at => null));

            // The mesh has an icon of its own; the sound takes the generic asset's.
            Icons = new EditorIcons(path =>
                (path == "Editor/Icons/Types/BrowserMesh.svg")
                || (path == "Editor/Icons/Types/Asset.svg"));

            if (withCook)
            {
                Builders = new BuilderRegistry();
                if (cooksMeshes)
                {
                    Builders.Register(new BrowserMeshBuilder());
                }

                Cook = new EditorCookService();
                Cook.Initialize(Project, Builders);
            }

            Ops = new AssetOperations(new AssetOperationsServices
            {
                // No later: at once.
                Context = Context,
                Cook = Cook,
            });

            Root = GuiFixtures.NewScene(900.0f, 600.0f);
            Root.EventDispatcher.Clipboard = Clipboard;
            View = MakeView();
            Root.AddChild(View.Content!);
            Layout();
        }

        internal string Dir { get; }

        internal EditorProject Project { get; set; }

        internal EditorContext Context { get; } = new EditorContext();

        internal SettingsStore Store { get; } = new SettingsStore();

        internal EditorIcons Icons { get; }

        internal BuilderRegistry? Builders { get; }

        internal EditorCookService? Cook { get; }

        internal SceneRoot Root { get; }

        internal AssetsView View { get; }

        internal string MeshName { get; }

        internal string SoundName { get; }

        internal Group Top { get; }

        internal Group Models { get; }

        internal Group Town { get; }

        internal Group Sounds { get; }

        internal Instance Crate { get; }

        internal Instance Barrel { get; }

        internal Instance Bell { get; }

        internal List<Guid> Opened { get; } = [];

        /// The verbs; borrowed by the view.
        internal AssetOperations Ops { get; }

        /// What New ran, by its creator's label, and the groups it ran into.
        internal List<string> Created { get; } = [];

        internal List<Group> CreatedIn { get; } = [];

        /// And the name each was given (empty: the creator's own).
        internal List<string> CreatedNames { get; } = [];

        /// Whether the view asks for names (the name prompt), and what asked, in order.
        internal bool AsksNames { get; }

        internal List<NameRequest> Asked { get; } = [];

        /// The groups Import... asked files for.
        internal List<Group> ImportInto { get; } = [];

        /// The notices said.
        internal List<string> Said { get; } = [];

        /// The code tree the view shows; null: none.
        internal CodeTree? Code { get; set; }

        /// Code files opened, each a path on disk and whether in the built-in editor.
        internal List<(string File, bool BuiltIn)> CodeOpened { get; } = [];

        /// Whether the Code Editor preference is an outside editor.
        internal bool CodeOutside { get; set; }

        /// Paths handed to the desktop.
        internal List<string> PathsOpened { get; } = [];

        /// The GUI's clipboard, for the copies.
        internal TestClipboard Clipboard { get; } = new TestClipboard();

        /// How often the store was asked to be saved.
        internal int Saves { get; private set; }

        /// The toolbar and the group tree are the sheet's to size.
        internal bool ForSheet { get; }

        /// The editor's sheet, once StyleAsTheEditor has styled the tree.
        internal EditorSheet? Sheet { get; private set; }

        /// The asset whose thumbnail is ready (none: empty), and what it shows.
        internal Guid Pictured { get; set; } = Guid.Empty;

        internal Drawable? Picture { get; set; }

        internal string LastSaid => (Said.Count == 0) ? string.Empty : Said[^1];

        /// A view over the bed's services, built. No sheet here: the group tree beside the
        /// content, each a size of its own (the editor's sheet sizes them), the toolbar and the
        /// tree left to the sheet in a bed made for it.
        internal AssetsView MakeView()
        {
            AssetsViewServices services = new AssetsViewServices
            {
                Context = Context,
                Cook = Cook,
                Icons = Icons,
                Operations = Ops,
                Open = instance => Opened.Add(instance.Id),
                Picture = id => (id == Pictured) ? Picture : null,
                Create = (creator, group, name) =>
                {
                    Created.Add(creator.Label);
                    CreatedIn.Add(group);
                    CreatedNames.Add(name);
                },
                Import = ImportInto.Add,
                Code = () => Code,
                OpenCode = (file, builtIn) => CodeOpened.Add((file, builtIn)),
                CodeOpensOutside = () => CodeOutside,
                OpenPath = PathsOpened.Add,
            };

            if (AsksNames)
            {
                services.AskName = Asked.Add;
            }

            AssetsView view = new AssetsView(services,
                MarkupFixtures.LoadMarkup(AssetsView.MarkupPath));
            Assert.NotNull(view.Content);
            Assert.NotNull(view.List);
            Assert.NotNull(view.Tree);
            Assert.NotNull(view.Crumbs);

            view.Content.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(900.0f);
                s.Height = LayoutLength.Px(600.0f);
            });

            if (!ForSheet)
            {
                // The toolbar a row of its own height, the body under it.
                view.Content.GetChildAt(0)!.EditLayoutStyle(s =>
                {
                    s.Direction = FlexDirection.Row;
                    s.Height = LayoutLength.Px(30.0f);
                });

                view.Tree.Parent!.EditLayoutStyle(s => s.Direction = FlexDirection.Row);
                view.Tree.EditLayoutStyle(s =>
                {
                    s.Width = LayoutLength.Px(200.0f);
                    s.Height = LayoutLength.Px(300.0f);
                });
            }

            view.List.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(600.0f);
                s.Height = LayoutLength.Px(300.0f);
            });

            view.Rebuild();
            return view;
        }

        internal void Layout()
        {
            Root.UpdateLayout();
            Root.UpdateLayout();
        }

        /// The tree styled by the editor's own sheet (the default density's), as the window makes
        /// it, then laid out; its faces loaded too (`withFonts`) for a test that measures text.
        internal void StyleAsTheEditor(bool withFonts = false)
        {
            Sheet = new EditorSheet(withFonts);
            Sheet.Apply(Root);
            Layout();
        }

        /// The rows shown, a group's or a code folder's marked /.
        internal string Rows()
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < View.RowCount; i++)
            {
                if (text.Length != 0)
                {
                    _ = text.Append(' ');
                }

                if ((View.RowGroup(i) != null) || (View.RowCode(i)?.IsFolder == true))
                {
                    _ = text.Append('/');
                }

                _ = text.Append(View.RowName(i));
            }

            return text.ToString();
        }

        internal int RowOf(string name)
        {
            for (int i = 0; i < View.RowCount; i++)
            {
                if (View.RowName(i) == name)
                {
                    return i;
                }
            }

            return -1;
        }

        /// The cell a row is drawn by, once laid out; null when it is not realised.
        internal AssetCell? Cell(int row)
        {
            Layout();
            return View.List!.RowForItem(row)?.Content as AssetCell;
        }

        /// The middle of a realised row of `view`, where the pointer reaches it (asserted).
        internal Float2 Middle(ItemView view, int item)
        {
            Layout();

            ItemRow? row = view.RowForItem(item);
            Assert.True(row != null, "realised");

            Rect bounds = row.ScreenBounds;
            Assert.True((bounds.Width > 0.0f) && (bounds.Height > 0.0f), "laid out");

            Float2 at = new Float2(bounds.X + (bounds.Width * 0.5f),
                bounds.Y + (bounds.Height * 0.5f));
            Node? hit = Root.OverFind(at);
            while ((hit != null) && (hit != row))
            {
                hit = hit.Parent;
            }

            Assert.Same(row, hit);
            return at;
        }

        internal void Click(Float2 at)
        {
            _ = Root.EventDispatcher.InjectMouseMove(at);
            _ = Root.EventDispatcher.InjectMouseDown(at, MouseButton.Left);
            _ = Root.EventDispatcher.InjectMouseUp(at, MouseButton.Left);
        }

        /// The tree's item showing `text`; -1 with none.
        internal int TreeItem(string text)
        {
            StringBuilder shown = new StringBuilder();
            for (int item = 0; item < (int)View.Tree!.GetItemCount(); item++)
            {
                _ = shown.Clear();
                View.Tree.GetItemText(item, shown);
                if (shown.ToString() == text)
                {
                    return item;
                }
            }

            return -1;
        }

        /// The frame's part with this id, as a T; null when it has none.
        internal T? Part<T>(string id)
            where T : Node => View.Content!.FindElement(id) as T;

        /// The open menu after `row`'s (-1: the shown group's) was asked for.
        internal Menu? MenuFor(int row)
        {
            View.ShowMenuFor(row);
            Layout();
            return View.OpenMenu;
        }

        /// Activates the item `text` of the menu `row` shows (asserted there).
        internal void Choose(int row, string text)
        {
            Menu? menu = MenuFor(row);
            Assert.NotNull(menu);

            MenuItem? item = MenuRows.ItemNamed(menu, text);
            Assert.True(item != null, $"{text} in the menu");
            Assert.True(item.HandleActivate());
        }

        internal void RightClick(Float2 at)
        {
            // A while after any press before, so this one is no double click.
            Root.EventDispatcher.Tick(1.0f);
            _ = Root.EventDispatcher.InjectMouseMove(at);
            _ = Root.EventDispatcher.InjectMouseDown(at, MouseButton.Right);
            _ = Root.EventDispatcher.InjectMouseUp(at, MouseButton.Right);
        }

        internal bool Press(KeyCode key) =>
            Root.EventDispatcher.InjectKeyDown((uint)key);

        /// The middle of `node`, where the pointer reaches it (asserted).
        internal Float2 MiddleOf(Node node)
        {
            Layout();

            Rect bounds = node.ScreenBounds;
            Assert.True((bounds.Width > 0.0f) && (bounds.Height > 0.0f), "laid out");

            Float2 at = new Float2(bounds.X + (bounds.Width * 0.5f),
                bounds.Y + (bounds.Height * 0.5f));
            Node? hit = Root.OverFind(at);
            while ((hit != null) && (hit != node))
            {
                hit = hit.Parent;
            }

            Assert.Same(node, hit);
            return at;
        }

        /// Drags the list's row `row` to `to` and lets go there, a while after any press before,
        /// so this one is no double click (the GUI's clock moves only by Tick). What the drag said
        /// over `to` is returned, its reason in `outReason`.
        internal DropEffect DragRowTo(int row, Float2 to, out string outReason)
        {
            EventDispatcher d = Root.EventDispatcher;
            d.Tick(1.0f);

            Float2 from = Middle(View.List!, row);
            _ = d.InjectMouseMove(from);
            _ = d.InjectMouseDown(from, MouseButton.Left);
            _ = d.InjectMouseMove(new Float2(from.X + 12.0f, from.Y));
            _ = d.InjectMouseMove(to);
            _ = d.InjectMouseMove(new Float2(to.X + 1.0f, to.Y));
            Assert.True(d.IsDragging);

            DropEffect effect = d.DropEffect;
            outReason = d.DropReason;
            _ = d.InjectMouseUp(new Float2(to.X + 1.0f, to.Y), MouseButton.Left);
            return effect;
        }

        public void Dispose()
        {
            // The view (its list and tree let go while the root holds them), the cook before the
            // project it reads, the context before the store it borrows.
            View.Detach();
            Root.EventDispatcher.Clipboard = null;
            Cook?.Shutdown();
            Context.ProjectEditorSettings = null;
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
