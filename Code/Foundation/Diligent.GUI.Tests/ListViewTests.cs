using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// ListView: virtualization (only visible rows realized), single selection via mouse and keyboard,
/// wheel and scroll-into-view, reacting to model updates; and the item view's multi-selection.
///
/// ALL TEN CASES OF THE BEEF SUITE. Its ListBed and ItemViewFixtures are [ItemViewTests]'.
public class ListViewTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    /// Rows 0 and 5 are headers.
    private sealed class Sections : StringListModel
    {
        public override bool IsSelectable(ModelIndex index) =>
            (index.Row != 0) && (index.Row != 5);
    }

    [Fact]
    public void VirtualizesOnlyVisibleRowsAreRealized()
    {
        StringListModel model = ItemViewFixtures.Same(1000);
        ListBed m = new ListBed(model);

        // A 100px view of 20px rows: rows 0 to 4, and row 5 past its bottom edge: 5 in view and
        // one past the edge, not 1000.
        Assert.Equal(6, m.List.VisibleRowCount);
        Assert.Same(model, m.List.Model);
    }

    [Fact]
    public void ClickingARowSelectsItAndFiresTheCallback()
    {
        StringListModel model = ItemViewFixtures.Same(10);
        ListBed m = new ListBed(model);
        int selectedRow = -1;
        int calls = 0;
        m.List.SetOnSelectionChanged(i =>
        {
            selectedRow = i.Row;
            ++calls;
        });

        // Row 2 spans y in [40, 60); click it.
        SceneFixtures.Click(m.D, new Float2(50.0f, 50.0f));
        Assert.Equal(2, m.List.SelectedItem);
        Assert.Equal(2, selectedRow);
        Assert.Equal(1, calls);
        Assert.Equal(ModelIndex.Make(2), m.List.SelectedIndex);
    }

    [Fact]
    public void KeyboardNavigationMovesTheSelection()
    {
        StringListModel model = ItemViewFixtures.Same(10);
        ListBed m = new ListBed(model);
        m.List.RequestFocus();

        // Nothing selected: row 0.
        _ = m.D.InjectKeyDown((uint)KeyCode.Down);
        Assert.Equal(0, m.List.SelectedItem);
        _ = m.D.InjectKeyDown((uint)KeyCode.Down);
        _ = m.D.InjectKeyDown((uint)KeyCode.Down);
        Assert.Equal(2, m.List.SelectedItem);
        _ = m.D.InjectKeyDown((uint)KeyCode.Up);
        Assert.Equal(1, m.List.SelectedItem);
        _ = m.D.InjectKeyDown((uint)KeyCode.End);
        Assert.Equal(9, m.List.SelectedItem);
        _ = m.D.InjectKeyDown((uint)KeyCode.Home);
        Assert.Equal(0, m.List.SelectedItem);
    }

    [Fact]
    public void SelectingAFarRowScrollsItIntoView()
    {
        // Content 400, viewport 100: maxScroll 300.
        StringListModel model = ItemViewFixtures.Same(20);
        ListBed m = new ListBed(model);
        Assert.True(Near(m.List.ScrollOffset.Y, 0.0f));

        // Last row: bottom (400) less viewport (100) = 300.
        m.List.SelectedItem = 19;
        Assert.True(Near(m.List.ScrollOffset.Y, 300.0f));
        Assert.Equal(19, m.List.SelectedItem);
    }

    [Fact]
    public void WheelScrollsAndClamps()
    {
        StringListModel model = ItemViewFixtures.Same(20);
        ListBed m = new ListBed(model);

        // Down 3 rows.
        _ = m.D.InjectMouseWheel(new Float2(50.0f, 50.0f), new Float2(0.0f, -3.0f));
        Assert.True(Near(m.List.ScrollOffset.Y, 60.0f));

        // Clamps to maxScroll.
        _ = m.D.InjectMouseWheel(new Float2(50.0f, 50.0f), new Float2(0.0f, -100.0f));
        Assert.True(Near(m.List.ScrollOffset.Y, 300.0f));
    }

    [Fact]
    public void ReactsToModelUpdatesAndClampsAStaleSelection()
    {
        StringListModel model = ItemViewFixtures.Same(5);
        ListBed m = new ListBed(model);
        m.List.SelectedItem = 4;
        Assert.Equal(4, m.List.SelectedItem);

        // Notifies the view: selection 4 is now out of range.
        model.SetItems(["item", "item"]);
        Assert.Equal(-1, m.List.SelectedItem);

        model.AddItem("more");
        Assert.Equal(3, m.List.Model!.RowCount());
    }

    [Fact]
    public void CtrlClickTogglesItemsInMultiSelectionMode()
    {
        StringListModel model = ItemViewFixtures.Same(10);
        ListBed m = new ListBed(model, 20.0f, 120.0f);
        m.List.SelectionMode = SelectionMode.Multi;

        // Row 0 (plain).
        _ = m.D.InjectMouseDown(new Float2(10.0f, 10.0f), MouseButton.Left);
        _ = m.D.InjectMouseUp(new Float2(10.0f, 10.0f), MouseButton.Left);

        // Row 2 (ctrl).
        _ = m.D.InjectMouseDown(new Float2(10.0f, 50.0f), MouseButton.Left, Events.KeyModCtrl);
        _ = m.D.InjectMouseUp(new Float2(10.0f, 50.0f), MouseButton.Left, Events.KeyModCtrl);

        Assert.Equal(2, m.List.SelectionCount);
        Assert.True(m.List.IsItemSelected(0));
        Assert.True(m.List.IsItemSelected(2));

        // Ctrl-click an already-selected item removes it.
        _ = m.D.InjectMouseDown(new Float2(10.0f, 10.0f), MouseButton.Left, Events.KeyModCtrl);
        _ = m.D.InjectMouseUp(new Float2(10.0f, 10.0f), MouseButton.Left, Events.KeyModCtrl);
        Assert.False(m.List.IsItemSelected(0));
        Assert.Equal(1, m.List.SelectionCount);
    }

    [Fact]
    public void ShiftClickSelectsARangeFromTheAnchor()
    {
        StringListModel model = ItemViewFixtures.Same(10);
        ListBed m = new ListBed(model, 20.0f, 120.0f);
        m.List.SelectionMode = SelectionMode.Multi;

        // Row 0 anchors.
        _ = m.D.InjectMouseDown(new Float2(10.0f, 10.0f), MouseButton.Left);
        _ = m.D.InjectMouseUp(new Float2(10.0f, 10.0f), MouseButton.Left);

        // Row 3.
        _ = m.D.InjectMouseDown(new Float2(10.0f, 70.0f), MouseButton.Left, Events.KeyModShift);
        _ = m.D.InjectMouseUp(new Float2(10.0f, 70.0f), MouseButton.Left, Events.KeyModShift);

        // Rows 0, 1, 2, 3.
        Assert.Equal(4, m.List.SelectionCount);
        Assert.True(m.List.IsItemSelected(1));
        Assert.True(m.List.IsItemSelected(3));
    }

    [Fact]
    public void SingleSelectionModeIgnoresCtrlStaysSingle()
    {
        StringListModel model = ItemViewFixtures.Same(10);

        // The default SelectionMode.Single.
        ListBed m = new ListBed(model, 20.0f, 120.0f);
        SceneFixtures.Click(m.D, new Float2(10.0f, 10.0f));

        // Ctrl ignored.
        _ = m.D.InjectMouseDown(new Float2(10.0f, 50.0f), MouseButton.Left, Events.KeyModCtrl);
        _ = m.D.InjectMouseUp(new Float2(10.0f, 50.0f), MouseButton.Left, Events.KeyModCtrl);
        Assert.Equal(1, m.List.SelectionCount);
        Assert.Equal(2, m.List.SelectedItem);
    }

    [Fact]
    public void AnItemItsModelSaysMayNotBeSelectedASectionHeaderIsPassedOverByClicksKeysAndSelectAll()
    {
        Sections model = new Sections();
        for (int i = 0; i < 10; ++i)
        {
            model.AddItem("item");
        }

        ListBed m = new ListBed(model, 20.0f, 220.0f);
        int activated = 0;
        m.List.SetOnActivated(index => ++activated);

        // A click on a header selects nothing, and a second activates nothing.
        SceneFixtures.Click(m.D, new Float2(50.0f, 10.0f));
        SceneFixtures.Click(m.D, new Float2(50.0f, 10.0f));
        Assert.Equal(-1, m.List.SelectedItem);
        Assert.Equal(0, activated);

        m.List.RequestFocus();

        // Nothing selected: the first that may be, past the header.
        _ = m.D.InjectKeyDown((uint)KeyCode.Down);
        Assert.Equal(1, m.List.SelectedItem);
        m.List.SelectedItem = 4;

        // Over the header at 5.
        _ = m.D.InjectKeyDown((uint)KeyCode.Down);
        Assert.Equal(6, m.List.SelectedItem);
        _ = m.D.InjectKeyDown((uint)KeyCode.Up);
        Assert.Equal(4, m.List.SelectedItem);

        // The first that may be.
        _ = m.D.InjectKeyDown((uint)KeyCode.Home);
        Assert.Equal(1, m.List.SelectedItem);

        // Nothing before it: it stays.
        _ = m.D.InjectKeyDown((uint)KeyCode.Up);
        Assert.Equal(1, m.List.SelectedItem);

        m.List.SelectionModeName = "multi";
        m.List.SelectAll();
        Assert.False(m.List.IsItemSelected(0));
        Assert.False(m.List.IsItemSelected(5));
        Assert.True(m.List.IsItemSelected(9));
    }
}
