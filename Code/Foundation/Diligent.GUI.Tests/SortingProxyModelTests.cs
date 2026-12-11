using System.Text;
using Xunit;

namespace Diligent.GUI.Tests;

/// SortingProxyModel: reordering a source model's rows by a column (numeric by value, strings
/// lexically), toggling ascending and descending, mapping proxy rows to source, and re-sorting
/// and notifying on source changes.
///
/// ALL EIGHT CASES OF THE BEEF SUITE. The seventh is adapted rather than copied, for a reason
/// given on it.
public class SortingProxyModelTests
{
    /// Rows: (name, value) of (b, 2), (a, 10), (c, 1).
    private static void FillBAC(TableModel model)
    {
        model.SetColumns(["Name", "Value"]);

        string[] names = ["b", "a", "c"];
        long[] values = [2, 10, 1];
        for (int i = 0; i < 3; i++)
        {
            model.AddRow([new Variant(names[i]), new Variant(values[i])]);
        }
    }

    [Fact]
    public void ANumericColumnSortsByValueAscendingAndDescending()
    {
        TableModel source = new TableModel();
        FillBAC(source);
        SortingProxyModel proxy = new SortingProxyModel(source);

        // Values 2, 10, 1 become 1, 2, 10.
        proxy.Sort(1, SortOrder.Ascending);
        Assert.Equal(3, proxy.RowCount());
        Assert.Equal(1, proxy.Data(ModelIndex.Make(0, 1)).AsInt);
        Assert.Equal(2, proxy.Data(ModelIndex.Make(1, 1)).AsInt);
        Assert.Equal(10, proxy.Data(ModelIndex.Make(2, 1)).AsInt);

        // The row whose value is 1.
        Assert.Equal("c", proxy.Data(ModelIndex.Make(0, 0)).AsString);
        Assert.Equal(2, proxy.SourceRow(0));

        proxy.Sort(1, SortOrder.Descending);
        Assert.Equal(10, proxy.Data(ModelIndex.Make(0, 1)).AsInt);
        Assert.Equal(1, proxy.Data(ModelIndex.Make(2, 1)).AsInt);
    }

    [Fact]
    public void AStringColumnSortsLexically()
    {
        TableModel source = new TableModel();
        FillBAC(source);
        SortingProxyModel proxy = new SortingProxyModel(source);

        proxy.Sort(0, SortOrder.Ascending);
        Assert.Equal("a", proxy.Data(ModelIndex.Make(0, 0)).AsString);
        Assert.Equal("b", proxy.Data(ModelIndex.Make(1, 0)).AsString);
        Assert.Equal("c", proxy.Data(ModelIndex.Make(2, 0)).AsString);
    }

    [Fact]
    public void ToggleSortCyclesOrderAndSwitchesColumns()
    {
        TableModel source = new TableModel();
        FillBAC(source);
        SortingProxyModel proxy = new SortingProxyModel(source);

        proxy.ToggleSort(1);
        Assert.Equal(1, proxy.SortColumn);
        Assert.Equal(SortOrder.Ascending, proxy.SortOrder);

        // The same column turns it round; a new one starts ascending again.
        proxy.ToggleSort(1);
        Assert.Equal(SortOrder.Descending, proxy.SortOrder);
        proxy.ToggleSort(0);
        Assert.Equal(0, proxy.SortColumn);
        Assert.Equal(SortOrder.Ascending, proxy.SortOrder);
    }

    [Fact]
    public void ASourceChangeResortsAndNotifiesTheProxysClients()
    {
        TableModel source = new TableModel();
        FillBAC(source);
        SortingProxyModel proxy = new SortingProxyModel(source);
        proxy.Sort(1, SortOrder.Ascending);

        CountingClient client = new CountingClient();
        proxy.AddClient(client);

        // A value of 0 should sort to the front.
        source.AddRow([new Variant("z"), new Variant(0L)]);

        // The source's change reached the proxy, which re-sorted with the new row first.
        Assert.Equal(1, client.Updates);
        Assert.Equal(4, proxy.RowCount());
        Assert.Equal(0, proxy.Data(ModelIndex.Make(0, 1)).AsInt);
    }

    [Fact]
    public void ARowKeepsItsSourceRowsIdWhenSortedSoASelectionFollowsIt()
    {
        TableModel source = new TableModel();
        FillBAC(source);
        SortingProxyModel proxy = new SortingProxyModel(source);

        ulong first = proxy.IdOf(ModelIndex.Make(0));
        Variant name = proxy.Data(ModelIndex.Make(0, 0));

        Assert.True(proxy.Sort(1, SortOrder.Descending));
        ModelIndex moved = proxy.IndexOfId(first);
        Assert.True(moved.IsValid);
        Assert.Equal(0, proxy.Data(ModelIndex.Make(moved.Row, 0)).Compare(name));
    }

