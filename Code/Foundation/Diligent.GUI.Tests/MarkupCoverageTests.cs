using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// Markup coverage: every control is a markup element. The data views take their data from markup
/// (a tree's nested items, a table's columns and rows), a scroll bar is a range like the slider,
/// and a message box waits in its page until a script shows it.
///
/// ALL FIVE CASES OF THE BEEF SUITE.
public class MarkupCoverageTests
{
    private static bool Near(double a, double b) => System.Math.Abs(a - b) < 1e-5;

    [Fact]
    public void EveryControlIsAnElement()
    {
        string[] controls =
        [
            "<Label/>", "<Button/>", "<CheckBox/>", "<RadioButton/>", "<ToggleSwitch/>",
            "<Slider/>", "<ScrollBar/>", "<ProgressBar/>", "<NumberField/>", "<TextField/>",
            "<TextArea/>", "<EditableLabel/>", "<RichText/>", "<Image/>", "<Separator/>",
            "<Spacer/>", "<Panel/>", "<ScrollView/>", "<Expander/>", "<ComboBox/>", "<ListBox/>",
            "<TabBar/>", "<TabView/>", "<Menu/>", "<MenuBar/>", "<Window/>", "<MessageBox/>",
            "<ListView/>", "<TreeView/>", "<TableView/>",
        ];

        foreach (string markup in controls)
        {
            Assert.True(MarkupFixtures.Load(markup) != null, markup);
        }
    }

    [Fact]
    public void AScrollBarIsARangeWithAnOrientationAndAPage()
    {
        Node? tree = MarkupFixtures.Load(
            "<ScrollBar orientation=\"vertical\" min=\"0\" max=\"100\" page=\"25\" value=\"40\"/>");

        Assert.NotNull(tree);
        ScrollBar? bar = tree as ScrollBar;
        Assert.NotNull(bar);
        Assert.Equal(Orientation.Vertical, bar.Orientation);
        Assert.True(Near(bar.Page, 25.0));
        Assert.True(Near(bar.Value, 40.0));
    }

    [Fact]
    public void AMessageBoxWaitsUnseenInItsPageIsShownModalAndGoesBackAnswered()
    {
        SceneRoot root = SceneFixtures.NewScene(800.0f, 600.0f);
        Node? page = MarkupFixtures.Load(
            "<Panel><Label text=\"before\"/>"
            + "<MessageBox id=\"ask\" title=\"Delete?\" text=\"It cannot be undone.\""
            + " buttons=\"ok-cancel\"/><Label text=\"after\"/></Panel>");

        Assert.NotNull(page);
        root.AddChild(page);
        _ = root.UpdateLayout();
        MessageBox? box = page.GetChildAt(1) as MessageBox;
        Assert.NotNull(box);
        Assert.False(box.Displayed);
        Assert.Equal("It cannot be undone.", box.Message);
        Assert.Equal(2, box.ButtonCount);

        int changes = 0;
        _ = box.AddEventListener(EventType.Changed, e => ++changes);
        Assert.True(box.Show());
        Assert.True(box.IsOpen);
        Assert.True(box.IsModal);
        Assert.True(box.Displayed);
        Assert.NotSame(page, box.Parent);

        // Escape answers with the leftmost button (Cancel).
        _ = root.EventDispatcher.InjectKeyDown((uint)KeyCode.Escape);
        Assert.False(box.IsOpen);
        Assert.Equal("cancel", box.ResultName);
        Assert.Equal(1, changes);

        // Back in its place, unseen, ready to be shown again.
        Assert.Same(page, box.Parent);
        Assert.Equal(1, page.GetChildIndex(box));
        Assert.False(box.Displayed);
        Assert.True(box.Show());
        Assert.True(box.IsOpen);
    }

    [Fact]
    public void ATreeViewsNestedItemsBecomeItsModelOpenWhereTheySay()
    {
        Node? tree = MarkupFixtures.Load(
            "<TreeView>\n"
            + "    <TreeItem text=\"Code\" expanded=\"true\">\n"
            + "        <TreeItem text=\"GUI\"/>\n"
            + "        <TreeItem text=\"Foundation\"><TreeItem text=\"VG\"/></TreeItem>\n"
            + "    </TreeItem>\n"
            + "    <TreeItem text=\"Data\"/>\n"
            + "</TreeView>");

        Assert.NotNull(tree);
        TreeView? view = tree as TreeView;
        Assert.NotNull(view);
        Assert.NotNull(view.Model);

        // Code, Data.
        Assert.Equal(2, view.Model.RowCount());
        Assert.True(view.IsItemExpanded(0));

        // GUI, under the open Code.
        Assert.Equal(1, view.ItemDepth(1));

        // Foundation, closed.
        Assert.False(view.IsItemExpanded(2));
        Assert.Equal("Data", view.Model.Data(view.Model.Index(1)).ToString());
    }

    [Fact]
    public void ATableViewsColumnsAndRowsBecomeAModelBehindASortingProxy()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        Node? tree = MarkupFixtures.Load(
            "<TableView width=\"300\" height=\"200\" columns=\"Name|Score|Rate\""
            + " column-widths=\"50% auto\" editable=\"true\">\n"
            + "    <TableItem cells=\"Ada|42|0.5\"/>\n"
            + "    <TableItem cells=\"Bo|7|1.25\"/>\n"
            + "    <TableItem cells=\"Cara|100|-2\"/>\n"
            + "</TableView>");

        Assert.NotNull(tree);
        TableView? table = tree as TableView;
        Assert.NotNull(table);
        root.AddChild(table);
        _ = root.UpdateLayout();
        IModel? model = table.Model;
        Assert.NotNull(model);
        Assert.Equal(3, model.ColumnCount());
        Assert.Equal(3, model.RowCount());
        Assert.Equal("Name|Score|Rate", table.ColumnsText);
        Assert.Equal(VariantType.Int, model.Data(ModelIndex.Make(0, 1)).Kind);
        Assert.Equal(VariantType.Float, model.Data(ModelIndex.Make(1, 2)).Kind);
        Assert.Equal(VariantType.Int, model.Data(ModelIndex.Make(2, 2)).Kind);
        Assert.True(NodeFixtures.Near(table.GetColumnWidth(0), 150.0f));
        Assert.True(table.Editable);
        Assert.True(model.IsEditable(ModelIndex.Make(0, 0)));

        // Its header sorts by value (100 after 42, not before).
        SceneFixtures.Click(root.EventDispatcher, new Float2(180.0f, 13.0f));
        Assert.Equal(1, table.SortColumn);
        Assert.Equal(100, model.Data(ModelIndex.Make(2, 1)).AsInt);
    }
}
