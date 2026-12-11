using System;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// ListBox tests: add and clear items, click and keyboard selection, the selection callback, and
/// scroll-into-view for an off-screen selection.
///
/// ALL SIX CASES OF THE BEEF SUITE.
public class ListBoxTests
{
    private static bool Near(float a, float b) => TextFixtures.Near(a, b);

    /// A new list `w` by `h` with 24-high rows, the last child of `root`.
    private static ListBox MakeList(Node root, float w, float h)
    {
        ListBox lb = new ListBox
        {
            Size = new Float2(w, h),
            ItemHeight = 24.0f,
        };

        root.AddChild(lb);
        return lb;
    }

    [Fact]
    public void AddCountGetClearItems()
    {
        ListBox lb = new ListBox
        {
            Size = new Float2(200.0f, 100.0f),
        };

        lb.AddItem("Alpha");
        lb.AddItem("Beta");
        lb.AddItem("Gamma");

        Assert.Equal(3, lb.ItemCount);
        Assert.True(lb.GetItem(1).SequenceEqual("Beta"));
        Assert.Equal(-1, lb.SelectedIndex);

        lb.Clear();
        Assert.Equal(0, lb.ItemCount);
        Assert.Equal(-1, lb.SelectedIndex);
    }

    [Fact]
    public void SetSelectedIndexHighlightsAndFiresTheCallbackOnlyOnChange()
    {
        ListBox lb = new ListBox
        {
            Size = new Float2(200.0f, 100.0f),
        };

        for (int i = 0; i < 5; i++)
        {
            lb.AddItem("item");
        }

        int changes = 0;
        int last = -99;
        lb.SetOnSelectionChanged(index =>
        {
            changes++;
            last = index;
        });

        lb.SelectedIndex = 2;
        Assert.Equal(2, lb.SelectedIndex);
        Assert.Equal(1, changes);
        Assert.Equal(2, last);

        // No change.
        lb.SelectedIndex = 2;
        Assert.Equal(1, changes);

        lb.SelectedIndex = 4;
        Assert.Equal(2, changes);
        Assert.Equal(4, last);

        // Out of range: ignored.
        lb.SelectedIndex = 99;
        Assert.Equal(4, lb.SelectedIndex);
    }

    [Fact]
    public void ClickingARowSelectsIt()
    {
        SceneRoot root = SceneFixtures.NewScene(300.0f, 300.0f);
        ListBox lb = MakeList(root, 200.0f, 100.0f);
        for (int i = 0; i < 10; i++)
        {
            lb.AddItem("row");
        }

        EventDispatcher d = root.EventDispatcher;

        // Row 2 spans y in [48, 72): click it.
        d.InjectMouseDown(new Float2(10.0f, 60.0f), MouseButton.Left);
        d.InjectMouseUp(new Float2(10.0f, 60.0f), MouseButton.Left);
        Assert.Equal(2, lb.SelectedIndex);
    }

    [Fact]
    public void KeyboardNavigationMovesTheSelection()
    {
        SceneRoot root = SceneFixtures.NewScene(300.0f, 300.0f);
        ListBox lb = MakeList(root, 200.0f, 100.0f);
        for (int i = 0; i < 6; i++)
        {
            lb.AddItem("row");
        }

        EventDispatcher d = root.EventDispatcher;
        lb.RequestFocus();

        // Minus one to 0.
        d.InjectKeyDown((uint)KeyCode.Down);
        Assert.Equal(0, lb.SelectedIndex);

        d.InjectKeyDown((uint)KeyCode.Down);
        Assert.Equal(1, lb.SelectedIndex);

        // To the last (5).
        d.InjectKeyDown((uint)KeyCode.End);
        Assert.Equal(5, lb.SelectedIndex);

        // Clamps at the last.
        d.InjectKeyDown((uint)KeyCode.Down);
        Assert.Equal(5, lb.SelectedIndex);

        d.InjectKeyDown((uint)KeyCode.Home);
        Assert.Equal(0, lb.SelectedIndex);

        // Clamps at 0.
        d.InjectKeyDown((uint)KeyCode.Up);
        Assert.Equal(0, lb.SelectedIndex);
    }

    [Fact]
    public void SelectingAnOffScreenRowScrollsItIntoView()
    {
        ListBox lb = new ListBox
        {
            // A viewport 100 tall.
            Size = new Float2(200.0f, 100.0f),
        };

        // Content 240 tall, a range of 140.
        for (int i = 0; i < 10; i++)
        {
            lb.AddItem("row");
        }

        Assert.True(Near(lb.ScrollOffset.Y, 0.0f));

        // Row 9 is [216, 240]: scrolled so its bottom hits the viewport's, 240 less 100.
        lb.SelectedIndex = 9;
        Assert.True(Near(lb.ScrollOffset.Y, 140.0f));

        // Back to the top.
        lb.SelectedIndex = 0;
        Assert.True(Near(lb.ScrollOffset.Y, 0.0f));
    }

    /// A row taken out by a script leaves the list, and the selection follows its row. It stayed
    /// listed after it was freed, and the next redraw or key reached it.
    [Fact]
    public void ARowTakenOutLeavesTheListAndTheSelectionFollowsItsRow()
    {
        ListBox lb = new ListBox
        {
            Size = new Float2(200.0f, 100.0f),
        };

        lb.AddItem("Alpha");
        lb.AddItem("Beta");
        lb.AddItem("Gamma");
        lb.SelectedIndex = 2;

        // As a script's destroy takes it out.
        lb.GetChildAt(1)!.RemoveFromParent();
        Assert.Equal(2, lb.ItemCount);
        Assert.True(lb.GetItem(1).SequenceEqual("Gamma"));

        // Gamma, still selected.
        Assert.Equal(1, lb.SelectedIndex);

        // The selected row.
        lb.GetChildAt(1)!.RemoveFromParent();
        Assert.Equal(1, lb.ItemCount);
        Assert.Equal(-1, lb.SelectedIndex);

        // Nothing freed is reached.
        lb.SelectedIndex = 0;
        Assert.Equal(0, lb.SelectedIndex);

        // Walks the rows again.
        lb.ItemHeight = 30.0f;
        Assert.Equal("Alpha", lb.ItemsText);
    }
}
