using System.Collections.Generic;
using System.Text;
using Xunit;

namespace Diligent.GUI.Tests;

/// Counts model-update notifications.
internal sealed class CountingClient : IModelClient
{
    public int Updates { get; set; }

    public void OnModelReset() => Updates++;
}

/// Records each range a model reports, as text.
internal sealed class RangeClient : IModelClient
{
    public List<string> Seen { get; } = [];

    public void OnModelReset() => Seen.Add("reset");

    public void OnRowsInserted(ModelIndex parent, int first, int count) =>
        Seen.Add($"insert {parent.InternalId} {first} {count}");

    public void OnRowsRemoved(ModelIndex parent, int first, int count) =>
        Seen.Add($"remove {parent.InternalId} {first} {count}");

    public void OnRowsMoved(ModelIndex parent, int first, int count, int to) =>
        Seen.Add($"move {parent.InternalId} {first} {count} {to}");

    public void OnRowsChanged(ModelIndex parent, int first, int count) =>
        Seen.Add($"change {parent.InternalId} {first} {count}");
}

/// The models: the list, table and tree (rows, data, ids, edits, drops, client notification) and
/// RowIds.
///
/// TWELVE OF THE BEEF'S TWENTY ModelTests cases. The other eight are its Variant and ModelIndex
/// ones, already covered here and more closely: VariantTests has fifteen cases where the Beef had
/// six, and ModelIndexTests two where it had one. ModelTests.bf goes, since nothing in it is left
/// unported.
public class ModelTests
{
    [Fact]
    public void StringListModelRowsColumnsData()
    {
        StringListModel model = new StringListModel(["Alpha", "Beta"]);

        Assert.Equal(2, model.RowCount());
        Assert.Equal(1, model.ColumnCount());
        Assert.Equal("Alpha", model.Data(ModelIndex.Make(0)).AsString);
        Assert.Equal("Beta", model.Data(ModelIndex.Make(1), ModelRole.Sort).AsString);

        // Out of range is an empty variant.
        Assert.True(model.Data(ModelIndex.Make(5)).IsEmpty);
        Assert.False(model.IsValidIndex(ModelIndex.Make(2)));
    }

    [Fact]
    public void MutatingNotifiesRegisteredClients()
    {
        StringListModel model = new StringListModel();
        CountingClient client = new CountingClient();
        model.AddClient(client);

        model.AddItem("one");
        Assert.Equal(1, client.Updates);
        Assert.Equal(1, model.RowCount());

        model.SetItems([]);
        Assert.Equal(2, client.Updates);
        Assert.Equal(0, model.RowCount());

        model.RemoveClient(client);

        // No longer notified.
        model.AddItem("ignored");
        Assert.Equal(2, client.Updates);
    }

    [Fact]
    public void AListReportsInsertedRemovedMovedAndChangedRowsAndResetsForTheRest()
    {
        StringListModel model = new StringListModel();
        RangeClient client = new RangeClient();
        model.AddClient(client);

        model.AddItem("a");
        model.AddItem("c");
        model.InsertItem(1, "b");
        model.SetItem(2, "C");
        model.MoveItem(0, 2);
        model.RemoveItem(1);
        model.Clear();

        Assert.Equal(
            [
                "insert -1 0 1", "insert -1 1 1", "insert -1 1 1", "change -1 2 1",
                "move -1 0 1 2", "remove -1 1 1", "reset",
            ],
            client.Seen);
    }

    [Fact]
    public void AClientThatFollowsNoRangesTakesEachAsAReset()
    {
        StringListModel model = new StringListModel();
        CountingClient client = new CountingClient();
        model.AddClient(client);

        model.AddItem("a");
        model.SetItem(0, "b");
        model.RemoveItem(0);
        Assert.Equal(3, client.Updates);
    }

    [Fact]
    public void ARowKeepsItsIdWhileRowsAreInsertedMovedAndRemovedAroundIt()
    {
        StringListModel model = new StringListModel();
        model.AddItem("a");
        model.AddItem("b");

        ulong b = model.IdOf(ModelIndex.Make(1));
        model.InsertItem(0, "first");
        Assert.Equal(b, model.IdOf(ModelIndex.Make(2)));

        model.MoveItem(2, 0);
        Assert.Equal(b, model.IdOf(ModelIndex.Make(0)));

        model.RemoveItem(1);
        Assert.Equal(0, model.IndexOfId(b).Row);
        Assert.NotEqual(b, model.IdOf(ModelIndex.Make(1)));
        Assert.False(model.IndexOfId(12345).IsValid);
    }

