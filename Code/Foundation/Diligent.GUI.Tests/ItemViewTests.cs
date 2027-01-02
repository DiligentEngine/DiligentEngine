using System.Text;
using Diligent.Core;
using Xunit;

using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.Tests;

/// What the item view tests share.
internal static class ItemViewFixtures
{
    /// A model of `count` rows, "item 0" on.
    public static StringListModel Numbered(int count)
    {
        StringListModel model = new StringListModel();
        for (int i = 0; i < count; ++i)
        {
            model.AddItem($"item {i}");
        }

        return model;
    }

    /// A model of `count` rows that all read "item".
    public static StringListModel Same(int count)
    {
        StringListModel model = new StringListModel();
        for (int i = 0; i < count; ++i)
        {
            model.AddItem("item");
        }

        return model;
    }

    /// A model's rows run together ("ABC").
    public static string Items(StringListModel model)
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < model.RowCount(); ++i)
        {
            _ = text.Append(model.ItemAt(i));
        }

        return text.ToString();
    }
}

/// A list view 200 wide in a root 300 by 300, over a model it borrows.
internal sealed class ListBed
{
    public ListBed(IModel model, float rowHeight = 20.0f, float height = 100.0f)
    {
        Root = SceneFixtures.NewScene(300.0f, 300.0f);
        List = new ListView
        {
            Size = new Float2(200.0f, height),
            RowHeight = rowHeight,
        };

        Root.AddChild(List);
        List.Model = model;
        Layout();
    }

    public SceneRoot Root { get; }

    public ListView List { get; }

    public EventDispatcher D => Root.EventDispatcher;

    public void Layout() => Root.UpdateLayout();
}

