using System;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// The combo box: its items, opening and closing the dropdown popup, picking an item through the
/// dropdown, and dismissal (an outside click or Escape) through the dispatcher's popups.
///
/// ALL NINE CASES OF THE BEEF SUITE.
public class ComboBoxTests
{
    private static bool Near(float a, float b) => TextFixtures.Near(a, b);

    /// A combo box of Red, Green and Blue, 120 by 26, the last child of `root`.
    private static ComboBox MakeCombo(SceneRoot root)
    {
        ComboBox cb = new ComboBox
        {
            Size = new Float2(120.0f, 26.0f),
        };

        cb.SetItemHeight(24.0f);
        cb.AddItem("Red");
        cb.AddItem("Green");
        cb.AddItem("Blue");
        root.AddChild(cb);
        return cb;
    }

    [Fact]
    public void ItemManagementAndSelection()
    {
        ComboBox cb = new ComboBox();
        cb.AddItem("One");
        cb.AddItem("Two");
        Assert.Equal(2, cb.ItemCount);
        Assert.Equal(-1, cb.SelectedIndex);

        int changes = 0;
        cb.SetOnSelectionChanged(index => changes++);
        cb.SelectedIndex = 1;
        Assert.Equal(1, cb.SelectedIndex);
        Assert.True(cb.SelectedText.SequenceEqual("Two"));
        Assert.Equal(1, changes);

        // No change.
        cb.SelectedIndex = 1;
        Assert.Equal(1, changes);
    }

    [Fact]
    public void MinusOneSelectsNoneAndItsPlaceholderShows()
    {
        ComboBox cb = new ComboBox();
        cb.AddItem("One");
        cb.AddItem("Two");
        cb.Placeholder = "Mixed";
        cb.SelectedIndex = 1;

        int changes = 0;
        int last = 0;
        cb.SetOnSelectionChanged(index =>
        {
            changes++;
            last = index;
        });

        cb.SelectedIndex = -1;
        Assert.Equal(-1, cb.SelectedIndex);
        Assert.Equal(0, cb.SelectedText.Length);
        Assert.Equal(1, changes);
        Assert.Equal(-1, last);

        // Not an index: nothing.
        cb.SelectedIndex = -2;
        Assert.Equal(1, changes);
    }

    [Fact]
    public void ClickOpensTheDropdownItRegistersAsTheDispatcherPopup()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        ComboBox cb = MakeCombo(root);
        EventDispatcher d = root.EventDispatcher;

        Assert.False(cb.IsOpen);
        Assert.Equal(0, d.PopupCount);

        // Click the combo (a press and a release on it).
        d.InjectMouseDown(new Float2(20.0f, 13.0f), MouseButton.Left);
        d.InjectMouseUp(new Float2(20.0f, 13.0f), MouseButton.Left);
        Assert.True(cb.IsOpen);

        // The dropdown is the open popup.
        Assert.Same(cb.Dropdown, d.TopPopup);

