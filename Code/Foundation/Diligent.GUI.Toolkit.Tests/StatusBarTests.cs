using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Xunit;
using static Diligent.GUI.ToolkitTests.ToolkitFixtures;

namespace Diligent.GUI.ToolkitTests;

/// A status bar 600 by 24 in a root 800 by 600.
public sealed class StatusBed
{
    public StatusBed()
    {
        Root = NewRoot(800.0f, 600.0f);
        Bar.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(600.0f);
            s.Height = LayoutLength.Px(24.0f);
        });

        Root.AddChild(Bar);
    }

    public SceneRoot Root { get; }

    public StatusBar Bar { get; } = new StatusBar();

    /// An item of a width of its own.
    public StatusItem Item(string id, StatusZone zone, int order = 0, string title = "")
    {
        StatusItem item = new StatusItem
        {
            Id = id,
            Zone = zone,
            Order = order,
            Title = title,
        };

        item.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(60.0f);
            s.Height = LayoutLength.Px(16.0f);
        });

        Bar.AddItem(item);
        return item;
    }

    public void Frame(float seconds = 0.016f) => ToolkitFixtures.Frame(Root, seconds);
}

/// The status bar: items by id in a start and an end zone, in their order; a message held until
/// replaced or for its seconds on the GUI's clock; items with a title hidden and shown from the
/// bar's menu, the application told; markup.
public class StatusBarTests
{
    [Fact]
    public void ItemsByIdInAStartAndAnEndZoneInTheirOrderTheEndZoneAtTheEnd()
    {
        StatusBed bed = new StatusBed();
        StatusItem mode = bed.Item("mode", StatusZone.Start, 1);
        StatusItem branch = bed.Item("branch", StatusZone.Start, 0);
        StatusItem cursor = bed.Item("cursor", StatusZone.End);
        bed.Frame();

        List<StatusItem> start = [];
        bed.Bar.GetItems(StatusZone.Start, start);
        Assert.Equal(2, start.Count);

        // Order 0 before order 1.
        Assert.Same(branch, start[0]);
        Assert.Same(mode, start[1]);
        Assert.True(
            branch.ConvertToWorldSpace(new Float2(0.0f, 0.0f)).X
                < mode.ConvertToWorldSpace(new Float2(0.0f, 0.0f)).X);

        // Inside the end padding.
        CheckNear(cursor.ConvertToWorldSpace(new Float2(60.0f, 0.0f)).X, 592.0f);
        Assert.Same(cursor, bed.Bar.FindItem("cursor"));

        Assert.True(bed.Bar.RemoveItem("mode"));
        Assert.Null(bed.Bar.FindItem("mode"));
        Assert.False(bed.Bar.RemoveItem("mode"));

        // Moved to the other zone, it goes there.
        branch.Zone = StatusZone.End;
        List<StatusItem> end = [];
        bed.Bar.GetItems(StatusZone.End, end);
        Assert.Equal(2, end.Count);
        start.Clear();
        bed.Bar.GetItems(StatusZone.Start, start);
        Assert.Empty(start);

        // Right to left, the end zone is at the left.
        bed.Root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        bed.Frame();
        Assert.True(cursor.ConvertToWorldSpace(new Float2(0.0f, 0.0f)).X < 300.0f);
    }

    [Fact]
    public void AMessageHoldsUntilReplacedOrForItsSecondsOnTheGuisClock()
    {
        StatusBed bed = new StatusBed();
        _ = bed.Item("branch", StatusZone.Start);
        bed.Bar.ShowMessage("Saved", 2.0f);
        bed.Frame();
        Assert.Equal("Saved", bed.Bar.Message);
        Assert.True(bed.Bar.MessagePart.Displayed);
        bed.Frame(1.0f);
        Assert.Equal("Saved", bed.Bar.Message);
        bed.Frame(1.5f);
        Assert.Empty(bed.Bar.Message);
        Assert.False(bed.Bar.MessagePart.Displayed);

        // A timed message replaced by one that holds: the first's time ends nothing.
        bed.Bar.ShowMessage("Building", 1.0f);
        bed.Frame();
        bed.Bar.ShowMessage("Ready");
        bed.Frame(2.0f);
        bed.Frame(2.0f);
        Assert.Equal("Ready", bed.Bar.Message);
        bed.Bar.ClearMessage();
        Assert.Empty(bed.Bar.Message);
    }

