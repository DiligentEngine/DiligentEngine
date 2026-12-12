using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.GUI;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using KeyCode = Diligent.GUI.KeyCode;

namespace Diligent.Editor.App.Tests;

/// The picker over its markup (Data/Editor/Picker.xml): rows under their sections, favourites
/// first; the current value checked and lit, the foot saying Esc keeps it; Up and Down past the
/// headings from the search, Enter picking and closing; a search narrowing (a name that starts
/// with it first) or saying nothing matches, with a way back; nothing to pick saying what is
/// missing and running the owner's next step; its close keeping the value. The path picker: the
/// files under a folder with the extensions asked, ignoring case, sorted, under their folders.
/// Then what a row shows (its star, its check), a double click picking and closing (on a heading,
/// nothing), Escape keeping the value, the states' icons, texts and verbs, and the path picker's
/// request opened in the picker. A tree request: rows indented in its order, a search keeping the
/// groups above each match, dimmed.
public class PickerTests
{
    /// A window closing destroys its root before the editor's pickers go: the picker then reads as
    /// closed, and detaching it reaches no root (it closed itself through the one it kept).
    ///
    /// The Beef released the root's last reference here. This port holds the root through a weak
    /// Element, so the case closes the GUI the root lives in, which is what empties that
    /// reference.
    [Fact]
    public void APickerOutlivesTheRootItOpenedOver()
    {
        PickerBed bed = new PickerBed();
        bed.Open(bed.Materials());
        Assert.True(bed.View.IsOpen);

        bed.CloseGui();
        Assert.False(bed.View.IsOpen);
        bed.View.Detach();
    }

    /// A tree's rows indented in its order; a search keeps the groups above each match, dimmed, so
    /// two of one name read apart; the current lit only when it matches, else the first match.
    [Fact]
    public void ATreesRowsIndentedInItsOrderASearchKeepsTheGroupsAboveEachMatchDimmed()
    {
        PickerBed bed = new PickerBed();
        PickerRequest request = new PickerRequest
        {
            Tree = true,
            Current = "c/u/t",
        };

        void Add(string key, string name, uint depth) =>
            request.Add(key, name).Depth = depth;

        Add("c", "Content", 0);
        Add("c/m", "Models", 1);
        Add("c/m/t", "Textures", 2);
        Add("c/u", "UI", 1);
        Add("c/u/t", "Textures", 2);
        Add("c/s", "Sounds", 1);
        bed.Open(request);
        bed.SizeList();

        // Goes first, while the tree it styled is there; the row a row: its indent a width of its
        // own.
        EditorSheet sheet = new EditorSheet();
        sheet.Apply(bed.Root!);
        bed.Layout();
        Assert.Equal("Content Models Textures UI Textures Sounds", bed.Rows());
        Assert.Equal(2u, bed.View.RowDepth(2));
        Assert.Equal(0u, bed.View.RowDepth(0));
        Assert.Equal("c/u/t", bed.View.LitKey);
        Assert.False(bed.View.IsContext(0));

        // The row indented by its level, the top not at all.
        Assert.Equal(2u, bed.ShownRow(2)!.Indent);
        Assert.False(bed.ShownRow(2)!.IsContext);

        UIWidget indent = (UIWidget)bed.ShownRow(2)!.GetChildAt(0)!;
        Assert.True(indent.HasClass("picker-indent"));
        Assert.True(indent.Displayed);
        Assert.Equal(32.0f, indent.Size.X);
        Assert.False(((UIWidget)bed.ShownRow(0)!.GetChildAt(0)!).Displayed, "the top's none");

        bed.View.SetQuery("tex");
        Assert.Equal("Content Models Textures UI Textures", bed.Rows());
        Assert.True(bed.View.IsContext(0));
        Assert.True(bed.View.IsContext(1));
        Assert.False(bed.View.IsContext(2));
        Assert.True(bed.View.IsContext(3));
        Assert.False(bed.View.IsContext(4));
        Assert.Equal("c/u/t", bed.View.LitKey);
        bed.Layout();
        Assert.True(bed.ShownRow(1)!.IsContext, "dimmed: only where a match is");
        Assert.False(bed.ShownRow(2)!.IsContext);

        bed.View.SetQuery("sound");
        Assert.Equal("Content Sounds", bed.Rows());
        Assert.Equal("c/s", bed.View.LitKey);

        // Cleared: nothing dimmed again.
        bed.View.SetQuery(string.Empty);
        Assert.Equal(6, bed.View.RowCount);
        Assert.False(bed.View.IsContext(0));
    }