    [Fact]
    public void EditingIsACapabilityATableCellKeepsItsKind()
    {
        StringListModel list = new StringListModel();
        list.AddItem("a");
        Assert.False(list.IsEditable(ModelIndex.Make(0)));
        Assert.False(list.SetData(ModelIndex.Make(0), new Variant("b")));

        list.Editable = true;
        Assert.True(list.SetData(ModelIndex.Make(0), new Variant("b")));
        Assert.Equal("b", list.ItemAt(0));

        TableModel table = new TableModel();
        table.SetColumns(["Name", "Score"]);
        table.AddRow([new Variant("Ada"), new Variant(3L)]);
        table.Editable = true;

        Assert.True(table.SetData(ModelIndex.Make(0, 1), new Variant("42")));
        Assert.Equal(VariantType.Int, table.Cell(0, 1).Kind);
        Assert.Equal(42, table.Cell(0, 1).AsInt);

        // Not a number: refused, and the cell is left alone.
        Assert.False(table.SetData(ModelIndex.Make(0, 1), new Variant("many")));
        Assert.Equal(42, table.Cell(0, 1).AsInt);

        // A table alone cannot sort; a proxy can.
        Assert.False(table.Sort(1, SortOrder.Ascending));
    }

    /// A table keeps its own cells, grows a row to the cell set past its end, keeps a float
    /// column's kind on an edit, and reports its rows' changes.
    [Fact]
    public void ATableKeepsItsOwnCellsAndReportsItsRows()
    {
        TableModel table = new TableModel();
        RangeClient client = new RangeClient();
        table.AddClient(client);

        // The Beef built the cell from a String it then mutated, to prove the table had taken its
        // own copy. A C# string cannot be mutated, so the hazard it was guarding against does not
        // exist and the mutation step is gone; what the cell reads back is still asserted.
        table.SetColumns(["Name", "Weight"]);
        table.AddRow([new Variant("Ada"), new Variant(1.5)]);
        Assert.Equal("Ada", table.Cell(0, 0).AsString);

        StringBuilder column = new StringBuilder();
        table.ColumnName(1, column);
        Assert.Equal("Weight", column.ToString());

        // No name past the end, so the builder is left as it was.
        table.ColumnName(5, column);
        Assert.Equal("Weight", column.ToString());

        table.Editable = true;
        Assert.True(table.SetData(ModelIndex.Make(0, 1), new Variant("2.25")));
        Assert.Equal(VariantType.Float, table.Cell(0, 1).Kind);
        Assert.Equal(2.25, table.Cell(0, 1).AsFloat);

        // A cell set from its own value. In the Beef this was a cell set to a VIEW of itself, the
        // case its copy-before-free ordering existed for; here it is a copy of a struct, and the
        // case is kept because the behaviour it asserts is the same.
        Assert.True(table.SetData(ModelIndex.Make(0, 0), table.Data(ModelIndex.Make(0, 0))));
        Assert.Equal("Ada", table.Cell(0, 0).AsString);

        table.SetCell(0, 3, new Variant(true));

        // Grown with empty cells.
        Assert.True(table.Cell(0, 2).IsEmpty);
        Assert.True(table.Cell(0, 3).AsBool);
        Assert.True(table.Cell(1, 0).IsEmpty);

        table.RemoveRow(0);
        Assert.Equal(0, table.RowCount());
        Assert.Equal(
            [
                "reset", "insert -1 0 1", "change -1 0 1", "change -1 0 1", "change -1 0 1",
                "remove -1 0 1",
            ],
            client.Seen);
    }

