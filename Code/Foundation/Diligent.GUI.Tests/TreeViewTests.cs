using Diligent.Core;
using Diligent.Fonts.TrueType;
using Xunit;

using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.Tests;

// TreeModel + TreeView tests: hierarchical navigation (RowCount(parent)/Index/ParentIndex/
// HasChildren), and a TreeView that flattens visible nodes, expands/collapses (arrow click +
// keyboard), and remaps selection by node id across re-flattening.

/// A tree model's navigation, and the TreeView over it.
///
/// ALL FOURTEEN CASES OF THE BEEF SUITE.
public class TreeViewTests
{
    /// Tree: A [A1 [A1x], A2], B; and a tree view 260 by 300 over it (tall enough to realise every
    /// visible row) in a root 400 by 400.
    private sealed class Bed
    {
        public Bed()
        {
            A = Model.AddNode(TreeModel.Root, "A");
            B = Model.AddNode(TreeModel.Root, "B");
            A1 = Model.AddNode(A, "A1");
            A2 = Model.AddNode(A, "A2");
            A1x = Model.AddNode(A1, "A1x");
            Tree = MountTree(Model, out SceneRoot root);
            Root = root;
        }

        public TreeModel Model { get; } = new TreeModel();

        public SceneRoot Root { get; }

        public TreeView Tree { get; }

        public int A { get; }

        public int B { get; }

        public int A1 { get; }

        public int A2 { get; }

        public int A1x { get; }

        public EventDispatcher D => Root.EventDispatcher;
    }

    /// A tree view 260 by 300 over `model` (tall enough to realise every visible row), rows 20 tall
    /// and indented 16, in a root 400 by 400 `root` takes.
    private static TreeView MountTree(IModel model, out SceneRoot root)
    {
        root = SceneFixtures.NewScene(400.0f, 400.0f);
        TreeView tree = new TreeView
        {
            Size = new Float2(260.0f, 300.0f),
            RowHeight = 20.0f,
            IndentWidth = 16.0f,
        };

        root.AddChild(tree);
        tree.Model = model;
        _ = root.UpdateLayout();
        return tree;
    }

    /// A tree whose rows' classes come from the model: what each node is now.
    private sealed class StatedTree : TreeModel
    {
        public string AClasses { get; set; } = string.Empty;

        public override Variant Data(ModelIndex index, ModelRole role = ModelRole.Display)
        {
            if (role == ModelRole.RowClass)
            {
                return (index.InternalId == 0) ? new Variant(AClasses) : new Variant();
            }

            return base.Data(index, role);
        }

        public void Changed() => NotifyReset();
    }

    [Fact]
    public void TreeModelHierarchyNavigation()
    {
        // Tree: A [A1 [A1x], A2], B
        TreeModel model = new TreeModel();
        int a = model.AddNode(TreeModel.Root, "A");
        _ = model.AddNode(TreeModel.Root, "B");
        int a1 = model.AddNode(a, "A1");
        _ = model.AddNode(a, "A2");
        _ = model.AddNode(a1, "A1x");

        // Two roots.
        Assert.Equal(2, model.RowCount());

        // A.
        ModelIndex ia = model.Index(0, 0, new ModelIndex());
        Assert.Equal("A", model.Data(ia).AsString);
        Assert.True(model.HasChildren(ia));

        // A1, A2.
        Assert.Equal(2, model.RowCount(ia));

        // A1.
        ModelIndex ia1 = model.Index(0, 0, ia);
        Assert.Equal("A1", model.Data(ia1).AsString);

        // A1x.
        Assert.Equal(1, model.RowCount(ia1));

        // A1's parent is A.
        Assert.Equal(ia, model.ParentIndex(ia1));

        // B.
        ModelIndex ib = model.Index(1, 0, new ModelIndex());
        Assert.False(model.HasChildren(ib));

        // A is a root.
        Assert.False(model.ParentIndex(ia).IsValid);
    }