    [Fact]
    public void RowsUnderTheirSectionsFavouritesFirstUpAndDownPastTheHeadingsEnterPicks()
    {
        PickerBed bed = new PickerBed();
        bed.Open(bed.Materials());
        Assert.True(bed.View.IsOpen);
        Assert.Equal("#Favourites Wood_Dark #Props Wood Wool #Town Wood_Dark Redwood",
            bed.Rows());
        Assert.Equal("wood", bed.View.LitKey);
        Assert.Equal("Enter picks, Esc keeps Wood", bed.View.Hint);
        Assert.NotNull(bed.View.CloseButton);

        // Over the Props heading to the favourite.
        _ = bed.Press(KeyCode.Up);
        Assert.Equal("dark", bed.View.LitKey);

        // Nothing above: it stays.
        _ = bed.Press(KeyCode.Up);
        Assert.Equal("dark", bed.View.LitKey);
        _ = bed.Press(KeyCode.Down);
        _ = bed.Press(KeyCode.Down);

        // Over the Town heading.
        _ = bed.Press(KeyCode.Down);
        Assert.Equal("dark", bed.View.LitKey);
        _ = bed.Press(KeyCode.Down);
        Assert.Equal("redwood", bed.View.LitKey);
        _ = bed.Press(KeyCode.Return);
        Assert.Single(bed.Picked);
        Assert.Equal("redwood", bed.Picked[0]);
        Assert.False(bed.View.IsOpen);
    }

    [Fact]
    public void ANameStartingWithTheSearchComesBeforeOneHoldingItAndADetailMatches()
    {
        PickerBed bed = new PickerBed();
        PickerRequest request = new PickerRequest();

        // Registered holding-first, so only the ranking puts the one that starts with it ahead.
        _ = request.Add("drift", "Driftwood", "Props", "MaterialAsset");
        _ = request.Add("land", "Woodland", "Props", "MaterialAsset");
        _ = request.Add("cube", "Crate", "Props", "StaticMeshAsset");
        request.OnPicked = bed.Picked.Add;
        bed.Open(request);
        bed.View.SetQuery("wood");
        Assert.Equal("#Props Woodland Driftwood", bed.Rows());

        // A row whose detail holds the search is found though its name does not.
        bed.View.SetQuery("staticmesh");
        Assert.Equal("#Props Crate", bed.Rows());
    }

    [Fact]
    public void ASearchNarrowsNothingMatchingSaysSoAndClearsItsCloseKeepsTheValue()
    {
        PickerBed bed = new PickerBed();
        bed.Open(bed.Materials());
        bed.View.SetQuery("wood");

        // Redwood holds it: after.
        Assert.Equal("#Favourites Wood_Dark #Props Wood #Town Wood_Dark Redwood", bed.Rows());

        // Case folded; a section with nothing left goes.
        bed.View.SetQuery("WOOL");
        Assert.Equal("#Props Wool", bed.Rows());

        bed.View.SetQuery("crate4");
        Assert.Equal(0, bed.View.RowCount);
        Assert.True(bed.View.ShowsState);
        Assert.Equal("Nothing matches crate4", bed.View.StateTitle);

        // Clear the search.
        Assert.True(bed.View.StateVerbButton!.HandleActivate());
        Assert.False(bed.View.ShowsState);
        Assert.Equal(8, bed.View.RowCount);

        // The close keeps the value: nothing picked, no None to slip onto.
        Assert.True(bed.View.CloseButton!.HandleActivate());
        Assert.Empty(bed.Picked);
        Assert.False(bed.View.IsOpen);
    }