    [Fact]
    public void ItsMenuListsTheItemsWithATitlePickingOneHidesOrShowsItAndTheApplicationHearsIt()
    {
        StatusBed bed = new StatusBed();
        _ = bed.Item("branch", StatusZone.Start, 0, "Branch");
        _ = bed.Item("fps", StatusZone.End, 0, "Frame rate");

        // No title: not in the menu.
        _ = bed.Item("fixed", StatusZone.End);
        List<string> heard = [];
        bed.Bar.SetOnItemShownChanged((id, shown) => heard.Add(
            string.Create(
                CultureInfo.InvariantCulture, $"{id}={(shown ? "shown" : "hidden")}")));
        bed.Frame();

        Assert.True(bed.Bar.OpenItemsMenu(new Float2(100.0f, 20.0f)));
        bed.Frame();
        Menu? menu = bed.Bar.ItemsMenu;
        Assert.NotNull(menu);
        List<MenuItem> rows = [];
        Collect(menu!, rows);
        Assert.Equal(2, rows.Count);
        Assert.Equal("Branch", rows[0].Text);
        Assert.Equal("Frame rate", rows[1].Text);
        Assert.True(rows[1].Checked);

        Assert.True(rows[1].HandleActivate());
        Assert.False(bed.Bar.IsItemShown("fps"));
        Assert.Single(heard);
        Assert.Equal("fps=hidden", heard[0]);

        Assert.True(bed.Bar.SetItemShown("fps", true));
        Assert.True(bed.Bar.IsItemShown("fps"));
        Assert.Equal(2, heard.Count);

        // As it is: nothing heard.
        Assert.True(bed.Bar.SetItemShown("fps", true));
        Assert.Equal(2, heard.Count);
        Assert.False(bed.Bar.SetItemShown("none", false));
    }

    [Fact]
    public void MarkupsChildrenAreItsItemsEachInItsZone()
    {
        Node? made = Load(
            "<StatusBar>\n"
            + "    <StatusItem id=\"cursor\" zone=\"end\" title=\"Cursor\">"
            + "<Label text=\"Ln 1, Col 1\"/></StatusItem>\n"
            + "    <StatusItem id=\"branch\" title=\"Branch\"><Label text=\"main\"/></StatusItem>\n"
            + "</StatusBar>");
        Assert.NotNull(made);
        StatusBar? bar = made as StatusBar;
        Assert.NotNull(bar);
        Assert.NotNull(bar!.FindItem("cursor"));
        Assert.Equal(StatusZone.End, bar.FindItem("cursor")!.Zone);
        Assert.Equal("Cursor", bar.FindItem("cursor")!.Title);
        List<StatusItem> start = [];
        bar.GetItems(StatusZone.Start, start);
        Assert.Single(start);
    }

    // Further cases: the zone and the order read back, a message cleared by an empty one.
    [Fact]
    public void AnItemsZoneNameAndOrderReadBackAndAnEmptyMessageHidesThePart()
    {
        StatusBed bed = new StatusBed();
        StatusItem item = bed.Item("x", StatusZone.Start, 3);
        Assert.Equal("start", item.ZoneName);
        item.ZoneName = " end ";
        Assert.Equal(StatusZone.End, item.Zone);
        Assert.Equal("end", item.ZoneName);
        Assert.Equal(3, item.Order);
        bed.Bar.ShowMessage("Hi");
        Assert.True(bed.Bar.MessagePart.Displayed);
        bed.Bar.ShowMessage("");
        Assert.False(bed.Bar.MessagePart.Displayed);
        Assert.Empty(bed.Bar.Message);
    }
}
