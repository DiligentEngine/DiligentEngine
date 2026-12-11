using System;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// An item view's items in the accessibility tree: each item that has a node (the rows made and a
/// page each side, the current and the selected) is a node of its own, in item order, under an id
/// that follows the item, saying where it stands among them all; the focus is the current item; a
/// screen reader's actions on an item run through its view.
///
/// ALL SIX CASES OF THE BEEF SUITE. [AccessibilityTreeTests] holds its AccessRecorder.
public class ItemAccessibilityTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    private static TimeSpan Frame => SceneFixtures.Seconds(1.0 / 60.0);

    /// A list of `count` items, ten rows of 20 in view, in a root 400 by 400.
    private sealed class ItemBed
    {
        public ItemBed(int count)
        {
            Model = ItemViewFixtures.Numbered(count);
            Root = SceneFixtures.NewScene(400.0f, 400.0f);
            List = new ListView
            {
                // Ten rows of 20.
                Size = new Float2(200.0f, 200.0f),
                RowHeight = 20.0f,
            };

            Root.AddChild(List);
            List.Model = Model;
            _ = Root.UpdateLayout();
        }

        public StringListModel Model { get; }

        public SceneRoot Root { get; }

        public ListView List { get; }

        public GUIContext Context => Root.Context;

        public static AccessNode? ListNode(AccessTreeUpdate tree)
        {
            foreach (AccessNode n in tree.Nodes)
            {
                if (n.Role == AccessRole.List)
                {
                    return n;
                }
            }

            return null;
        }

        public static AccessNode? ItemNode(AccessTreeUpdate tree, int position)
        {
            foreach (AccessNode n in tree.Nodes)
            {
                if ((n.Role == AccessRole.ListItem) && (n.PositionInSet == position))
                {
                    return n;
                }
            }

            return null;
        }

        /// The whole tree now.
        public AccessTreeUpdate Tree() => Context.BuildAccessTree(Root);
    }

    [Fact]
    public void AListOfAHundredThousandItemsSendsAFewDozenNodesEachKnowingItsPlaceAmongAll()
    {
        ItemBed bed = new ItemBed(100000);
        AccessTreeUpdate tree = bed.Tree();
        AccessNode? list = ItemBed.ListNode(tree);
        Assert.NotNull(list);
        Assert.True(list.Children.Count > 10);

        // The made rows and a page past them, not every item.
        Assert.True(list.Children.Count < 60);
        AccessNode? first = ItemBed.ItemNode(tree, 1);
        Assert.NotNull(first);
        Assert.Equal(list.Children[0], first.Id);
        Assert.Equal(100000, first.SetSize);
        Assert.Equal("item 0", first.Name);
        Assert.False(first.Has(Accessibility.AccessOffscreen));
        Assert.True(Near(first.Bounds.Height, 20.0f));

        // Past the rows made, within the page beyond: a node, off screen, its bounds estimated
        // below.
        AccessNode? below = ItemBed.ItemNode(tree, 15);
        Assert.NotNull(below);
        Assert.True(below.Has(Accessibility.AccessOffscreen));
        Assert.True(below.Bounds.Y > first.Bounds.Y + 200.0f);

        // The rows' own labels are no longer the list's children.
        foreach (ulong child in list.Children)
        {
            Assert.True(Accessibility.IsAccessItemId(child));
        }
    }

    [Fact]
    public void TheFocusIsTheCurrentItemEndReachesTheLastOfAHundredThousand()
    {
        ItemBed bed = new ItemBed(100000);
        AccessRecorder recorder = new AccessRecorder();
        bed.Context.AccessibilityBridge = recorder;
        try
        {
            bed.List.RequestFocus();
            bed.List.SelectedItem = 0;
            bed.Context.Update(Frame);
            Assert.NotEmpty(recorder.Updates);
            AccessNode? focused = recorder.Last(recorder.Updates[^1].Focus);
            Assert.NotNull(focused);
            Assert.Equal(AccessRole.ListItem, focused.Role);
            Assert.Equal(1, focused.PositionInSet);

            _ = bed.Root.EventDispatcher.InjectKeyDown((uint)KeyCode.End);
            _ = bed.Root.UpdateLayout();
            bed.Context.Update(Frame);
            focused = recorder.Last(recorder.Updates[^1].Focus);
            Assert.NotNull(focused);
            Assert.Equal(100000, focused.PositionInSet);
            Assert.Equal("item 99999", focused.Name);
            Assert.True(focused.Has(Accessibility.AccessSelected));
            Assert.True(focused.Has(Accessibility.AccessFocused));
            Assert.False(focused.Has(Accessibility.AccessOffscreen));
        }
        finally
        {
            bed.Context.AccessibilityBridge = null;
        }
    }

    [Fact]
    public void AnItemsIdFollowsItThroughScrollingAwayAndBackAndRowsInsertedAbove()
    {
        ItemBed bed = new ItemBed(1000);
        AccessTreeUpdate tree = bed.Tree();
        Assert.NotNull(ItemBed.ItemNode(tree, 5));
        ulong fifth = ItemBed.ItemNode(tree, 5)!.Id;
        bed.List.ScrollToItem(500);
        _ = bed.Root.UpdateLayout();
        tree = bed.Tree();

        // Far from the rows made: no node now.
        Assert.Null(ItemBed.ItemNode(tree, 5));
        bed.List.ScrollToItem(0);
        _ = bed.Root.UpdateLayout();
        tree = bed.Tree();
        Assert.NotNull(ItemBed.ItemNode(tree, 5));
        Assert.Equal(fifth, ItemBed.ItemNode(tree, 5)!.Id);
        bed.Model.InsertItem(0, "new");
        _ = bed.Root.UpdateLayout();
        tree = bed.Tree();
        AccessNode? moved = ItemBed.ItemNode(tree, 6);
        Assert.NotNull(moved);

        // The same item, a place further down.
        Assert.Equal(fifth, moved.Id);
        Assert.Equal("item 4", moved.Name);

        // Children in item order, whatever order the rows were made in.
        bed.List.ScrollToItem(300);
        _ = bed.Root.UpdateLayout();
        bed.List.ScrollToItem(290);
        _ = bed.Root.UpdateLayout();
        tree = bed.Tree();
        int last = 0;
        foreach (ulong child in ItemBed.ListNode(tree)!.Children)
        {
            AccessNode? item = tree.Find(child);
            Assert.NotNull(item);
            Assert.True(item.PositionInSet > last);
            last = item.PositionInSet;
        }
    }

    [Fact]
    public void AScreenReaderFocusesAnItemOffScreenScrollingToItARemovedItemRefuses()
    {
        ItemBed bed = new ItemBed(1000);
        AccessTreeUpdate tree = bed.Tree();
        AccessNode? below = ItemBed.ItemNode(tree, 16);
        Assert.NotNull(below);
        Assert.True(below.Has(Accessibility.AccessOffscreen));
        AccessActionRequest focus = new AccessActionRequest
        {
            Target = below.Id,
            Action = AccessAction.Focus,
        };

        Assert.True(bed.Context.RunAccessAction(focus));
        _ = bed.Root.UpdateLayout();
        Assert.True(bed.List.IsFocused);
        Assert.Equal(15, bed.List.CurrentItem);
        Assert.True(bed.List.IsItemSelected(15));

        // Made: scrolled into view.
        Assert.NotNull(bed.List.RowForItem(15));

        AccessTreeUpdate before = bed.Tree();
        Assert.NotNull(ItemBed.ItemNode(before, 3));
        ulong gone = ItemBed.ItemNode(before, 3)!.Id;

        // "item 2", then "item 3".
        bed.Model.RemoveItem(2);
        bed.Model.RemoveItem(2);
        _ = bed.Root.UpdateLayout();
        AccessActionRequest stale = new AccessActionRequest
        {
            Target = gone,
            Action = AccessAction.Focus,
        };

        Assert.False(bed.Context.RunAccessAction(stale));
    }

    [Fact]
    public void ATreesItemsSayTheirLevelAndPlaceAmongTheirSiblingsAndExpand()
    {
        ElementTypes.RegisterGuiElements();
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        MarkupLoader loader = new MarkupLoader(root.ElementSet!);
        Node? page = loader.LoadFromString(
            "<TreeView width=\"300\" height=\"300\" row-height=\"20\">\n"
            + "    <TreeItem text=\"Code\"><TreeItem text=\"GUI\"/><TreeItem text=\"VG\"/>"
            + "<TreeItem text=\"Fonts\"/></TreeItem>\n"
            + "    <TreeItem text=\"Data\"/>\n"
            + "</TreeView>");

        Assert.NotNull(page);
        TreeView? view = page as TreeView;
        Assert.NotNull(view);
        root.AddChild(view);
        _ = root.UpdateLayout();
        GUIContext gui = root.Context;

        static AccessNode? Find(AccessTreeUpdate t, string name)
        {
            foreach (AccessNode n in t.Nodes)
            {
                if ((n.Role == AccessRole.TreeItem) && (n.Name == name))
                {
                    return n;
                }
            }

            return null;
        }

        AccessTreeUpdate tree = gui.BuildAccessTree(root);
        AccessNode? code = Find(tree, "Code");
        Assert.NotNull(code);
        Assert.Equal(1, code.Level);
        Assert.Equal(1, code.PositionInSet);
        Assert.Equal(2, code.SetSize);
        Assert.True(code.Has(Accessibility.AccessCollapsed));
        Assert.True(code.Takes(AccessAction.Expand));

        // Closed: its children are not items.
        Assert.Null(Find(tree, "VG"));

        AccessActionRequest expand = new AccessActionRequest
        {
            Target = code.Id,
            Action = AccessAction.Expand,
        };

        Assert.True(gui.RunAccessAction(expand));
        _ = root.UpdateLayout();
        tree = gui.BuildAccessTree(root);
        AccessNode? vg = Find(tree, "VG");
        Assert.NotNull(vg);
        Assert.Equal(2, vg.Level);
        Assert.Equal(2, vg.PositionInSet);
        Assert.Equal(3, vg.SetSize);
        Assert.True(Find(tree, "Code")!.Has(Accessibility.AccessExpanded));
    }

    [Fact]
    public void ATablesRowsSayTheirIndexTheTableItsRowsAndColumns()
    {
        // First: it outlives the view that registers with it.
        TableModel model = new TableModel();
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        model.SetColumns(["Name", "Age", "City"]);
        for (int i = 0; i < 40; ++i)
        {
            model.AddRow(
                [new Variant("Person"), new Variant((long)(20 + i)), new Variant("Town")]);
        }

        TableView table = new TableView
        {
            Size = new Float2(300.0f, 200.0f),
            RowHeight = 24.0f,
        };

        root.AddChild(table);
        table.Model = model;
        _ = root.UpdateLayout();
        AccessTreeUpdate tree = root.Context.BuildAccessTree(root);
        AccessNode? tableNode = null;
        AccessNode? third = null;
        foreach (AccessNode n in tree.Nodes)
        {
            if (n.Role == AccessRole.Table)
            {
                tableNode = n;
            }

            if ((n.Role == AccessRole.Row) && (n.RowIndex == 3))
            {
                third = n;
            }
        }

        Assert.NotNull(tableNode);
        Assert.Equal(40, tableNode.RowCount);
        Assert.Equal(3, tableNode.ColumnCount);
        Assert.NotNull(third);
        Assert.Equal(40, third.SetSize);
    }
}