    [Fact]
    public void NothingToPickSaysWhatIsMissingAndRunsTheOwnersNextStepAfterItCloses()
    {
        PickerBed bed = new PickerBed();
        bool closedFirst = false;
        Picker picker = bed.View;
        PickerRequest request = new PickerRequest
        {
            EmptyTitle = "No materials yet",
            EmptyText = "Import or create one.",
            EmptyVerb = "Create Material...",
            OnEmptyVerb = () => closedFirst = !picker.IsOpen,
        };

        bed.Open(request);
        Assert.True(bed.View.ShowsState);
        Assert.Equal("No materials yet", bed.View.StateTitle);
        Assert.Equal("Enter picks, Esc closes", bed.View.Hint);
        Assert.Equal("Create Material...", bed.View.StateVerbButton!.Text);
        Assert.True(bed.View.StateVerbButton.HandleActivate());
        Assert.True(closedFirst);
    }

    [Fact]
    public void ThePathPickerTheFilesUnderAFolderWithTheExtensionsAskedSortedUnderTheirFolders()
    {
        string dir = Scratch("scratch_path_picker");
        try
        {
            PickerRequest request = PathPicker.Request(dir, [".ttf"], "Fonts/Inter.TTF");
            Assert.Equal(3, request.Items.Count);
            Assert.Equal("Arial.ttf", request.Items[0].Key);
            Assert.Equal(string.Empty, request.Items[0].Section);
            Assert.Equal("Fonts/Bold/Inter-Bold.ttf", request.Items[1].Key);
            Assert.Equal("Inter-Bold.ttf", request.Items[1].Name);
            Assert.Equal("Fonts/Bold", request.Items[1].Section);
            Assert.Equal("Fonts", request.Items[2].Section);
            Assert.Equal("Fonts/Inter.TTF", request.Current);

            PickerRequest empty = PathPicker.Request(dir, [".aeprofile"]);
            Assert.Empty(empty.Items);
            Assert.Equal("No .aeprofile files here", empty.EmptyTitle);

            // The folders `skip` names are not walked (a project's generated ones); with no
            // extensions, every other file is listed.
            PickerRequest skipped = PathPicker.Request(dir, [], string.Empty,
                folder => folder == "Fonts/Bold");
            Assert.Equal(3, skipped.Items.Count);
            foreach (PickerItem item in skipped.Items)
            {
                Assert.False(item.Key.StartsWith("Fonts/Bold", StringComparison.Ordinal),
                    item.Key);
            }
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    /// What a row shows: a favourite's star (on it in both its sections, on no other), the check
    /// on the current value alone, and a heading as a heading.
    [Fact]
    public void ARowShowsAStarOnAFavouriteAndACheckOnTheCurrentValue()
    {
        PickerBed bed = new PickerBed();
        bed.Open(bed.Materials());
        bed.SizeList();

        // #Favourites Wood_Dark #Props Wood Wool #Town Wood_Dark Redwood
        string[] names =
        [
            string.Empty, "Wood_Dark", string.Empty, "Wood", "Wool", string.Empty, "Wood_Dark",
            "Redwood",
        ];

        for (int i = 0; i < 8; i++)
        {
            PickerRow? row = bed.ShownRow(i);
            if (bed.View.IsHeader(i))
            {
                Assert.Null(row);

                Label? heading = bed.View.List!.RowForItem(i)!.Content as Label;
                Assert.NotNull(heading);
                Assert.True(heading.HasClass("picker-group"));
                Assert.Equal(bed.View.RowText(i), heading.Text);
                continue;
            }

            Assert.NotNull(row);
            Assert.Equal(names[i], row.ShownName);
            Assert.Equal("MaterialAsset", row.ShownDetail);
            Assert.Equal(names[i] == "Wood_Dark", row.ShowsStar);
            Assert.Equal(i == 3, row.ShowsCheck);
        }

        // The current value lit as it opens, on its row.
        Assert.Equal(3, bed.View.List!.SelectedItem);
        Assert.True(bed.View.List.RowForItem(3)!.IsSelected);
    }

    /// A double click on an item picks it and closes; one click lights it; a double click on a
    /// heading picks nothing.
    [Fact]
    public void ADoubleClickPicksAndClosesAHeadingPicksNothing()
    {
        PickerBed bed = new PickerBed();
        bed.Open(bed.Materials());
        bed.SizeList();

        // #Town
        Float2 heading = bed.RowMiddle(5);
        string litBefore = bed.View.LitKey;
        bed.Click(heading);
        Assert.NotEqual(5, bed.View.List!.SelectedItem);
        Assert.Equal(litBefore, bed.View.LitKey);
        bed.Click(heading);
        Assert.Empty(bed.Picked);
        Assert.True(bed.View.IsOpen);

        Float2 redwood = bed.RowMiddle(7);
        bed.Click(redwood);
        Assert.Empty(bed.Picked);
        Assert.Equal("redwood", bed.View.LitKey);
        Assert.True(bed.View.IsOpen);
        bed.Click(redwood);
        Assert.Single(bed.Picked);
        Assert.Equal("redwood", bed.Picked[0]);
        Assert.False(bed.View.IsOpen);
    }

    /// Escape closes it, picking nothing: the field keeps its value, as the foot says.
    [Fact]
    public void EscapeKeepsTheCurrentValue()
    {
        PickerBed bed = new PickerBed();
        bed.Open(bed.Materials());
        Assert.True(bed.View.Search!.IsFocused);
        _ = bed.Press(KeyCode.Down);
        Assert.Equal("wool", bed.View.LitKey);
        _ = bed.Press(KeyCode.Escape);
        Assert.False(bed.View.IsOpen);
        Assert.Empty(bed.Picked);

        // A modifier makes a key not the picker's.
        bed.Open(bed.Materials());
        _ = bed.Press(KeyCode.Down, Events.KeyModCtrl);
        Assert.Equal("wood", bed.View.LitKey);
    }

    /// With no current value the first item is lit, nothing checked, and the foot says Esc closes.
    [Fact]
    public void WithNoCurrentValueTheFirstItemIsLitAndEscCloses()
    {
        PickerBed bed = new PickerBed();
        PickerRequest request = bed.Materials();
        request.Current = string.Empty;
        bed.Open(request);
        Assert.Equal("dark", bed.View.LitKey);
        Assert.Equal("Enter picks, Esc closes", bed.View.Hint);
        bed.SizeList();
        Assert.False(bed.ShownRow(3)!.ShowsCheck);
        bed.View.Close();
        Assert.False(bed.View.IsOpen);
    }

    /// The states: nothing matching shows the search's icon, no text, the list hidden, and a verb
    /// clearing the search (the search focused again); nothing to pick shows the folder's icon,
    /// the owner's text, and the owner's verb only when the owner has one.
    [Fact]
    public void TheEmptyAndNoMatchStatesWithTheirActions()
    {
        PickerBed bed = new PickerBed();
        bed.Open(bed.Materials());
        Assert.False(bed.View.ShowsState);
        Assert.True(bed.View.List!.Displayed);

        bed.View.SetQuery("crate4");
        Assert.False(bed.View.List.Displayed);
        Assert.Equal("Editor/Icons/search.svg", bed.View.StateIcon);
        Assert.False(bed.View.Content!.FindElement("picker-state-text")!.Displayed);

        Button verb = bed.View.StateVerbButton!;
        Assert.True(verb.Displayed);
        Assert.Equal("Clear the search", verb.Text);
        bed.Dispatcher.FocusNode = null;
        Assert.True(verb.HandleActivate());
        Assert.Equal(string.Empty, bed.View.Search!.Text);
        Assert.True(bed.View.Search.IsFocused);
        Assert.True(bed.View.List.Displayed);
        Assert.Equal("wood", bed.View.LitKey);
        Assert.True(bed.View.IsOpen);
        Assert.Empty(bed.Picked);
        bed.View.Close();

        // Nothing to pick: the owner's words; no verb without the owner's step.
        bed.Open(new PickerRequest
        {
            EmptyTitle = "No materials yet",
            EmptyText = "Import or create one.",
            EmptyVerb = "Create Material...",
        });

        Assert.True(bed.View.ShowsState);
        Assert.False(bed.View.List.Displayed);
        Assert.Equal("Editor/Icons/folder-open.svg", bed.View.StateIcon);
        Assert.Equal("Import or create one.", bed.View.StateText);
        Assert.True(bed.View.Content!.FindElement("picker-state-text")!.Displayed);
        Assert.False(bed.View.StateVerbButton!.Displayed, "no step to run");

        // Nothing lit: nothing picked.
        _ = bed.Press(KeyCode.Return);
        Assert.True(bed.View.IsOpen);
    }

    /// The path picker's matching: an extension asked in either case takes a file in either; none
    /// asked takes every file; two asked are named in the empty title; the request opened in the
    /// picker lists the files under their folders, the root's with no heading, its current lit.
    [Fact]
    public void ThePathPickerFoldsTheExtensionsCaseAndOpensUnderItsFolders()
    {
        string[] ttf = [".ttf"];
        Assert.True(PathPicker.Takes("Fonts/Inter.TTF", ttf));
        Assert.True(PathPicker.Takes("Arial.ttf", [".TTF"]));
        Assert.False(PathPicker.Takes("readme.txt", ttf));
        Assert.False(PathPicker.Takes("ttf", ttf), "a name shorter than the extension");
        Assert.True(PathPicker.Takes("readme.txt", []));

        string dir = Scratch("scratch_path_picker_open");
        try
        {
            PickerRequest all = PathPicker.Request(dir, []);
            Assert.Equal(4, all.Items.Count);
            Assert.Equal("readme.txt", all.Items[3].Key);
            Assert.Equal("Editor/Icons/file.svg", all.Items[3].Glyph);

            PickerRequest two = PathPicker.Request(dir, [".otf", ".aeprofile"]);
            Assert.Equal("No .otf or .aeprofile files here", two.EmptyTitle);
            Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"Nothing under {dir}."),
                two.EmptyText);

            PickerBed bed = new PickerBed();
            PickerRequest request = PathPicker.Request(dir, ttf, "Fonts/Inter.TTF");
            request.OnPicked = bed.Picked.Add;
            bed.Open(request);
            Assert.Equal("Arial.ttf #Fonts/Bold Inter-Bold.ttf #Fonts Inter.TTF", bed.Rows());
            Assert.Equal("Fonts/Inter.TTF", bed.View.LitKey);
            Assert.Equal("Enter picks, Esc keeps Inter.TTF", bed.View.Hint);
            Assert.Equal("Search files", bed.View.Search!.Placeholder);
            _ = bed.Press(KeyCode.Up);
            _ = bed.Press(KeyCode.Return);
            Assert.Single(bed.Picked);
            Assert.Equal("Fonts/Bold/Inter-Bold.ttf", bed.Picked[0]);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    [Fact]
    public void WithNoFrameItNeverOpens()
    {
        SceneRoot root = GuiFixtures.NewScene();
        Picker picker = new Picker(null);
        Assert.False(picker.Open(root, new PickerRequest()));
        Assert.False(picker.IsOpen);

        // Nothing to close, nothing lit.
        picker.Close();
        picker.PickLit();
    }

    /// Under the editor's sheet the list fits its frame (a list wider than the dialog ran its rows
    /// past the edge, as a list of render textures once did).
    [Fact]
    public void UnderTheEditorsSheetItsListFitsItsFrame()
    {
        PickerBed bed = new PickerBed();
        bed.Open(bed.Materials());

        // Goes first, while the tree it styled is there.
        EditorSheet sheet = new EditorSheet();
        sheet.Apply(bed.Root!);
        bed.Layout();

        Rect frame = bed.View.Content!.ScreenBounds;
        Rect list = bed.View.List!.ScreenBounds;
        Assert.True(list.X >= frame.X);
        Assert.True(list.X + list.Width <= frame.X + frame.Width + 0.5f);
        bed.View.Close();
    }

    /// A right-click's menu from the request, on an item or the space under them; refilled while
    /// open, the search cleared and the new item lit.
    [Fact]
    public void ARightClicksMenuFromTheRequestRefilledWhileOpenTheNewItemLit()
    {
        PickerBed bed = new PickerBed();
        string clicked = "none";
        PickerRequest request = bed.Materials();
        request.OnContextMenu = (menu, key) =>
        {
            clicked = key;
            _ = menu.AddItem("New Material...", () => { });
        };

        bed.Open(request);
        bed.View.OpenContextMenu("wood");
        Assert.Equal("wood", clicked);
        Assert.NotNull(bed.View.ContextMenu);
        Assert.Equal(1, bed.View.ContextMenu.ItemCount);
        bed.View.ContextMenu.Close();

        // The space under the items.
        bed.View.OpenContextMenu(string.Empty);
        Assert.Equal(string.Empty, clicked);
        bed.View.ContextMenu!.Close();

        // Something made: the rows refilled, the search cleared, the new one lit, still open.
        bed.View.SetQuery("woo");
        int shownWhileSearching = bed.View.RowCount;

        PickerRequest more = bed.Materials();
        _ = more.Add("cedar", "Cedar", "Props", "MaterialAsset");
        bed.View.Refill(more.Items, "cedar");
        Assert.Empty(more.Items);
        Assert.True(bed.View.IsOpen);
        Assert.Equal("cedar", bed.View.LitKey);
        Assert.True(bed.View.RowCount > shownWhileSearching, "every row again");
        bed.View.Close();
    }

    /// It opens in the window's middle; a lit item's description is the foot's, else what the keys
    /// do.
    [Fact]
    public void ItOpensCentredAndALitItemsDescriptionIsTheFoot()
    {
        PickerBed bed = new PickerBed();
        PickerRequest request = bed.Materials();

        // Wool's.
        request.Items[1].Description = "Warm and soft.";
        bed.Open(request);

        Rect frame = bed.View.Content!.ScreenBounds;
        Assert.True(System.Math.Abs(frame.X + (frame.Width * 0.5f) - 400.0f) < 4.0f);
        Assert.True(System.Math.Abs(frame.Y + (frame.Height * 0.5f) - 300.0f) < 3.0f);
        Assert.Equal("Enter picks, Esc keeps Wood", bed.View.Hint);
        Assert.False(bed.View.HintLabel!.HasClass("described"));

        // Wool.
        _ = bed.Press(KeyCode.Down);
        Assert.Equal("wool", bed.View.LitKey);
        Assert.Equal("Warm and soft.", bed.View.Hint);
        Assert.True(bed.View.HintLabel.HasClass("described"));
        _ = bed.Press(KeyCode.Up);
        Assert.Equal("Enter picks, Esc keeps Wood", bed.View.Hint);
        Assert.False(bed.View.HintLabel.HasClass("described"));
        bed.View.Close();
    }

    /// A folder of fonts: Fonts/Inter.TTF, Fonts/Bold/Inter-Bold.ttf, Arial.ttf and readme.txt.
    private static string Scratch(string name)
    {
        string dir = CorePath.Join(FileSystem.CurrentDirectory, name);
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        Assert.True(FileSystem.CreateDirectory(dir));
        Assert.True(FileSystem.CreateDirectory(CorePath.Join(dir, "Fonts")));
        Assert.True(FileSystem.CreateDirectory(CorePath.Join(dir, "Fonts/Bold")));
        foreach (string file in new[]
        {
            "Fonts/Inter.TTF", "Fonts/Bold/Inter-Bold.ttf", "Arial.ttf", "readme.txt",
        })
        {
            Assert.True(FileSystem.WriteFile(CorePath.Join(dir, file), default).IsOk);
        }

        return dir;
    }

    /// The picker in a GUI scene of its own, 800 by 600, and what it picked.
    private sealed class PickerBed
    {
        internal PickerBed()
        {
            Root = GuiFixtures.NewScene(800.0f, 600.0f);
            View = new Picker(MarkupFixtures.LoadMarkup(Picker.MarkupPath));
            Assert.NotNull(View.Content);
        }

        internal SceneRoot? Root { get; private set; }

        internal Picker View { get; }

        internal List<string> Picked { get; } = [];

        internal EventDispatcher Dispatcher => Root!.EventDispatcher;

        /// Wood and Wool under Props; Wood_Dark (a favourite) and Redwood under Town; Wood the
        /// current value.
        internal PickerRequest Materials()
        {
            PickerRequest request = new PickerRequest
            {
                Placeholder = "Search materials",
                Current = "wood",
                OnPicked = Picked.Add,
            };

            _ = request.Add("wood", "Wood", "Props", "MaterialAsset");
            _ = request.Add("wool", "Wool", "Props", "MaterialAsset");
            request.Add("dark", "Wood_Dark", "Town", "MaterialAsset").Favourite = true;
            _ = request.Add("redwood", "Redwood", "Town", "MaterialAsset");
            return request;
        }

        /// Opens it for `request`, laid out.
        internal void Open(PickerRequest request)
        {
            Assert.True(View.Open(Root!, request));
            Layout();
        }

        internal bool Press(KeyCode key, uint modifiers = 0) =>
            Root!.EventDispatcher.InjectKeyDown((uint)key, modifiers);

        /// Twice: the popup is sized by what it holds, then what it holds is placed in it.
        internal void Layout()
        {
            Root!.UpdateLayout();
            Root.UpdateLayout();
        }

        /// The list a fixed 400 by 300 (about what the editor's sheet gives it), so it realises
        /// its rows without the sheet.
        internal void SizeList()
        {
            View.List!.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(400.0f);
                s.Height = LayoutLength.Px(300.0f);
            });

            Layout();
        }

        internal void Click(Float2 at)
        {
            _ = Root!.EventDispatcher.InjectMouseMove(at);
            _ = Root.EventDispatcher.InjectMouseDown(at, MouseButton.Left);
            _ = Root.EventDispatcher.InjectMouseUp(at, MouseButton.Left);
        }

        /// The GUI the root lives in, closed: every weak reference to the root empties.
        internal void CloseGui()
        {
            Root!.Context.Dispose();
            Root = null;
        }

        /// The rows shown, a heading marked #.
        internal string Rows()
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < View.RowCount; i++)
            {
                if (text.Length != 0)
                {
                    _ = text.Append(' ');
                }

                if (View.IsHeader(i))
                {
                    _ = text.Append('#');
                }

                _ = text.Append(View.RowText(i));
            }

            return text.ToString();
        }

        /// The middle of the row showing `item`, where the pointer reaches it.
        ///
        /// The Beef walked the popups' hit test from the point up to the row to assert the pointer
        /// reaches it; that walk is private here, so the row's own bounds are what is asserted and
        /// the clicks that follow are what show it is reached.
        internal Float2 RowMiddle(int item)
        {
            ItemRow? row = View.List!.RowForItem(item);
            Assert.True(row != null, "realised");

            Rect bounds = row.ScreenBounds;
            Assert.True((bounds.Width > 0.0f) && (bounds.Height > 0.0f), "laid out");
            return new Float2(bounds.X + (bounds.Width * 0.5f),
                bounds.Y + (bounds.Height * 0.5f));
        }

        /// The item row showing `item`; null when it is a heading or not realised.
        internal PickerRow? ShownRow(int item) =>
            View.List!.RowForItem(item)?.Content as PickerRow;
    }
}
