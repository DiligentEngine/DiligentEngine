using Diligent.Core;
using Xunit;

using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.Tests;

// TableModel + TableView tests: multi-column data, virtualized rows with a header, single selection
// (mouse + keyboard), and header-click reporting (for sorting).

/// A table model's columns, rows and typed cells, and the TableView over it: its rows virtualised
/// under its header, selected by the mouse and the keys, its header clicked, sorting and resized.
///
/// ALL THIRTEEN CASES OF THE BEEF SUITE.
public class TableViewTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    private static bool Near(float a, float b, float epsilon) =>
        CoreMath.Abs(a - b) < epsilon * (1.0f + CoreMath.Max(CoreMath.Abs(a), CoreMath.Abs(b)));

    /// A table 300 by 200 (24-high rows under a 26-high header) in a root 400 by 400, over a model
    /// it borrows.
    private sealed class Bed
    {
        public Bed(IModel model)
        {
            Root = SceneFixtures.NewScene(400.0f, 400.0f);
            Table = new TableView
            {
                Size = new Float2(300.0f, 200.0f),
                RowHeight = 24.0f,
                HeaderHeight = 26.0f,
            };

            Root.AddChild(Table);
            Table.Model = model;
            _ = Root.UpdateLayout();
        }

        public SceneRoot Root { get; }

        public TableView Table { get; }

        public EventDispatcher D => Root.EventDispatcher;
    }

    // A 2-column model (Name, Age) with `count` rows.
    private static void FillPeople(TableModel model, int count)
    {
        model.SetColumns(["Name", "Age"]);
        for (int i = 0; i < count; i++)
        {
            model.AddRow([new Variant("Person"), new Variant((long)(20 + i))]);
        }
    }

    [Fact]
    public void TableModelColumnsRowsAndTypedCells()
    {
        TableModel model = new TableModel();
        FillPeople(model, 3);

        Assert.Equal(2, model.ColumnCount());
        Assert.Equal(3, model.RowCount());
        System.Text.StringBuilder name = new System.Text.StringBuilder();
        model.ColumnName(0, name);
        Assert.Equal("Name", name.ToString());
        _ = name.Clear();
        model.ColumnName(1, name);
        Assert.Equal("Age", name.ToString());
        Assert.Equal("Person", model.Data(ModelIndex.Make(0, 0)).AsString);
        Assert.Equal(21, model.Data(ModelIndex.Make(1, 1)).AsInt);
        Assert.Equal("21", model.Data(ModelIndex.Make(1, 1)).ToString());

        // Out of range.
        Assert.True(model.Data(ModelIndex.Make(9, 0)).IsEmpty);
    }

    [Fact]
    public void VirtualizesRowsOverTheBodyViewport()
    {
        TableModel model = new TableModel();
        FillPeople(model, 1000);
        Bed b = new Bed(model);

        // body = 200 - 26 header = 174: rows 0 to 7 in view and row 8 past the edge, not 1000.
        Assert.Equal(9, b.Table.VisibleRowCount);
        Assert.Same(model, b.Table.Model);
    }

    [Fact]
    public void ClickingARowSelectsIt()
    {
        TableModel model = new TableModel();

        // Fits (no scrollbar), body width = 300, 2 cols of 150.
        FillPeople(model, 5);
        Bed b = new Bed(model);
        int selected = -1;
        b.Table.SetOnSelectionChanged(i => selected = i.Row);

        // Row 1 spans y in [26 + 24, 26 + 48) = [50, 74); cells are hit-transparent, so the row
        // gets it.
        SceneFixtures.Click(b.D, new Float2(60.0f, 60.0f));
        Assert.Equal(1, b.Table.SelectedItem);
        Assert.Equal(1, selected);
    }

    [Fact]
    public void KeyboardNavigationMovesTheSelection()
    {
        TableModel model = new TableModel();
        FillPeople(model, 8);
        Bed b = new Bed(model);
        b.Table.RequestFocus();

        // Row 0, then row 1.
        _ = b.D.InjectKeyDown((uint)KeyCode.Down);
        _ = b.D.InjectKeyDown((uint)KeyCode.Down);
        Assert.Equal(1, b.Table.SelectedItem);
        _ = b.D.InjectKeyDown((uint)KeyCode.End);
        Assert.Equal(7, b.Table.SelectedItem);
    }

    [Fact]
    public void ClickingAColumnHeaderReportsItsIndex()
    {
        TableModel model = new TableModel();
        FillPeople(model, 3);
        Bed b = new Bed(model);
        int clickedColumn = -1;
        b.Table.SetOnColumnHeaderClicked(column => clickedColumn = column);

        // The header spans y in [0, 26). Two columns of 150: column 1's header at x in [150, 300).
        SceneFixtures.Click(b.D, new Float2(200.0f, 13.0f));
        Assert.Equal(1, clickedColumn);
    }

    [Fact]
    public void ReactsToModelUpdatesAndRebuildsTheHeader()
    {
        TableModel model = new TableModel();
        FillPeople(model, 4);
        Bed b = new Bed(model);
        b.Table.SelectedItem = 3;
        Assert.Equal(3, b.Table.SelectedItem);

        // Notifies: the selection is cleared, no rows.
        model.Clear();
        _ = b.Root.UpdateLayout();
        Assert.Equal(-1, b.Table.SelectedItem);
        Assert.Equal(0, b.Table.VisibleRowCount);
    }

    [Fact]
    public void SortingFromAHeaderClickSurvivesTheHeaderItRebuilds()
    {
        // A header click sorts through a proxy, the proxy's update rebuilds the header, and neither
        // the click nor the next mouse move may reach the freed header cell.
        TableModel model = new TableModel();
        FillPeople(model, 5);
        SortingProxyModel proxy = new SortingProxyModel(model);
        Bed b = new Bed(proxy);
        b.Table.SetOnColumnHeaderClicked(column => proxy.ToggleSort(column));

        // Ascending, descending, ascending.
        for (int i = 0; i < 3; ++i)
        {
            _ = b.D.InjectMouseMove(new Float2(200.0f, 13.0f));
            SceneFixtures.Click(b.D, new Float2(200.0f, 13.0f));
            b.Root.Context.Update(SceneFixtures.Frame);

            // The rebuild freed the hovered header cell: the dispatcher let go of it (what it still
            // holds is in the tree), so moving on leaves nothing freed.
            Assert.NotNull(b.D.OverNode);
            Assert.Same(b.Root, b.D.OverNode.RootNode);
        }

        _ = b.D.InjectMouseMove(new Float2(200.0f, 60.0f));
        Assert.NotNull(b.D.OverNode);
        Assert.Equal(1, proxy.SortColumn);
        Assert.Equal(SortOrder.Ascending, proxy.SortOrder);
    }

    [Fact]
    public void ColumnsArePixelsPercentagesOrAutoSharesNoneUnderTheMinimum()
    {
        TableModel model = new TableModel();
        model.SetColumns(["A", "B", "C", "D"]);
        Bed b = new Bed(model);
        b.Table.ColumnWidthsText = "60px 20% auto";
        _ = b.Root.UpdateLayout();

        // 300 wide: A 60, B 60 (20%), C and D share the 180 left.
        Assert.True(Near(b.Table.GetColumnWidth(0), 60.0f));
        Assert.True(Near(b.Table.GetColumnWidth(1), 60.0f));
        Assert.True(Near(b.Table.GetColumnWidth(2), 90.0f));
        Assert.True(Near(b.Table.GetColumnWidth(3), 90.0f));
        Assert.Equal("60px 20% auto", b.Table.ColumnWidthsText);
        Assert.True(Near(b.Table.ScrollRange.X, 0.0f));

        // Too many pixels: the autos keep the minimum, and the table scrolls across.
        b.Table.SetColumnWidth(0, LayoutLength.Px(250.0f));
        _ = b.Root.UpdateLayout();
        Assert.True(Near(b.Table.GetColumnWidth(2), b.Table.MinColumnWidth));
        Assert.True(Near(b.Table.ColumnsWidth, 250.0f + 60.0f + 80.0f));
        Assert.True(Near(b.Table.ScrollRange.X, 90.0f));

        // The header scrolls across with the rows (and stays at the top as they scroll down).
        b.Table.ScrollTo(new Float2(90.0f, 0.0f), ScrollBehavior.Instant);
        _ = b.Root.UpdateLayout();
        Assert.True(Near(b.Table.Header.Size.X, 390.0f));
    }

    [Fact]
    public void DraggingAHeaderCellsRightEdgeResizesItsColumnWithoutSorting()
    {
        TableModel model = new TableModel();
        FillPeople(model, 3);
        SortingProxyModel proxy = new SortingProxyModel(model);
        Bed b = new Bed(proxy);
        Assert.True(Near(b.Table.GetColumnWidth(0), 150.0f));

        // Column 0's edge is at x 150: press just inside it and drag 40 right.
        _ = b.D.InjectMouseMove(new Float2(148.0f, 13.0f));
        Assert.Equal(Cursor.EwResize, b.D.Cursor);
        _ = b.D.InjectMouseDown(new Float2(148.0f, 13.0f), MouseButton.Left);
        _ = b.D.InjectMouseMove(new Float2(188.0f, 13.0f));
        _ = b.Root.UpdateLayout();
        _ = b.D.InjectMouseUp(new Float2(188.0f, 13.0f), MouseButton.Left);
        _ = b.Root.UpdateLayout();
        Assert.True(Near(b.Table.GetColumnWidth(0), 190.0f));

        // The auto one takes what is left; and a resize is no click.
        Assert.True(Near(b.Table.GetColumnWidth(1), 110.0f));
        Assert.Equal(-1, proxy.SortColumn);

        // Dragged past the minimum, it stops there.
        _ = b.D.InjectMouseDown(new Float2(188.0f, 13.0f), MouseButton.Left);
        _ = b.D.InjectMouseMove(new Float2(0.0f, 13.0f));
        _ = b.D.InjectMouseUp(new Float2(0.0f, 13.0f), MouseButton.Left);
        _ = b.Root.UpdateLayout();
        Assert.True(Near(b.Table.GetColumnWidth(0), b.Table.MinColumnWidth));
    }

    [Fact]
    public void AHeaderClickSortsWhereTheModelCanAndTheCellShowsWhichWay()
    {
        TableModel model = new TableModel();
        FillPeople(model, 3);
        SortingProxyModel proxy = new SortingProxyModel(model);
        Bed b = new Bed(proxy);
        Assert.Equal(-1, b.Table.SortColumn);
        SceneFixtures.Click(b.D, new Float2(200.0f, 13.0f));
        Assert.Equal(1, b.Table.SortColumn);
        Assert.Equal(SortOrder.Ascending, b.Table.SortOrder);
        SceneFixtures.Click(b.D, new Float2(200.0f, 13.0f));
        Assert.Equal(SortOrder.Descending, b.Table.SortOrder);
        Assert.Equal(SortOrder.Descending, proxy.SortOrder);
        Assert.Equal(22, proxy.Data(ModelIndex.Make(0, 1)).AsInt);

        // A table alone cannot sort: no indicator.
        TableModel plain = new TableModel();
        FillPeople(plain, 2);
        Bed b2 = new Bed(plain);
        SceneFixtures.Click(b2.D, new Float2(200.0f, 13.0f));
        Assert.Equal(-1, b2.Table.SortColumn);
    }

    [Fact]
    public void AResizedColumnResizesItsCellsInEveryRowNotOnlyItsHeaderCell()
    {
        TableModel model = new TableModel();
        FillPeople(model, 3);
        Bed b = new Bed(model);
        _ = b.D.InjectMouseDown(new Float2(148.0f, 13.0f), MouseButton.Left);
        for (float x = 140.0f; x >= 60.0f; x -= 20.0f)
        {
            _ = b.D.InjectMouseMove(new Float2(x, 13.0f));
            _ = b.Root.UpdateLayout();
        }

        _ = b.D.InjectMouseUp(new Float2(60.0f, 13.0f), MouseButton.Left);
        _ = b.Root.UpdateLayout();
        float column = b.Table.GetColumnWidth(0);

        // Pressed 2 in from its edge, released at 60.
        Assert.True(Near(column, 62.0f));

        // Each row's first cell is as wide as the column, and its second starts where the column
        // ends.
        for (int item = 0; item < 3; ++item)
        {
            ItemRow? row = b.Table.RowForItem(item);
            Assert.NotNull(row);
            TableRowContent? content = row.Content as TableRowContent;
            Assert.NotNull(content);
            Assert.True(Near(content.CellAt(0)!.Size.X, column));
            Assert.True(Near(content.CellAt(1)!.Position.X, column));
        }
    }

    [Fact]
    public void ARowAddedBeforeItsCellsAreSetShowsThemAndItsItemLivesOn()
    {
        TableView table = new TableView
        {
            ColumnsText = "Name|Score",
        };

        TableItem item = new TableItem();

        // Taken in at once, with no cells yet.
        table.ChildHost.AddChild(item);
        item.Cells = "Ada|9";
        IModel? model = table.Model;
        Assert.NotNull(model);
        Assert.Equal(1, model.RowCount());
        Assert.Equal("Ada", model.Data(model.Index(0, 0)).ToString());
        Assert.Equal("9", model.Data(model.Index(0, 1)).ToString());
    }

    [Fact]
    public void InRightToLeftItsColumnsRunFromTheRightWiderOnesOverflowingToTheLeft()
    {
        TableModel model = new TableModel();
        FillPeople(model, 5);
        Bed b = new Bed(model);
        b.Root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        b.Table.SetColumnWidth(0, LayoutLength.Px(250.0f));
        b.Table.SetColumnWidth(1, LayoutLength.Px(200.0f));
        _ = b.Root.UpdateLayout();
        Rect box = b.Table.ContentBounds;
        float right = b.Table.ConvertToRootSpace(new Float2(box.X + box.Width, 0.0f)).X;

        // At its start: offset 0, the first column against the right edge, the rest past the left.
        Assert.True(Near(b.Table.ScrollOffset.X, 0.0f));
        Assert.True(b.Table.ScrollMin.X < -100.0f);
        ItemRow? row = b.Table.RowForItem(0);
        Assert.NotNull(row);
        TableRowContent? content = row.Content as TableRowContent;
        Assert.NotNull(content);
        Rect name = content.CellAt(0)!.ScreenBounds;
        Rect age = content.CellAt(1)!.ScreenBounds;
        Assert.True(Near(name.X + name.Width, right, 0.01f));
        Assert.True(Near(age.X + age.Width, name.X, 0.01f));

        // The header's cells over their columns.
        Rect heading = b.Table.Header.GetChildAt(0)!.ScreenBounds;
        Assert.True(Near(heading.X, name.X, 0.01f));

        // Scrolled to its end, the left: the last column shows.
        b.Table.ScrollOffset = new Float2(-1000.0f, 0.0f);
        _ = b.Root.UpdateLayout();
        Assert.True(Near(b.Table.ScrollOffset.X, b.Table.ScrollMin.X));
        Rect ageThen = content.CellAt(1)!.ScreenBounds;
        Assert.True(Near(
            ageThen.X, b.Table.ConvertToRootSpace(new Float2(box.X, 0.0f)).X, 0.01f));

        // A column's grip is at its inline end, the left: pulled further left, it widens.
        b.Table.ScrollOffset = new Float2(0.0f, 0.0f);
        _ = b.Root.UpdateLayout();
        Rect cell = b.Table.Header.GetChildAt(0)!.ScreenBounds;
        Float2 grip = new Float2(cell.X + 2.0f, cell.Y + (cell.Height * 0.5f));
        _ = b.D.InjectMouseDown(grip, MouseButton.Left);
        _ = b.D.InjectMouseMove(new Float2(grip.X - 30.0f, grip.Y));
        _ = b.D.InjectMouseUp(new Float2(grip.X - 30.0f, grip.Y), MouseButton.Left);
        Assert.True(Near(b.Table.GetColumnWidth(0), 280.0f));
    }
}