    /// No order is the source's; names, edits and a proxy without a source pass through or are
    /// empty; an edit through the proxy lands on its source row and re-sorts.
    [Fact]
    public void NoOrderIsTheSourcesAndAnEditLandsOnTheSourceRow()
    {
        TableModel source = new TableModel();
        FillBAC(source);
        SortingProxyModel proxy = new SortingProxyModel(source);

        proxy.Sort(1, SortOrder.Ascending);
        proxy.Sort(1, SortOrder.None);
        Assert.Equal("b", proxy.Data(ModelIndex.Make(0, 0)).AsString);
        Assert.Equal(2, proxy.SourceRow(2));
        Assert.Equal(-1, proxy.SourceRow(3));

        StringBuilder column = new StringBuilder();
        proxy.ColumnName(1, column);
        Assert.Equal("Value", column.ToString());
        Assert.Equal(2, proxy.ColumnCount());

        // Ascending: c at 1, b at 2, a at 10.
        proxy.Sort(1, SortOrder.Ascending);
        Assert.False(proxy.IsEditable(ModelIndex.Make(0, 1)));
        source.Editable = true;
        Assert.True(proxy.IsEditable(ModelIndex.Make(0, 1)));

        // c moves from 1 to 5, so the order becomes 2, 5, 10.
        Assert.True(proxy.SetData(ModelIndex.Make(0, 1), new Variant("5")));
        Assert.Equal(5, source.Cell(2, 1).AsInt);
        Assert.Equal(5, proxy.Data(ModelIndex.Make(1, 1)).AsInt);
        Assert.Equal("c", proxy.Data(ModelIndex.Make(1, 0)).AsString);

        SortingProxyModel alone = new SortingProxyModel();
        Assert.Equal(0, alone.RowCount());
        Assert.Equal(0, alone.ColumnCount());
        Assert.True(alone.Data(ModelIndex.Make(0, 0)).IsEmpty);
        Assert.Equal(IModel.NoItem, alone.IdOf(ModelIndex.Make(0)));
    }

    /// ADAPTED, not copied. The Beef's case scoped a proxy, let it be destroyed, and then changed
    /// the source: its destructor had removed the proxy from the source's client list, so the
    /// change reached no freed memory. Nothing is destroyed here, so that case would pass without
    /// testing anything. What it was protecting is reachable instead by setting Source to null,
    /// which is the unhooking the destructor amounted to, so that is what is asserted: the proxy
    /// stops hearing the source, and stops reporting its rows.
    [Fact]
    public void AProxyStopsListeningOnceItsSourceIsLetGo()
    {
        TableModel source = new TableModel();
        FillBAC(source);
        SortingProxyModel proxy = new SortingProxyModel(source);
        Assert.Equal(3, proxy.RowCount());

        CountingClient onProxy = new CountingClient();
        proxy.AddClient(onProxy);

        // Letting the source go resets the proxy's own views once, and empties it.
        proxy.Source = null;
        Assert.Equal(1, onProxy.Updates);
        Assert.Equal(0, proxy.RowCount());

        CountingClient onSource = new CountingClient();
        source.AddClient(onSource);
        source.AddRow([new Variant("d"), new Variant(4L)]);

        // The source's change reaches its own client, and the proxy hears nothing more.
        Assert.Equal(1, onSource.Updates);
        Assert.Equal(1, onProxy.Updates);
        Assert.Equal(4, source.RowCount());
        Assert.Equal(0, proxy.RowCount());
    }

    [Fact]
    public void ATableViewsHeaderClickWiredToToggleSortResortsTheView()
    {
        TableModel source = new TableModel();
        FillBAC(source);
        SortingProxyModel proxy = new SortingProxyModel(source);
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        TableView table = new TableView
        {
            Size = new Diligent.Core.Float2(300.0f, 200.0f),
            HeaderHeight = 26.0f,
        };

        root.AddChild(table);
        table.Model = proxy;
        _ = root.UpdateLayout();
        table.SetOnColumnHeaderClicked(column => proxy.ToggleSort(column));

        // Click the "Value" header (column 1, x in [150, 300)).
        SceneFixtures.Click(root.EventDispatcher, new Diligent.Core.Float2(200.0f, 13.0f));
        Assert.Equal(1, proxy.SortColumn);
        Assert.Equal(SortOrder.Ascending, proxy.SortOrder);

        // Ascending: smallest first.
        Assert.Equal(1, proxy.Data(ModelIndex.Make(0, 1)).AsInt);
    }
}