    [Fact]
    public void ATreeReportsRowsUnderTheirParentAndARemovedNodesIdIsNotReused()
    {
        TreeModel tree = new TreeModel();
        RangeClient client = new RangeClient();
        tree.AddClient(client);

        int a = tree.AddNode(TreeModel.Root, "A");
        int a1 = tree.AddNode(a, "A1");
        int a2 = tree.AddNode(a, "A2");
        tree.SetText(a2, "A two");
        tree.RemoveNode(a1);

        Assert.Equal(
            [
                "insert -1 0 1", $"insert {a} 0 1", $"insert {a} 1 1", $"change {a} 1 1",
                $"remove {a} 0 1",
            ],
            client.Seen);

        Assert.Equal(1, tree.RowCount(tree.IndexOfNode(a)));
        Assert.Equal((ulong)a2, tree.IdOf(tree.Index(0, 0, tree.IndexOfNode(a))));

        int b = tree.AddNode(TreeModel.Root, "B");
        Assert.NotEqual(a1, b);
        Assert.False(tree.IndexOfNode(a1).IsValid);
    }

    [Fact]
    public void AnIdsRowIsFoundAfterRowsAreInsertedMovedAndRemoved()
    {
        RowIds ids = new RowIds();

        // Ids 0 to 4 in rows 0 to 4.
        ids.Reset(5);
        Assert.Equal(3, ids.RowOf(3));

        // Id 5 at the top.
        ids.Insert(0);
        Assert.Equal(0, ids.RowOf(5));
        Assert.Equal(4, ids.RowOf(3));

        // Id 3 to row 1.
        ids.Move(4, 1);
        Assert.Equal(1, ids.RowOf(3));
        Assert.Equal(3, ids.RowOf(1));

        ids.Remove(1);
        Assert.Equal(-1, ids.RowOf(3));
        Assert.Equal(4, ids.RowOf(4));

        // Back, keeping its id.
        ids.InsertId(2, 3);
        Assert.Equal(2, ids.RowOf(3));
        Assert.Equal(-1, ids.RowOf(99));
    }

    /// A list's drops: its own rows move between rows keeping their ids, another model's are
    /// copied in, text comes in as a row; onto a row is no place, and a link is refused with a
    /// reason.
    [Fact]
    public void AListTakesRowsAndTextDroppedBetweenItsRows()
    {
        StringListModel model = new StringListModel(["a", "b", "c"]);
        CountingClient client = new CountingClient();
        model.AddClient(client);
        ulong idA = model.IdOf(ModelIndex.Make(0));

        ulong[] moving = [idA];
        ModelDrop drop = new ModelDrop
        {
            Source = model,
            Ids = moving,
            Index = ModelIndex.Make(2),
            Place = DropPlace.After,
            Effect = DropEffect.Move,
        };

        StringBuilder reason = new StringBuilder();
        Assert.Equal(DropEffect.Move, model.CanDrop(drop, reason));
        Assert.True(model.Drop(drop));
        Assert.Equal(3, model.RowCount());
        Assert.Equal("b", model.ItemAt(0));
        Assert.Equal("c", model.ItemAt(1));
        Assert.Equal("a", model.ItemAt(2));

        // A moved row keeps its id.
        Assert.Equal(idA, model.IdOf(ModelIndex.Make(2)));
        Assert.Equal(1, client.Updates);

        drop.Place = DropPlace.On;
        Assert.Equal(DropEffect.None, model.CanDrop(drop, reason));

        // No reason: the view tries between.
        Assert.Equal(0, reason.Length);

        drop.Place = DropPlace.After;
        drop.Effect = DropEffect.Link;
        Assert.Equal(DropEffect.None, model.CanDrop(drop, reason));
        Assert.Equal("A list cannot link its rows", reason.ToString());
        Assert.False(model.Drop(drop));

        StringListModel other = new StringListModel(["x"]);
        ulong[] copying = [other.IdOf(ModelIndex.Make(0))];
        ModelDrop copy = new ModelDrop
        {
            Source = other,
            Ids = copying,

            // An invalid index: the end.
            Effect = DropEffect.Copy,
        };

        Assert.True(model.Drop(copy));
        Assert.Equal(4, model.RowCount());
        Assert.Equal("x", model.ItemAt(3));
        Assert.NotEqual(idA, model.IdOf(ModelIndex.Make(3)));

        // A copy leaves the source as it was.
        Assert.Equal(1, other.RowCount());

        DragPayload payload = new DragPayload
        {
            Type = "text",
            Value = "hello",
        };
        ModelDrop text = new ModelDrop
        {
            Payload = payload,
            Index = ModelIndex.Make(0),
            Place = DropPlace.Before,
        };

        Assert.Equal(DropEffect.Copy, model.CanDrop(text, reason));
        Assert.True(model.Drop(text));
        Assert.Equal("hello", model.ItemAt(0));

        ulong[] removing = [model.IdOf(ModelIndex.Make(0))];
        Assert.True(model.RemoveIds(removing));
        Assert.Equal("b", model.ItemAt(0));

        ulong[] none = [12345];
        Assert.False(model.RemoveIds(none));
    }