        // The combo box's child while open.
        Assert.Same(cb, cb.Dropdown!.Parent);
    }

    [Fact]
    public void ClickingADropdownRowSelectsItAndCloses()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        ComboBox cb = MakeCombo(root);
        EventDispatcher d = root.EventDispatcher;

        d.InjectMouseDown(new Float2(20.0f, 13.0f), MouseButton.Left);
        d.InjectMouseUp(new Float2(20.0f, 13.0f), MouseButton.Left);
        Assert.True(cb.IsOpen);

        // The dropdown sits just below the combo (which is 26 tall at y = 0), so row 1 (Green)
        // spans y in [26 + 24, 26 + 48), which is [50, 74).
        d.InjectMouseDown(new Float2(20.0f, 60.0f), MouseButton.Left);
        d.InjectMouseUp(new Float2(20.0f, 60.0f), MouseButton.Left);
        Assert.Equal(1, cb.SelectedIndex);
        Assert.True(cb.SelectedText.SequenceEqual("Green"));
        Assert.False(cb.IsOpen);
        Assert.Equal(0, root.EventDispatcher.PopupCount);
    }

    [Fact]
    public void ClickingOutsideDismissesTheDropdown()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        ComboBox cb = MakeCombo(root);
        EventDispatcher d = root.EventDispatcher;

        d.InjectMouseDown(new Float2(20.0f, 13.0f), MouseButton.Left);
        d.InjectMouseUp(new Float2(20.0f, 13.0f), MouseButton.Left);
        Assert.True(cb.IsOpen);

        // A press far away from the combo and its dropdown dismisses it.
        d.InjectMouseDown(new Float2(350.0f, 350.0f), MouseButton.Left);
        Assert.False(cb.IsOpen);
        Assert.Equal(0, d.PopupCount);
    }

    [Fact]
    public void EscapeDismissesTheDropdown()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        ComboBox cb = MakeCombo(root);
        EventDispatcher d = root.EventDispatcher;

        d.InjectMouseDown(new Float2(20.0f, 13.0f), MouseButton.Left);
        d.InjectMouseUp(new Float2(20.0f, 13.0f), MouseButton.Left);
        Assert.True(cb.IsOpen);

        d.InjectKeyDown((uint)KeyCode.Escape);
        Assert.False(cb.IsOpen);
        Assert.Equal(0, d.PopupCount);
    }

    [Fact]
    public void TheDropdownOpensBelowTheBoxAtADisplayScale()
    {
        SceneRoot root = SceneFixtures.NewScene();

        // Device pixels are twice the root's units.
        root.DisplayScale = 2.0f;
        root.Size = new Float2(300.0f, 300.0f);
        ComboBox cb = MakeCombo(root);
        cb.Position = new Float2(10.0f, 20.0f);
        EventDispatcher d = root.EventDispatcher;

        // Device pixels, inside the box.
        d.InjectMouseDown(new Float2(60.0f, 60.0f), MouseButton.Left);
        d.InjectMouseUp(new Float2(60.0f, 60.0f), MouseButton.Left);
        Assert.True(cb.IsOpen);
        Assert.NotNull(d.TopPopup);
        Assert.True(Near(d.TopPopup.Position.X, 10.0f));

        // The box's bottom, in root units.
        Assert.True(Near(d.TopPopup.Position.Y, 46.0f));
    }

    [Fact]
    public void NewItemsDropTheOldSelectionsTextTheSelectionBindsAndAPickReportsAChange()
    {
        ComboBox cb = new ComboBox
        {
            ItemsText = "Low|High",
            SelectedIndex = 1,
        };

        Assert.True(cb.SelectedText.SequenceEqual("High"));
        cb.ItemsText = "A|B|C";
        Assert.Equal(-1, cb.SelectedIndex);
        Assert.Equal(0, cb.SelectedText.Length);

        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        ComboBox combo = MakeCombo(root);
        DataModel data = root.Context.Data;
        _ = data.Set("pick", 1);
        Assert.True(combo.BindData("selected", root.Context.Data, "pick"));
        root.Context.Update(SceneFixtures.Seconds(1.0 / 60.0));

        // The data's.
        Assert.Equal(1, combo.SelectedIndex);

        int changes = 0;
        _ = combo.AddEventListener(EventType.Changed, e => changes++);
        combo.SelectByUser(2);
        root.Context.Update(SceneFixtures.Seconds(1.0 / 60.0));
        Assert.Equal(1, changes);

        object? back = data.Get("pick");

        // Written back.
        Assert.Equal(2, Assert.IsType<int>(back));

        combo.SelectedIndex = 0;

        // Code's change is no user's.
        Assert.Equal(1, changes);
    }

    [Fact]
    public void TheDropdownIsAsTallAsItsRowsWithItsOwnPaddingAndBorderSoItDoesNotScroll()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        ComboBox cb = MakeCombo(root);
        root.UpdateLayout();
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(styles,
            "combobox > listbox { padding: 4px; border: 1px solid #888888; }");

        EventDispatcher d = root.EventDispatcher;
        d.InjectMouseDown(new Float2(10.0f, 10.0f), MouseButton.Left);
        d.InjectMouseUp(new Float2(10.0f, 10.0f), MouseButton.Left);
        Assert.True(cb.IsOpen);
        styles.ApplyTree(root);
        root.UpdateLayout();

        ListBox? list = cb.Dropdown;
        Assert.NotNull(list);
        float rows = 3.0f * list.ItemHeight;
        Assert.True(Near(list.Size.X, 120.0f));

        // Its rows, 4 plus 1 above and below.
        Assert.True(Near(list.Size.Y, rows + 10.0f));
    }
}
