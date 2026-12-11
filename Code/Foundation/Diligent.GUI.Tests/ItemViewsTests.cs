using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// The item views beyond what their own tests show: a range and every item picked from the keys, a
/// tree walked by its arrows, a table's cell edited in place into its model's column, rows
/// following removals and moves, an item activated by a screen reader, which widgets a screen
/// reader may press, a node described alone, and each view built by its tag with its properties set
/// by their CSS names.
///
/// ALL EIGHT CASES OF THE BEEF SUITE. Its ListBed and ItemViewFixtures are [ItemViewTests]'.
public class ItemViewsTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    [Fact]
    public void TheKeysSelectARangeWithShiftEveryItemWithCtrlAAndPickOneWithCtrlSpace()
    {
        StringListModel model = ItemViewFixtures.Numbered(10);
        ListBed m = new ListBed(model, 20.0f, 120.0f);
        m.List.SelectionMode = SelectionMode.Multi;
        m.List.RequestFocus();

        // Nothing selected: row 0, the anchor.
        _ = m.D.InjectKeyDown((uint)KeyCode.Down);
        Assert.Equal(0, m.List.SelectedItem);
        _ = m.D.InjectKeyDown((uint)KeyCode.Down, Events.KeyModShift);

        // 0 to 2.
        _ = m.D.InjectKeyDown((uint)KeyCode.Down, Events.KeyModShift);
        Assert.Equal(3, m.List.SelectionCount);
        Assert.Equal(2, m.List.SelectedItem);
        Assert.True(m.List.IsItemSelected(1));

        // Ctrl moves the keyboard alone: row 3 is current, not selected.
        _ = m.D.InjectKeyDown((uint)KeyCode.Down, Events.KeyModCtrl);
        Assert.Equal(3, m.List.CurrentItem);
        Assert.Equal(3, m.List.SelectionCount);
        Assert.Equal(-1, m.List.SelectedItem);

        // Ctrl+Space picks it, beside the range.
        _ = m.D.InjectKeyDown((uint)KeyCode.Space, Events.KeyModCtrl);
        Assert.Equal(4, m.List.SelectionCount);
        Assert.Equal(3, m.List.SelectedItem);

        // Ctrl+A: every item.
        _ = m.D.InjectKeyDown((uint)KeyCode.A, Events.KeyModCtrl);
        Assert.Equal(10, m.List.SelectionCount);
        List<ulong> ids = [];
        m.List.GetSelectedIds(ids);
        Assert.Equal(10, ids.Count);
    }

    [Fact]
    public void ATreesArrowsGoIntoAnOpenNodeAndBackToItsParentClosingANodeSelectsIt()
    {
        // A [A1 [A1x], A2], B.
        TreeModel model = new TreeModel();
        int a = model.AddNode(TreeModel.Root, "A");
        _ = model.AddNode(TreeModel.Root, "B");
        int a1 = model.AddNode(a, "A1");
        _ = model.AddNode(a, "A2");
        _ = model.AddNode(a1, "A1x");
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        TreeView tree = new TreeView
        {
            Size = new Float2(260.0f, 300.0f),
            RowHeight = 20.0f,
        };

        root.AddChild(tree);
        tree.Model = model;
        _ = root.UpdateLayout();
        EventDispatcher d = root.EventDispatcher;
        tree.RequestFocus();

        // A.
        tree.SelectedItem = 0;

        // Opens A: A, A1, A2, B.
        _ = d.InjectKeyDown((uint)KeyCode.Right);
        Assert.True(tree.IsItemExpanded(0));
        Assert.Equal(0, tree.SelectedItem);

        // Open already: into its first child, A1.
        _ = d.InjectKeyDown((uint)KeyCode.Right);
        Assert.Equal(1, tree.SelectedItem);

        // A1 closed: back to its parent, A.
        _ = d.InjectKeyDown((uint)KeyCode.Left);
        Assert.Equal(0, tree.SelectedItem);
        _ = d.InjectKeyDown((uint)KeyCode.Right);

        // A1 opened: A, A1, A1x, A2, B.
        _ = d.InjectKeyDown((uint)KeyCode.Right);
        Assert.True(tree.IsItemExpanded(1));
        Assert.Equal(5, tree.VisibleRowCount);

        // Into A1x.
        _ = d.InjectKeyDown((uint)KeyCode.Right);
        Assert.Equal(2, tree.SelectedItem);
        Assert.Equal(2, tree.ItemDepth(2));

        // Closing A while the keyboard is on A1x, under it: A is selected.
        tree.CollapseItem(0);
        Assert.Equal(0, tree.SelectedItem);
        Assert.Equal(2, tree.VisibleRowCount);

        // Expansion by id survives the closing of what holds it.
        Assert.True(tree.IsIdExpanded((ulong)a1));
    }

    [Fact]
    public void ATablesCellEditedInPlaceCommitsToItsColumnInTheModel()
    {
        TableModel model = new TableModel();
        model.SetColumns(["Name", "Age"]);
        for (int i = 0; i < 3; ++i)
        {
            model.AddRow([new Variant("Person"), new Variant((long)(20 + i))]);
        }

        model.Editable = true;
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        TableView table = new TableView
        {
            Size = new Float2(300.0f, 200.0f),
            RowHeight = 24.0f,
        };

        root.AddChild(table);
        table.Model = model;
        _ = root.UpdateLayout();

        // Row 1's age.
        Assert.True(table.BeginEdit(1, 1));
        TextField? editor = table.Editor;
        Assert.NotNull(editor);
        Assert.Same(table.RowForItem(1), editor.Parent);
        Assert.Equal("21", editor.Text);

        // Over its column: the second of two 150 wide.
        Assert.True(Near(editor.Position.X, 150.0f));
        Assert.True(Near(editor.Size.X, 150.0f));
        editor.Text = "33";
        _ = root.EventDispatcher.InjectKeyDown((uint)KeyCode.Return);
        Assert.False(table.IsEditing);

        // A number column keeps numbers.
        Assert.Equal(VariantType.Int, model.Cell(1, 1).Kind);
        Assert.Equal(33, model.Cell(1, 1).AsInt);
        Assert.Equal("Person", model.Cell(1, 0).AsString);
        _ = root.UpdateLayout();
        TableRowContent? content = table.RowForItem(1)!.Content as TableRowContent;
        Assert.NotNull(content);
        Assert.Equal("33", content.CellAt(1)!.Text);

        // A value the model refuses (a word for a number) keeps it editing, marked invalid.
        Assert.True(table.BeginEdit(2, 1));
        editor.Text = "old";
        _ = root.EventDispatcher.InjectKeyDown((uint)KeyCode.Return);
        Assert.True(table.IsEditing);
        Assert.True(editor.HasClass("invalid"));
        Assert.Equal(22, model.Cell(2, 1).AsInt);
        Assert.True(table.EndEdit(false));
        Assert.False(table.IsEditing);
    }

    [Fact]
    public void RowsFollowRemovalsAndMovesTheirTextAndTheSelectionWithThem()
    {
        StringListModel model = ItemViewFixtures.Numbered(10);
        ListBed m = new ListBed(model);

        // "item 5".
        m.List.SelectedItem = 5;
        model.RemoveItem(0);
        m.Layout();
        Assert.Equal(4, m.List.SelectedItem);
        Assert.Equal("item 1", ((Label)m.List.RowForItem(0)!.Content!).Text);
        Assert.True(m.List.RowForItem(4)!.IsSelected);

        // "item 9" first.
        model.MoveItem(8, 0);
        m.Layout();
        Assert.Equal("item 9", ((Label)m.List.RowForItem(0)!.Content!).Text);
        Assert.Equal("item 1", ((Label)m.List.RowForItem(1)!.Content!).Text);
        Assert.Equal(5, m.List.SelectedItem);
        Assert.True(m.List.RowForItem(5)!.IsSelected);
        Assert.False(m.List.RowForItem(4)!.IsSelected);

        // A changed row is filled again where it is.
        model.SetItem(2, "changed");
        m.Layout();
        Assert.Equal("changed", ((Label)m.List.RowForItem(2)!.Content!).Text);
    }

    [Fact]
    public void AScreenReaderActivatesAnItemThroughItsViewNotOneOfADisabledView()
    {
        StringListModel model = ItemViewFixtures.Numbered(10);
        ListBed m = new ListBed(model);
        int activated = -1;
        _ = m.List.AddEventListener(
            EventType.ItemActivate, e => activated = ((ItemEvent)e).Item);

        AccessTreeUpdate tree = m.Root.Context.BuildAccessTree(m.Root);
        AccessNode? third = null;
        foreach (AccessNode n in tree.Nodes)
        {
            if ((n.Role == AccessRole.ListItem) && (n.PositionInSet == 3))
            {
                third = n;
            }
        }

        Assert.NotNull(third);
        Assert.Equal("item 2", third.Name);
        Assert.True(third.Takes(AccessAction.Activate));
        Assert.False(third.Has(Accessibility.AccessSelected));
        AccessActionRequest request = new AccessActionRequest
        {
            Target = third.Id,
            Action = AccessAction.Activate,
        };

        Assert.True(m.Root.Context.RunAccessAction(request));
        Assert.Equal(2, activated);

        // A list item takes no expanding.
        request.Action = AccessAction.Expand;
        Assert.False(m.Root.Context.RunAccessAction(request));

        activated = -1;
        m.List.Enabled = false;
        request.Action = AccessAction.Activate;
        Assert.False(m.Root.Context.RunAccessAction(request));
        Assert.Equal(-1, activated);
        AccessNode again = new AccessNode();
        Assert.True(m.Root.Context.DescribeAccess(m.List, again));
        Assert.Equal(AccessRole.List, again.Role);
        Assert.True(again.Has(Accessibility.AccessDisabled));
    }

    [Fact]
    public void AButtonsKindOfWidgetAScreenReaderMayPressALabelsItMayNot()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        Button button = new Button();
        CheckBox check = new CheckBox();
        ColorSwatch swatch = new ColorSwatch();
        ComboBox combo = new ComboBox();
        MenuItem item = new MenuItem();
        Label label = new Label();
        Slider slider = new Slider();
        UIWidget[] widgets = [button, check, swatch, combo, item, label, slider];
        foreach (UIWidget w in widgets)
        {
            root.AddChild(w);
        }

        Assert.True(button.AccessActivates);
        Assert.True(check.AccessActivates);
        Assert.True(swatch.AccessActivates);
        Assert.True(combo.AccessActivates);
        Assert.True(item.AccessActivates);
        Assert.False(label.AccessActivates);
        Assert.False(slider.AccessActivates);
        GUIContext gui = root.Context;
        foreach (UIWidget w in widgets)
        {
            AccessNode described = new AccessNode();
            Assert.True(gui.DescribeAccess(w, described));
            Assert.Equal(w.AccessActivates, described.Takes(AccessAction.Activate));
        }

        // Disabled, a button takes it no more.
        button.Enabled = false;
        AccessNode disabled = new AccessNode();
        Assert.True(gui.DescribeAccess(button, disabled));
        Assert.False(disabled.Takes(AccessAction.Activate));
    }

    [Fact]
    public void ANodeIsDescribedAloneItsOwnNodeAndNoneForALeafsPartOrAHiddenOne()
    {
        Node? bed = MarkupFixtures.Load(
            "<Panel><Button id=\"ok\" text=\"OK\"/>"
            + "<Label id=\"gone\" text=\"x\" aria-hidden=\"true\"/></Panel>");

        Assert.NotNull(bed);
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        root.AddChild(bed);
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(styles, "");
        styles.ApplyTree(root);
        _ = root.UpdateLayout();
        GUIContext gui = root.Context;
        Node? ok = MarkupFixtures.Find(root, "ok");
        Assert.NotNull(ok);
        AccessNode described = new AccessNode();
        Assert.True(gui.DescribeAccess(ok, described));
        Assert.Equal(AccessRole.Button, described.Role);
        Assert.Equal("OK", described.Name);
        Assert.Same(ok, gui.ResolveAccessId(described.Id));

        // The button's label is its part: no node of its own.
        Node? part = null;
        for (int i = 0; i < ok.ChildCount; ++i)
        {
            if (ok.GetChildAt(i) is Label)
            {
                part = ok.GetChildAt(i);
            }
        }

        Assert.NotNull(part);
        Assert.False(gui.DescribeAccess(part, new AccessNode()));

        // Hidden from screen readers: none; the panel, with no role: none.
        Assert.False(gui.DescribeAccess(MarkupFixtures.Find(root, "gone")!, new AccessNode()));
        Assert.False(gui.DescribeAccess(bed, new AccessNode()));

        // Out of every GUI: none.
        Label loose = new Label();
        Assert.False(gui.DescribeAccess(loose, new AccessNode()));
    }

    [Fact]
    public void EachViewIsBuiltByItsTagItsPropertiesSetByTheirCssNames()
    {
        ElementTypes.RegisterGuiElements();
        string[] tags = ["ListView", "TreeView", "TreeItem", "TableView", "TableItem"];
        foreach (string tag in tags)
        {
            GuiTypeInfo? type = ElementTypes.Find(tag);
            Assert.True(type != null, tag);
            Assert.True(type.CanCreate, tag);
        }

        Node? made = MarkupFixtures.Load(
            "<ListView selection-mode=\"multi\" layout=\"grid\" cell-width=\"50\""
            + " cell-height=\"40\" row-height=\"0\" estimated-row-height=\"30\""
            + " row-type-column=\"Kind\" items=\"a|b|c\"/>");

        Assert.NotNull(made);
        ListView? list = made as ListView;
        Assert.NotNull(list);
        Assert.Equal(SelectionMode.Multi, list.SelectionMode);
        Assert.Equal(ItemLayout.Grid, list.LayoutMode);
        Assert.True(Near(list.CellWidth, 50.0f));
        Assert.True(Near(list.CellHeight, 40.0f));
        Assert.True(Near(list.RowHeight, 0.0f));
        Assert.True(Near(list.EstimatedRowHeight, 30.0f));
        Assert.Equal("Kind", list.RowTypeColumn);
        Assert.Equal("a|b|c", list.ItemsText);
        Assert.Equal(-1, list.SelectedItem);
        Assert.Equal("list", list.AccessRoleName);

        // A binding to `selected` writes back: the user picks.
        GuiPropertyInfo? selected = ListView.StaticGuiType.FindCss("selected");
        Assert.NotNull(selected);
        Assert.True(selected.IsTwoWay);
        Assert.True(selected.Set(list, 2));
        Assert.Equal(2, list.SelectedItem);

        Node? tableMade = MarkupFixtures.Load(
            "<TableView columns=\"A|B\" column-widths=\"40px 25%\" editable=\"true\"/>");

        Assert.NotNull(tableMade);
        TableView? table = tableMade as TableView;
        Assert.NotNull(table);
        Assert.Equal("A|B", table.ColumnsText);
        Assert.Equal("40px 25%", table.ColumnWidthsText);
        Assert.True(table.Editable);
        Assert.Equal(2, table.ColumnCount);
        Assert.Equal("table", table.AccessRoleName);

        Node? treeMade = MarkupFixtures.Load(
            "<TreeView><TreeItem text=\"Only\" expanded=\"true\">"
            + "<TreeItem text=\"Child\"/></TreeItem></TreeView>");

        Assert.NotNull(treeMade);
        TreeView? tree = treeMade as TreeView;
        Assert.NotNull(tree);
        Assert.Equal("tree", tree.AccessRoleName);
        Assert.True(tree.IsItemExpanded(0));
        Assert.Equal(2, tree.GetItemCount());
        StringBuilder text = new StringBuilder();
        tree.GetItemText(1, text);
        Assert.Equal("Child", text.ToString());
        Assert.NotNull(TreeItem.StaticGuiType.FindCss("expanded"));
        Assert.NotNull(TableItem.StaticGuiType.Find("cells"));
    }
}