    /// A tree's drops: a node moves onto another, becoming its last child, and never inside
    /// itself; text comes in as a new node where it is dropped.
    [Fact]
    public void ATreeMovesItsNodesOntoOthersButNeverInsideThemselves()
    {
        TreeModel tree = new TreeModel();
        int a = tree.AddNode(TreeModel.Root, "A");
        int a1 = tree.AddNode(a, "A1");
        int b = tree.AddNode(TreeModel.Root, "B");

        // Inside itself.
        Assert.False(tree.MoveNode(a, a1, 0));

        ulong[] movingA = [(ulong)a];
        ModelDrop inside = new ModelDrop
        {
            Source = tree,
            Ids = movingA,
            Index = tree.IndexOfNode(a1),
            Place = DropPlace.On,
        };

        StringBuilder reason = new StringBuilder();
        Assert.Equal(DropEffect.None, tree.CanDrop(inside, reason));
        Assert.Equal("A node cannot go inside itself", reason.ToString());

        ulong[] movingB = [(ulong)b];
        ModelDrop onto = new ModelDrop
        {
            Source = tree,
            Ids = movingB,
            Index = tree.IndexOfNode(a),
            Place = DropPlace.On,
        };

        Assert.Equal(DropEffect.Move, tree.CanDrop(onto, reason));
        Assert.True(tree.Drop(onto));
        Assert.Equal(1, tree.RowCount());
        Assert.Equal(2, tree.RowCount(tree.IndexOfNode(a)));
        Assert.Equal(tree.IndexOfNode(a), tree.ParentIndex(tree.IndexOfNode(b)));

        // Its last child.
        Assert.Equal(1, tree.IndexOfNode(b).Row);

        DragPayload payload = new DragPayload
        {
            Type = "text",
            Label = "T",
        };

        // No value: its label.
        ModelDrop text = new ModelDrop
        {
            Payload = payload,
        };

        Assert.Equal(DropEffect.Copy, tree.CanDrop(text, reason));
        Assert.True(tree.Drop(text));
        Assert.Equal(2, tree.RowCount());
        Assert.Equal("T", tree.Data(tree.Index(1)).AsString);
        Assert.False(tree.HasChildren(tree.Index(1)));
        Assert.True(tree.HasChildren());
    }

    /// A script's list: its edits reach the model's views as ranges, and a row past the end reads
    /// empty.
    [Fact]
    public void AScriptsListEditsItsModelAndIsBuiltByItsTag()
    {
        ListModel list = new ListModel();
        RangeClient client = new RangeClient();
        list.Model.AddClient(client);

        list.Add("b");

        // Before the first.
        list.Insert(-3, "a");
        list.Add("c");
        Assert.Equal(3, list.Count);
        Assert.Equal("a", list.Get(0));

        list.Set(2, "C");
        Assert.Equal("C", list.Get(2));
        Assert.Empty(list.Get(5));

        // Nothing.
        list.Remove(-1);
        list.Remove(1);
        Assert.Equal(2, list.Count);
        Assert.Equal("C", list.Model.ItemAt(1));

        list.Clear();
        Assert.Equal(0, list.Count);
        Assert.Equal(
            [
                "insert -1 0 1", "insert -1 0 1", "insert -1 2 1", "change -1 2 1",
                "remove -1 1 1", "reset",
            ],
            client.Seen);

        // The table the generator emitted for [GuiReflect(true)], which is what the Beef read out
        // of its comptime.
        GuiTypeInfo info = ListModel.StaticGuiType;
        Assert.Equal("ListModel", info.Tag);
        Assert.Empty(info.OwnProperties);
        Assert.True(info.CanCreate);
        Assert.IsType<ListModel>(info.Create());
    }
}