    [Fact]
    public void CollapsedShowsOnlyRootsExpandingRevealsChildren()
    {
        Bed b = new Bed();

        // A, B (collapsed).
        Assert.Equal(2, b.Tree.VisibleRowCount);

        // Expand A: A, A1, A2, B.
        b.Tree.ExpandItem(0);
        Assert.Equal(4, b.Tree.VisibleRowCount);
        Assert.True(b.Tree.IsItemExpanded(0));

        // A1 is a child.
        Assert.Equal(1, b.Tree.ItemDepth(1));

        // Expand A1: A, A1, A1x, A2, B.
        b.Tree.ExpandItem(1);
        Assert.Equal(5, b.Tree.VisibleRowCount);

        // A1x is a grandchild.
        Assert.Equal(2, b.Tree.ItemDepth(2));

        // Collapse A: A, B.
        b.Tree.CollapseItem(0);
        Assert.Equal(2, b.Tree.VisibleRowCount);
    }

    [Fact]
    public void ClickingTheArrowTogglesExpansion()
    {
        Bed b = new Bed();

        // Root A's arrow: row 0 (y in [0,20]), depth 0, so the arrow is at x in [0,16].
        SceneFixtures.Click(b.D, new Float2(8.0f, 10.0f));
        Assert.Equal(4, b.Tree.VisibleRowCount);
        Assert.True(b.Tree.IsItemExpanded(0));

        SceneFixtures.Click(b.D, new Float2(8.0f, 10.0f));

        // Collapsed again.
        Assert.Equal(2, b.Tree.VisibleRowCount);
    }

    [Fact]
    public void SelectionIsRemappedByNodeIdAcrossExpandCollapse()
    {
        Bed b = new Bed();

        // Flat: A(0), A1(1), A2(2), B(3).
        b.Tree.ExpandItem(0);

        // Select B.
        b.Tree.SelectedItem = 3;
        long selId = b.Tree.SelectedIndex.InternalId;

        // Flat: A(0), B(1): B moved.
        b.Tree.CollapseItem(0);

        // Remapped to B's new row, and the same node.
        Assert.Equal(1, b.Tree.SelectedItem);
        Assert.Equal(selId, b.Tree.SelectedIndex.InternalId);
    }

    [Fact]
    public void KeyboardRightExpandsAndLeftCollapsesTheSelection()
    {
        Bed b = new Bed();
        b.Tree.RequestFocus();

        // Select A.
        b.Tree.SelectedItem = 0;

        // Expand A.
        _ = b.D.InjectKeyDown((uint)KeyCode.Right);
        Assert.Equal(4, b.Tree.VisibleRowCount);
        Assert.True(b.Tree.IsItemExpanded(0));

        // Collapse A.
        _ = b.D.InjectKeyDown((uint)KeyCode.Left);
        Assert.Equal(2, b.Tree.VisibleRowCount);
        Assert.False(b.Tree.IsItemExpanded(0));
    }

    [Fact]
    public void InRightToLeftLeftExpandsAndRightCollapsesTowardTheWayItIsIndented()
    {
        Bed b = new Bed();
        b.Root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        b.Tree.RequestFocus();
        b.Tree.SelectedItem = 0;

        // Toward the inline end: expand.
        _ = b.D.InjectKeyDown((uint)KeyCode.Left);
        Assert.True(b.Tree.IsItemExpanded(0));

        // Toward the start: collapse.
        _ = b.D.InjectKeyDown((uint)KeyCode.Right);
        Assert.False(b.Tree.IsItemExpanded(0));
    }

    /// A chain twenty levels deep at 32 px a level: the rows in view (about fifteen of 20 px in 300)
    /// pass the view's 260 px by their indent alone, so the rows grow that wide and the view scrolls
    /// sideways.
    [Fact]
    public void ARowDeeperThanTheViewIsWideMakesTheRowsThatWide()
    {
        TreeModel model = new TreeModel();
        int parent = TreeModel.Root;
        for (int depth = 0; depth < 20; depth++)
        {
            parent = model.AddNode(parent, "Level");
        }

        TreeView tree = MountTree(model, out SceneRoot root);
        tree.IndentWidth = 32.0f;
        _ = root.UpdateLayout();
        Assert.True(tree.ContentExtent.X <= 260.0f + 0.5f, "collapsed: nothing passes the edge");
        for (int item = 0; item < 20; item++)
        {
            tree.ExpandItem(item);
        }

        _ = root.UpdateLayout();

        // The widest row measured as it binds; the rows take it next.
        _ = root.UpdateLayout();
        Assert.True(tree.ContentExtent.X > 10.0f * 32.0f, $"{tree.ContentExtent.X}");
        Assert.True(
            tree.ScrollRange.X > 0.0f,
            "and it scrolls across them, not only cut at its edge");

        ItemRow? row = tree.RowForItem(10);
        Assert.NotNull(row);
        Assert.True(CoreMath.Abs(row.Size.X - tree.ContentExtent.X) < 0.01f);
    }