/// ItemView: the engine behind the list, tree and table views. Row heights in a sum tree, measured
/// on demand; scrolling anchored to an item; rows from a native factory, pooled by type and
/// recycled; selection as a set of ids that survives inserts and sorting; `activate`, type-ahead
/// and editing in place; and the view as a Node scroll container.
///
/// ALL TWENTY TWO CASES OF THE BEEF SUITE.
public class ItemViewTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    private static bool Near(float a, float b, float epsilon) =>
        CoreMath.Abs(a - b) < epsilon * (1.0f + CoreMath.Max(CoreMath.Abs(a), CoreMath.Abs(b)));

    // A factory whose rows are as tall as their row says (`item 3` is 40 high: 10 times one more
    // than the row's place in fours), counting the rows it makes.
    private static RowFactory TallRows(int[] created) => new RowFactory
    {
        Create = type =>
        {
            ++created[0];
            return new Panel();
        },

        Bind = (content, index) =>
        {
            float h = 10.0f * ((index.Row % 4) + 1);
            content.EditLayoutStyle(s => s.Height = LayoutLength.Px(h));
        },
    };

    [Fact]
    public void RowHeightsInASumTreeFindARowByOffsetAndAnOffsetByRow()
    {
        RowHeights h = new RowHeights();
        h.Reset(5, 10.0f);
        Assert.True(Near(h.Total, 50.0f));
        Assert.True(Near(h.Top(3), 30.0f));
        Assert.Equal(0, h.Find(0.0f));
        Assert.Equal(2, h.Find(29.9f));
        Assert.Equal(3, h.Find(30.0f));

        // Past the end: the last.
        Assert.Equal(4, h.Find(500.0f));
        Assert.True(h.Set(1, 25.0f));
        Assert.True(h.IsMeasured(1));
        Assert.True(Near(h.Top(2), 35.0f));
        Assert.Equal(1, h.Find(34.0f));
        h.Insert(0, 2, 5.0f);
        Assert.Equal(7, h.Count);

        // 5, 5, 10, then the 25.
        Assert.True(Near(h.Top(3), 20.0f));
        Assert.True(Near(h.Top(4), 45.0f));
        h.Remove(0, 2);
        Assert.True(Near(h.Top(2), 35.0f));

        // The 25 row goes last.
        h.Move(1, 1, 4);
        Assert.True(Near(h.At(4), 25.0f));
        Assert.True(Near(h.Total, 65.0f));
    }

    /// Fitting its rows, it measures as tall as they are, and follows their count.
    [Fact]
    public void FittingItsRowsItMeasuresAsTallAsTheyAreAndFollowsTheirCount()
    {
        StringListModel model = ItemViewFixtures.Numbered(5);

        // A list with no height of its own, as one placed among other content.
        SceneRoot root = SceneFixtures.NewScene(300.0f, 600.0f);
        ListView list = new ListView
        {
            RowHeight = 20.0f,
        };

        root.AddChild(list);
        list.Model = model;
        LayoutConstraints open = new LayoutConstraints(
            new Float2(0.0f, 0.0f),
            new Float2(300.0f, 10000.0f),
            new Float2(300.0f, -1.0f),
            false,
            false);

        list.FitsRows = true;
        _ = root.UpdateLayout();
        Assert.True(Near(list.Measure(open).Y, 100.0f), "five rows of 20");
        model.RemoveItem(4);
        model.RemoveItem(3);
        _ = root.UpdateLayout();
        Assert.True(Near(list.Measure(open).Y, 60.0f));
    }

    [Fact]
    public void MeasuredRowsTakeTheirOwnHeightsOnceRealisedEstimatedUntilThen()
    {
        StringListModel model = ItemViewFixtures.Numbered(100);
        ListBed m = new ListBed(model, 20.0f);
        int[] created = [0];
        m.List.SetRowFactory(TallRows(created));

        // Measured.
        m.List.RowHeight = 0.0f;
        m.List.EstimatedRowHeight = 25.0f;
        m.Layout();

        // Rows 0..: 10, 20, 30, 40, 10, ... The first rows are measured; the rest still estimated.
        Rect r2 = m.List.ItemBounds(2);
        Assert.True(Near(r2.Y, 30.0f));
        Assert.True(Near(r2.Height, 30.0f));
        Assert.True(Near(m.List.ItemBounds(99).Height, 25.0f));
        Assert.True(m.List.ContentExtent.Y > 100.0f * 10.0f);

        // A row's content fills it.
        ItemRow? row = m.List.RowForItem(3);
        Assert.NotNull(row);
        Assert.True(Near(row.Size.Y, 40.0f));
    }

    [Fact]
    public void RowsComeFromAFactoryOnePoolPerTypeRecycledAsTheyScroll()
    {
        StringListModel model = ItemViewFixtures.Numbered(200);
        ListBed m = new ListBed(model);
        int created = 0;
        int[] boundTypes = [0, 0];
        RowFactory f = new RowFactory
        {
            TypeOf = index => (uint)(index.Row % 2),
            Create = type =>
            {
                ++created;
                Label label = new Label();
                label.AddClass((type == 0) ? "even" : "odd");
                return label;
            },

            Bind = (content, index) =>
            {
                Label label = (Label)content;

                // A row of its type.
                Assert.True(label.HasClass((index.Row % 2 == 0) ? "even" : "odd"));
                ++boundTypes[index.Row % 2];
                label.Text = model.ItemAt(index.Row);
            },
        };

        m.List.SetRowFactory(f);
        m.Layout();
        int firstMade = created;
        Assert.Equal(6, firstMade);

        // Scrolling a long way makes no more rows: the ones that leave are taken again.
        for (int i = 0; i < 20; ++i)
        {
            _ = m.D.InjectMouseWheel(new Float2(50.0f, 50.0f), new Float2(0.0f, -3.0f));
            m.Layout();
        }

        Assert.True(Near(m.List.ScrollOffset.Y, 1200.0f));
        Assert.True(created <= firstMade + 2);
        Assert.True(m.List.VisibleRowCount <= 7);
        ItemRow? row = m.List.RowForItem(61);
        Assert.NotNull(row);
        Assert.Equal("item 61", ((Label)row.Content!).Text);
        Assert.True(boundTypes[0] > 6);
        Assert.True(boundTypes[1] > 6);
    }

    [Fact]
    public void RowsInsertedAboveLeaveWhatIsInViewWhereItIs()
    {
        StringListModel model = ItemViewFixtures.Numbered(100);
        ListBed m = new ListBed(model);
        m.List.ScrollToItem(50, ScrollAlign.Start);
        m.Layout();
        Assert.True(Near(m.List.ScrollOffset.Y, 1000.0f));
        for (int i = 0; i < 3; ++i)
        {
            model.InsertItem(0, "new");
        }

        m.Layout();

        // Item 50 is now item 53, still at the top of the view.
        Assert.True(Near(m.List.ScrollOffset.Y, 53.0f * 20.0f));
        ItemRow? top = m.List.RowForItem(53);
        Assert.NotNull(top);
        Assert.Equal("item 50", ((Label)top.Content!).Text);
    }

    [Fact]
    public void RowsInsertedAtTheTopOfAViewAtItsTopShowThere()
    {
        StringListModel model = ItemViewFixtures.Numbered(100);
        ListBed m = new ListBed(model);
        m.Layout();
        Assert.True(Near(m.List.ScrollOffset.Y, 0.0f));
        model.InsertItem(0, "new");
        m.Layout();

        // The view stays at the top, so the new row is the first in view.
        Assert.True(Near(m.List.ScrollOffset.Y, 0.0f));
        ItemRow? top = m.List.RowForItem(0);
        Assert.NotNull(top);
        Assert.Equal("new", ((Label)top.Content!).Text);
    }

    /// Twenty rows, then three: they fit the view, so it cannot scroll. Scrolled to the third with
    /// the layout still pending (the offset unclamped until it runs), the layout's range clamps the
    /// offset back to the top; the rows are taken there, not left where the scroll aimed (the first
    /// two missing, a gap over the rest).
    [Fact]
    public void ScrolledToAnItemBeforeALayoutThatClampsTheOffsetTheRowsFollowTheClamp()
    {
        StringListModel model = ItemViewFixtures.Numbered(20);
        ListBed m = new ListBed(model);
        for (int i = 0; i < 17; ++i)
        {
            model.RemoveItem(3);
        }

        m.List.ScrollToItem(2, ScrollAlign.Start);
        m.Layout();
        Assert.True(Near(m.List.ScrollOffset.Y, 0.0f));
        ItemRow? first = m.List.RowForItem(0);
        Assert.NotNull(first);
        Assert.Equal("item 0", ((Label)first.Content!).Text);
        Assert.True(Near(first.ScreenBounds.Y, m.List.ScreenBounds.Y));
        Assert.NotNull(m.List.RowForItem(1));
    }

    [Fact]
    public void ARowAboveMeasuringTallerThanItsEstimateLeavesTheViewWhereItIs()
    {
        StringListModel model = ItemViewFixtures.Numbered(100);
        ListBed m = new ListBed(model);
        int[] created = [0];
        m.List.SetRowFactory(TallRows(created));
        m.List.RowHeight = 0.0f;
        m.List.EstimatedRowHeight = 10.0f;
        m.Layout();

        // Jump to item 40: realised with the row above it (39), whose measuring is put back at
        // once.
        m.List.ScrollToItem(40, ScrollAlign.Start);
        m.Layout();
        float before = m.List.ItemBounds(40).Y;
        Assert.True(Near(m.List.ScrollOffset.Y, before));

        // Five pixels up realises row 38 (30 high, estimated 10): everything below it moves down
        // 20, and the offset with it, so the view shows what it did, five pixels higher.
        m.List.ScrollBy(new Float2(0.0f, -5.0f));
        m.Layout();
        Assert.True(Near(m.List.ItemBounds(40).Y - before, 20.0f));
        Assert.True(Near(m.List.ItemBounds(40).Y - m.List.ScrollOffset.Y, 5.0f));
    }

    [Fact]
    public void TheSelectionIsASetOfIdsItFollowsRowsInsertedAboveAndLeavesWithARemovedRow()
    {
        StringListModel model = ItemViewFixtures.Numbered(10);
        ListBed m = new ListBed(model);
        m.List.SelectedItem = 4;
        model.InsertItem(0, "new");
        Assert.Equal(5, m.List.SelectedItem);
        Assert.Equal(5, m.List.SelectedIndex.Row);
        model.MoveItem(5, 0);
        Assert.Equal(0, m.List.SelectedItem);
        model.RemoveItem(0);
        Assert.Equal(-1, m.List.SelectedItem);
        Assert.Equal(0, m.List.SelectionCount);
    }

    [Fact]
    public void ATablesSelectionFollowsItsRowWhenAHeaderClickSortsIt()
    {
        TableModel model = new TableModel();
        model.SetColumns(["Name", "Score"]);
        string[] names = ["b", "a", "c"];
        long[] scores = [2, 10, 1];
        for (int i = 0; i < 3; ++i)
        {
            model.AddRow([new Variant(names[i]), new Variant(scores[i])]);
        }

        SortingProxyModel proxy = new SortingProxyModel(model);
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        TableView table = new TableView
        {
            Size = new Float2(300.0f, 200.0f),
            RowHeight = 24.0f,
        };

        root.AddChild(table);
        table.Model = proxy;
        _ = root.UpdateLayout();

        // "b".
        table.SelectedItem = 0;

        // Nothing listening to the header: a click sorts through the model's capability.
        SceneFixtures.Click(root.EventDispatcher, new Float2(200.0f, 13.0f));
        Assert.Equal(1, proxy.SortColumn);

        // 1, 2, 10.
        Assert.Equal("c", proxy.Data(ModelIndex.Make(0, 0)).AsString);

        // "b" is second now.
        Assert.Equal(1, table.SelectedItem);
        Assert.Equal("b", proxy.Data(ModelIndex.Make(table.SelectedItem, 0)).AsString);
    }

    [Fact]
    public void ASelectedRowShowsSelectedAContextMenuAskedForOverARowSelectsIt()
    {
        ElementTypes.RegisterGuiElements();
        StringListModel model = ItemViewFixtures.Numbered(10);
        ListBed m = new ListBed(model);
        m.List.SelectedItem = 1;
        m.Layout();
        ItemRow? row = m.List.RowForItem(1);
        Assert.NotNull(row);
        Assert.True((row.WidgetStateFlags & WidgetStates.Selected) != 0);
        Assert.True(row.IsSelected);
        Assert.False(m.List.RowForItem(2)!.IsSelected);

        bool asked = false;
        _ = m.List.AddEventListener(EventType.ContextMenu, _ => asked = true);

        // Row 3.
        _ = m.D.InjectMouseDown(new Float2(50.0f, 70.0f), MouseButton.Right);
        _ = m.D.InjectMouseUp(new Float2(50.0f, 70.0f), MouseButton.Right);
        Assert.True(asked);
        Assert.Equal(3, m.List.SelectedItem);
    }

    [Fact]
    public void ADoubleClickReturnAndThePadsSouthReportActivate()
    {
        StringListModel model = ItemViewFixtures.Numbered(10);
        ListBed m = new ListBed(model);
        int activations = 0;
        int lastItem = -1;
        ModelIndex lastIndex = new ModelIndex();
        _ = m.List.AddEventListener(EventType.ItemActivate, e =>
        {
            ++activations;
            lastItem = ((ItemEvent)e).Item;
        });

        m.List.SetOnActivated(index => lastIndex = index);

        SceneFixtures.Click(m.D, new Float2(50.0f, 30.0f));
        Assert.Equal(0, activations);

        // The second press.
        SceneFixtures.Click(m.D, new Float2(50.0f, 30.0f));
        Assert.Equal(1, activations);
        Assert.Equal(1, lastItem);
        Assert.Equal(1, lastIndex.Row);

        _ = m.D.InjectKeyDown((uint)KeyCode.Down);
        _ = m.D.InjectKeyDown((uint)KeyCode.Return);
        Assert.Equal(2, activations);
        Assert.Equal(2, lastItem);
    }

    [Fact]
    public void TypingLettersJumpsToTheNextRowStartingWithThem()
    {
        StringListModel model = new StringListModel();
        string[] names = ["Apple", "Banana", "blueberry", "Cherry", "Bilberry", "Date"];
        foreach (string n in names)
        {
            model.AddItem(n);
        }

        ListBed m = new ListBed(model, 20.0f, 200.0f);
        m.List.RequestFocus();
        int changes = 0;
        _ = m.List.AddEventListener(EventType.Changed, _ => ++changes);
        _ = m.D.InjectKeyDown((uint)KeyCode.B);

        // The text it types: what type-ahead reads.
        _ = m.D.InjectText("b");
        Assert.Equal(1, m.List.SelectedItem);
        _ = m.D.InjectKeyDown((uint)KeyCode.L);

        // "bl".
        _ = m.D.InjectText("l");
        Assert.Equal(2, m.List.SelectedItem);
        Assert.Equal(2, changes);

        // After a pause, "b" again cycles through the b's.
        m.Root.Context.Update(SceneFixtures.Seconds(1.5));
        _ = m.D.InjectKeyDown((uint)KeyCode.B);
        _ = m.D.InjectText("b");
        Assert.Equal(4, m.List.SelectedItem);
        _ = m.D.InjectKeyDown((uint)KeyCode.B);

        // "bb": one letter again, the next b.
        _ = m.D.InjectText("b");
        Assert.Equal(1, m.List.SelectedItem);
    }

    [Fact]
    public void F2EditsARowInPlaceTheHooksMayRefuseEscapeCancelsReturnCommits()
    {
        StringListModel model = ItemViewFixtures.Numbered(5);
        ListBed m = new ListBed(model);
        m.List.RequestFocus();
        m.List.SelectedItem = 1;

        // Not editable: F2 does nothing.
        _ = m.D.InjectKeyDown((uint)KeyCode.F2);
        Assert.False(m.List.IsEditing);

        model.Editable = true;
        bool allowBegin = false;
        m.List.SetOnEditBegin(index => allowBegin);
        _ = m.D.InjectKeyDown((uint)KeyCode.F2);
        Assert.False(m.List.IsEditing);
        allowBegin = true;
        _ = m.D.InjectKeyDown((uint)KeyCode.F2);
        Assert.True(m.List.IsEditing);
        TextField? editor = m.List.Editor;
        Assert.NotNull(editor);
        Assert.True(editor.IsFocused);
        Assert.Equal("item 1", editor.Text);
        Assert.Same(m.List.RowForItem(1), editor.Parent);

        // Escape cancels: the model keeps its text, the view the focus.
        int cancels = 0;
        m.List.SetOnEditCancel(index => ++cancels);
        _ = m.D.InjectKeyDown((uint)KeyCode.Escape);
        Assert.False(m.List.IsEditing);
        Assert.Equal(1, cancels);
        Assert.Equal("item 1", model.ItemAt(1));
        Assert.True(m.List.IsFocused);

        // The commit hook refuses an empty name: it stays editing, marked invalid.
        m.List.SetOnEditCommit((index, text) => text.Length != 0);
        Assert.True(m.List.BeginEdit(1));
        editor.Text = "";
        _ = m.D.InjectKeyDown((uint)KeyCode.Return);
        Assert.True(m.List.IsEditing);
        Assert.True(editor.HasClass("invalid"));
        editor.Text = "renamed";
        _ = m.D.InjectKeyDown((uint)KeyCode.Return);
        Assert.False(m.List.IsEditing);
        Assert.Equal("renamed", model.ItemAt(1));
        m.Layout();
        Assert.Equal("renamed", ((Label)m.List.RowForItem(1)!.Content!).Text);
    }

    [Fact]
    public void TheViewIsANodeScrollContainerScrolledFromCodeLikeAnyOther()
    {
        StringListModel model = ItemViewFixtures.Numbered(50);
        ListBed m = new ListBed(model);
        Assert.True(m.List.IsScrollContainer);
        Assert.True(Near(m.List.ScrollRange.Y, (50.0f * 20.0f) - 100.0f));

        // Scrolled from code like any scroller: the rows follow.
        m.List.ScrollTo(new Float2(0.0f, 400.0f), ScrollBehavior.Instant);
        Assert.NotNull(m.List.RowForItem(20));
        Assert.Null(m.List.RowForItem(0));
        Assert.Equal(20, m.List.ItemAt(new Float2(50.0f, 5.0f)));
    }

    [Fact]
    public void MarkupsTemplateIsMadeIntoEachRowItsItemAndIndexFilled()
    {
        ElementTypes.RegisterGuiElements();
        SceneRoot root = SceneFixtures.NewScene(300.0f, 300.0f);
        MarkupLoader loader = new MarkupLoader(root.ElementSet!);
        Node? tree = loader.LoadFromString(
            "<ListView width=\"200\" height=\"100\" row-height=\"20\" items=\"Ada|Bo|Cara\""
            + " selection-mode=\"multi\">\n"
            + "    <template><Panel flex-direction=\"row\"><Label class=\"name\""
            + " text=\"{{item}}\"/><Label class=\"nth\" text=\"#{{index}}\"/></Panel></template>\n"
            + "</ListView>");

        Assert.NotNull(tree);
        ListView? list = tree as ListView;
        Assert.NotNull(list);
        root.AddChild(list);
        _ = root.UpdateLayout();
        Assert.Equal(3, list.Model!.RowCount());
        Assert.Equal(SelectionMode.Multi, list.SelectionMode);
        Assert.Equal("Ada|Bo|Cara", list.ItemsText);
        ItemRow? row = list.RowForItem(1);
        Assert.NotNull(row);
        TemplateRowContent? content = row.Content as TemplateRowContent;
        Assert.NotNull(content);
        Assert.Equal(1, content.ChildCount);
        Node panel = content.GetChildAt(0)!;
        Assert.Equal(2, panel.ChildCount);
        Assert.Equal("Bo", (panel.GetChildAt(0) as Label)!.Text);
        Assert.Equal("#1", (panel.GetChildAt(1) as Label)!.Text);
        Assert.True((panel.GetChildAt(0) as Label)!.HasClass("name"));

        // A changed row is filled again; selecting is bindable.
        list.ItemsText = "Ada|Bea|Cara";
        _ = root.UpdateLayout();
        row = list.RowForItem(1);
        Assert.Equal("Bea", (row!.Content!.GetChildAt(0)!.GetChildAt(0) as Label)!.Text);
    }

    [Fact]
    public void TemplatesOfATypeArePickedByTheRowTypeColumnsTextEachTypeItsOwnPool()
    {
        ElementTypes.RegisterGuiElements();
        TableModel model = new TableModel();
        model.SetColumns(["Kind", "Title"]);
        string[] kinds = ["header", "entry", "entry", "header"];
        string[] titles = ["Fruit", "Apple", "Pear", "Nuts"];
        for (int i = 0; i < 4; ++i)
        {
            model.AddRow([new Variant(kinds[i]), new Variant(titles[i])]);
        }

        SceneRoot root = SceneFixtures.NewScene(300.0f, 300.0f);
        MarkupLoader loader = new MarkupLoader(root.ElementSet!);
        Node? tree = loader.LoadFromString(
            "<ListView width=\"200\" height=\"200\" row-height=\"0\" row-type-column=\"Kind\">\n"
            + "    <template><Label class=\"entry\" text=\"{{item.Title}}\""
            + " height=\"20\"/></template>\n"
            + "    <template type=\"header\"><Label class=\"header\""
            + " text=\"== {{item.Title}} ==\" height=\"30\"/></template>\n"
            + "</ListView>");

        Assert.NotNull(tree);
        ListView? list = tree as ListView;
        Assert.NotNull(list);
        root.AddChild(list);
        list.Model = model;
        _ = root.UpdateLayout();
        _ = root.UpdateLayout();
        Label LabelOf(int item) => (list.RowForItem(item)!.Content!.GetChildAt(0) as Label)!;
        Assert.True(LabelOf(0).HasClass("header"));
        Assert.Equal("== Fruit ==", LabelOf(0).Text);
        Assert.True(LabelOf(1).HasClass("entry"));
        Assert.Equal("Apple", LabelOf(1).Text);
        Assert.True(LabelOf(3).HasClass("header"));
        Assert.NotEqual(list.RowForItem(0)!.RowType, list.RowForItem(1)!.RowType);
    }

    [Fact]
    public void AGridLaysCellsAcrossThenDownStretchedToFillTheArrowsMoveAcrossAndDown()
    {
        StringListModel model = ItemViewFixtures.Numbered(50);
        ListBed m = new ListBed(model, 20.0f, 100.0f);
        m.List.LayoutMode = ItemLayout.Grid;
        m.List.CellWidth = 60.0f;
        m.List.CellHeight = 40.0f;
        m.Layout();

        // 200 wide: 3 cells of 66.7 across; 17 lines of 40.
        Assert.Equal(3, m.List.ColumnsAcross);
        Assert.True(Near(m.List.ScrollRange.Y, (17.0f * 40.0f) - 100.0f));
        ItemRow? cell = m.List.RowForItem(4);
        Assert.NotNull(cell);
        Assert.True(Near(cell.Position.X, 200.0f / 3.0f, 0.02f));
        Assert.True(Near(cell.Position.Y, 40.0f));
        Assert.True(Near(cell.Size.X, 200.0f / 3.0f, 0.02f));

        // Lines 0 to 2 in view and one past: 12 cells, not 50.
        Assert.Equal(12, m.List.VisibleRowCount);
        Assert.Equal(5, m.List.ItemAt(new Float2(150.0f, 50.0f)));

        m.List.RequestFocus();
        m.List.SelectedItem = 4;
        _ = m.D.InjectKeyDown((uint)KeyCode.Right);
        Assert.Equal(5, m.List.SelectedItem);
        _ = m.D.InjectKeyDown((uint)KeyCode.Down);
        Assert.Equal(8, m.List.SelectedItem);
        _ = m.D.InjectKeyDown((uint)KeyCode.Up);
        _ = m.D.InjectKeyDown((uint)KeyCode.Up);
        Assert.Equal(2, m.List.SelectedItem);
        _ = m.D.InjectKeyDown((uint)KeyCode.End);
        m.Layout();
        Assert.Equal(49, m.List.SelectedItem);
        Assert.True(Near(m.List.ScrollOffset.Y, m.List.ScrollRange.Y));
        Assert.NotNull(m.List.RowForItem(49));

        // Narrower: fewer across, more lines.
        m.List.Size = new Float2(130.0f, 100.0f);
        m.Layout();
        Assert.Equal(2, m.List.ColumnsAcross);
        Assert.Equal("grid", m.List.LayoutModeName);
    }

    // The rows a view shows now (its children displayed).
    private static int ShownRows(ItemView view)
    {
        int count = 0;
        for (int i = 0; i < view.ChildCount; ++i)
        {
            if ((view.GetChildAt(i) is ItemRow row) && row.Displayed)
            {
                ++count;
            }
        }

        return count;
    }

    [Fact]
    public void AGridWhoseItemsTakeAnotherRowTypeShowsOnlyTheNewRowsATilesAndListSwitch()
    {
        StringListModel model = ItemViewFixtures.Numbered(6);
        ListBed m = new ListBed(model, 20.0f, 200.0f);
        uint kind = 0;
        RowFactory rows = new RowFactory
        {
            TypeOf = index => kind,
            Create = type => new Panel(),
            Bind = (content, index) => { },
        };

        m.List.SetRowFactory(rows);
        m.List.LayoutMode = ItemLayout.Grid;
        m.List.CellWidth = 60.0f;
        m.List.CellHeight = 40.0f;
        m.Layout();
        Assert.Equal(6, ShownRows(m.List));

        // The other kind of row, for every item.
        kind = 1;

        // The same items, told to bind again (that gives them new ids, and rows of items no longer
        // there go back on their own): each live row is kept for its item and then not taken, its
        // item wanting the other kind.
        m.List.OnModelReset();
        m.Layout();
        Assert.Equal(6, ShownRows(m.List));

        // Here a row not taken is hidden either way; whether it went back is its pool's to say.
        Assert.Equal(6, m.List.PoolOf(0).Rows.Count);
        for (int i = 0; i < m.List.ChildCount; ++i)
        {
            if ((m.List.GetChildAt(i) is ItemRow row) && row.Displayed)
            {
                Assert.Equal(1u, row.RowType);
            }
        }
    }

    [Fact]
    public void InRightToLeftAGridLaysItsCellsFromTheRight()
    {
        StringListModel model = ItemViewFixtures.Numbered(50);
        ListBed m = new ListBed(model, 20.0f, 100.0f);
        m.Root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        m.List.LayoutMode = ItemLayout.Grid;
        m.List.CellWidth = 60.0f;
        m.List.CellHeight = 40.0f;
        m.Layout();
        Assert.Equal(3, m.List.ColumnsAcross);
        ItemRow? first = m.List.RowForItem(0);
        ItemRow? second = m.List.RowForItem(1);
        Assert.NotNull(first);
        Assert.NotNull(second);
        Rect box = m.List.ContentBounds;
        Assert.True(Near(first.Position.X + first.Size.X, box.X + box.Width, 0.01f));
        Assert.True(second.Position.X < first.Position.X);
        Assert.True(Near(m.List.ItemBounds(1).X, second.Position.X, 0.01f));
    }

    [Fact]
    public void InRightToLeftAGridsLeftGoesOnToTheNextCellAndRightBack()
    {
        StringListModel model = ItemViewFixtures.Numbered(50);
        ListBed m = new ListBed(model, 20.0f, 100.0f);
        m.Root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        m.List.LayoutMode = ItemLayout.Grid;
        m.List.CellWidth = 60.0f;
        m.List.CellHeight = 40.0f;
        m.Layout();
        m.List.RequestFocus();
        m.List.SelectedItem = 4;
        _ = m.D.InjectKeyDown((uint)KeyCode.Left);
        Assert.Equal(5, m.List.SelectedItem);
        _ = m.D.InjectKeyDown((uint)KeyCode.Right);
        _ = m.D.InjectKeyDown((uint)KeyCode.Right);
        Assert.Equal(3, m.List.SelectedItem);
    }

    [Fact]
    public void ATemplatesRootFillsItsRowOrAGridsCellInsideItsMargin()
    {
        ElementTypes.RegisterGuiElements();
        SceneRoot root = SceneFixtures.NewScene(300.0f, 300.0f);
        MarkupLoader loader = new MarkupLoader(root.ElementSet!);
        Node? tree = loader.LoadFromString(
            "<ListView width=\"200\" height=\"100\" layout=\"grid\" cell-width=\"100\""
            + " cell-height=\"50\" items=\"a|b|c\">\n"
            + "    <template><Panel margin=\"4\"><Label text=\"{{item}}\"/></Panel></template>\n"
            + "</ListView>");

        Assert.NotNull(tree);
        ListView? list = tree as ListView;
        Assert.NotNull(list);
        root.AddChild(list);
        _ = root.UpdateLayout();
        Node tile = list.RowForItem(1)!.Content!.GetChildAt(0)!;
        Assert.True(Near(tile.Size.X, 92.0f));
        Assert.True(Near(tile.Size.Y, 42.0f));
        Assert.True(Near(tile.Position.X, 4.0f));
    }

    [Fact]
    public void RowsMadeBeforeTheyAreStyledKeepTheirEstimateAndTheViewStillStartsAtTheFirst()
    {
        // As a page shown after the GUI started: its list makes its rows before a sheet has styled
        // them, so they measure nothing; that must not stand as their height.
        ElementTypes.RegisterGuiElements();
        SceneRoot root = SceneFixtures.NewScene(600.0f, 600.0f);
        MarkupLoader loader = new MarkupLoader(root.ElementSet!);
        Node? tree = loader.LoadFromString(
            "<ListView width=\"420\" height=\"200\" row-height=\"0\" estimated-row-height=\"40\""
            + " items=\"a|b|c|d|e|f\">\n"
            + "    <template><Panel class=\"tall-row\"/></template>\n"
            + "</ListView>");

        Assert.NotNull(tree);
        ListView? list = tree as ListView;
        Assert.NotNull(list);
        root.AddChild(list);

        // The rows made, unstyled.
        _ = root.UpdateLayout();
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(styles, ".tall-row { height: 30px; }");
        for (int frame = 0; frame < 3; ++frame)
        {
            styles.ApplyTree(root);
            _ = root.UpdateLayout();
        }

        ItemRow? first = list.RowForItem(0);
        Assert.NotNull(first);
        Assert.True(Near(first.Position.Y, 0.0f));
        Assert.True(Near(first.Size.Y, 30.0f));
        ItemRow? fourth = list.RowForItem(3);
        Assert.NotNull(fourth);
        Assert.True(Near(fourth.Position.Y, 90.0f));
    }
}