    /// A long name bound before its row had a font (a row just made has none until the sheet reaches
    /// it: the editor's hierarchy) measured nothing as it bound; placed with its font, it is
    /// measured again.
    [Fact]
    public void ALongNameBoundBeforeTheRowHadAFontWidensTheRowsOnceItHasOne()
    {
        TrueTypeFontService service = new TrueTypeFontService();
        TreeModel model = new TreeModel();
        _ = model.AddNode(
            TreeModel.Root,
            "An entity whose name runs far past the edge of a view two hundred and sixty wide");

        TreeView tree = MountTree(model, out SceneRoot root);
        Assert.True(tree.ContentExtent.X <= 260.0f + 0.5f, "no font: no width to its name");
        TextFixtures.Load(service, "DejaVu", TextFixtures.DejaVuMono);

        // As the sheet gives it, after the bind.
        tree.Font = service.GetFont("DejaVu", 13.0f);
        _ = root.UpdateLayout();

        // Measured as placed; the rows take it next.
        _ = root.UpdateLayout();
        Assert.True(tree.ContentExtent.X > 400.0f, $"{tree.ContentExtent.X}");
        Assert.True(
            tree.ScrollRange.X > 140.0f, "scrolled across to see the rest of the name");
    }

    [Fact]
    public void ASheetSetsItsArrowsColumnAndItsIndent()
    {
        Bed b = new Bed();
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(
            styles, "treeview { arrow-size: calc(5px * 2); indent-width: 8px; }");

        styles.ApplyTree(b.Root);
        _ = b.Root.UpdateLayout();
        Assert.True(CoreMath.Abs(b.Tree.ArrowSize - 10.0f) < 0.01f);
        Assert.True(CoreMath.Abs(b.Tree.IndentWidth - 8.0f) < 0.01f);

        // Past the 10 px arrow (inside the default 16): the row, not its arrow.
        SceneFixtures.Click(b.D, new Float2(13.0f, 10.0f));
        Assert.False(b.Tree.IsItemExpanded(0));
        SceneFixtures.Click(b.D, new Float2(5.0f, 10.0f));
        Assert.True(b.Tree.IsItemExpanded(0));
    }

    [Fact]
    public void ARowShowsTheModelsIconWithItsClassBetweenTheArrowAndTheText()
    {
        Bed b = new Bed();
        b.Model.SetIcon(b.A, "Icons/folder.svg", "cat-rendering");
        b.Tree.IconSize = 14.0f;
        _ = b.Root.UpdateLayout();

        // A, then B.
        TreeRowContent? withIcon = b.Tree.RowForItem(0)!.Content as TreeRowContent;
        TreeRowContent? without = b.Tree.RowForItem(1)!.Content as TreeRowContent;
        Assert.NotNull(withIcon);
        Assert.NotNull(without);
        Assert.NotNull(withIcon.Icon);
        Assert.Equal("Icons/folder.svg", withIcon.Icon.Source);
        Assert.True(withIcon.Icon.HasClass("cat-rendering"));
        Assert.True(CoreMath.Abs(withIcon.Icon.Size.X - 14.0f) < 0.01f);

        // The icon after the arrow's column, the text after the icon; a row with none starts its
        // text earlier.
        Assert.True(
            withIcon.Icon.Position.X >= withIcon.Arrow.Position.X + withIcon.Arrow.Size.X);

        Assert.True(withIcon.Label.Position.X >= withIcon.Icon.Position.X + 14.0f);
        Assert.True(without.Label.Position.X < withIcon.Label.Position.X);

        // The icon goes when the model takes it away, and the text moves back.
        b.Model.SetIcon(b.A, "");
        _ = b.Root.UpdateLayout();
        TreeRowContent? cleared = b.Tree.RowForItem(0)!.Content as TreeRowContent;
        Assert.NotNull(cleared);
        Assert.True((cleared.Icon == null) || !cleared.Icon.Displayed);
        Assert.True(CoreMath.Abs(cleared.Label.Position.X - without.Label.Position.X) < 0.01f);
    }

    [Fact]
    public void ARowTakesTheClassesTheModelGivesItInPlaceOfThoseItGaveBefore()
    {
        StatedTree model = new StatedTree();

        // Node 0.
        _ = model.AddNode(TreeModel.Root, "A");
        _ = model.AddNode(TreeModel.Root, "B");

        // Spaced as written.
        model.AClasses = "member  inactive";
        TreeView tree = MountTree(model, out SceneRoot root);
        TreeRowContent? a = tree.RowForItem(0)!.Content as TreeRowContent;
        TreeRowContent? b = tree.RowForItem(1)!.Content as TreeRowContent;
        Assert.NotNull(a);
        Assert.NotNull(b);
        Assert.True(a.HasClass("member"));
        Assert.True(a.HasClass("inactive"));
        Assert.False(b.HasClass("member"));

        model.AClasses = "inactive";
        model.Changed();
        _ = root.UpdateLayout();
        a = tree.RowForItem(0)!.Content as TreeRowContent;
        Assert.NotNull(a);
        Assert.False(a.HasClass("member"));
        Assert.True(a.HasClass("inactive"));
    }

    [Fact]
    public void SeveralIdsSelectedFromCodeTheFirstCurrentWithoutMultiSelectionOnlyTheFirst()
    {
        Bed b = new Bed();

        // A, A1, A2, B.
        b.Tree.ExpandItem(0);
        b.Tree.SelectionMode = SelectionMode.Multi;

        // A1x under closed A1.
        // An ItemId is a ulong here, where the Beef aliased it.
        ulong[] ids = [(ulong)b.A2, (ulong)b.B, (ulong)b.A1x];
        b.Tree.SetSelectedIds(ids);
        Assert.Equal(3, b.Tree.SelectionCount);

        // A2, then B.
        Assert.True(b.Tree.IsItemSelected(2));
        Assert.True(b.Tree.IsItemSelected(3));
        Assert.Equal(2, b.Tree.CurrentItem);

        // A1 opens: A1x shows selected.
        b.Tree.ExpandItem(1);
        Assert.True(b.Tree.IsItemSelected(2));

        b.Tree.SelectionMode = SelectionMode.Single;
        b.Tree.SetSelectedIds(ids);
        Assert.Equal(1, b.Tree.SelectionCount);
        b.Tree.SetSelectedIds(default);
        Assert.Equal(0, b.Tree.SelectionCount);
    }

    [Fact]
    public void MarkupsItemsTakeAnIconAndItsClass()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        Node? loaded = MarkupFixtures.Load(
            "<TreeView width=\"300\" height=\"300\" row-height=\"20\">\n"
            + "    <TreeItem text=\"Sun\" icon=\"Icons/light.svg\""
            + " icon-class=\"cat-rendering\"/>\n"
            + "    <TreeItem text=\"Group\"/>\n"
            + "</TreeView>");

        TreeView? tree = loaded as TreeView;
        Assert.NotNull(tree);
        root.AddChild(tree);
        _ = root.UpdateLayout();
        TreeRowContent? sun = tree.RowForItem(0)!.Content as TreeRowContent;
        Assert.NotNull(sun);
        Assert.NotNull(sun.Icon);
        Assert.Equal("Icons/light.svg", sun.Icon.Source);
        Assert.True(sun.Icon.HasClass("cat-rendering"));
        Assert.Null((tree.RowForItem(1)!.Content as TreeRowContent)!.Icon);
    }

    [Fact]
    public void ItsModelTakenAwayScrolledOrNotItShowsNothingAndBindsNothingStale()
    {
        Bed b = new Bed();
        b.Tree.ExpandItem(0);
        b.Tree.ExpandItem(1);

        // Two rows of five: it scrolls.
        b.Tree.Size = new Float2(260.0f, 40.0f);
        _ = b.Root.UpdateLayout();
        b.Tree.ScrollOffset = new Float2(0.0f, 40.0f);
        _ = b.Root.UpdateLayout();
        b.Tree.Model = null;
        _ = b.Root.UpdateLayout();
        Assert.Equal(0, b.Tree.GetItemCount());
        Assert.Equal(0, b.Tree.VisibleRowCount);
    }
}
