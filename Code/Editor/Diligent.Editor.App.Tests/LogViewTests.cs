using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.GUI;
using Xunit;
using Button = Diligent.GUI.Button;
using KeyCode = Diligent.GUI.KeyCode;

namespace Diligent.Editor.App.Tests;

/// The Console over its markup (Data/Editor/Console.xml): lines with their category, the levels'
/// chips (Debug holding trace, Error holding critical) with their counts showing and hiding their
/// lines, the search, the cap trimming the oldest, Clear, the empty line, a selection kept by
/// entry through a trim and copied oldest first, each line's time, and every line one fixed
/// height under the editor's sheet; the search field as the user types, rows picked out of order
/// and ranges grown with Shift, a copy announced with its count, the newest line followed until
/// the user scrolls up, the list's menu, and a line's references shown as links when something
/// follows their kind.
public class LogViewTests
{
    [Fact]
    public void LinesWithTheirCategoryTheLevelsInFourChipsWithTheirCounts()
    {
        ConsoleBed bed = new ConsoleBed();
        Assert.True(bed.Empty.Displayed);
        Assert.Equal("No messages yet.", bed.Empty.Text);

        bed.View.AddEntry(LogLevel.Information, "Editor", "opened project");
        bed.View.AddEntry(LogLevel.Trace, "RHI", "trace detail");
        bed.View.AddEntry(LogLevel.Critical, "RHI", "device lost");
        bed.View.AddEntry(LogLevel.Warning, string.Empty, "no category");
        Assert.Equal(4, bed.View.EntryCount);
        Assert.Equal(4, bed.View.ShownCount);
        Assert.Equal("[Editor] opened project", bed.View.ShownText(0));
        Assert.Equal("no category", bed.View.ShownText(3));
        Assert.False(bed.Empty.Displayed);

        Assert.Equal(LogBucket.Debug, LogBuckets.Of(LogLevel.Trace));
        Assert.Equal(LogBucket.Debug, LogBuckets.Of(LogLevel.Debug));
        Assert.Equal(LogBucket.Info, LogBuckets.Of(LogLevel.Information));
        Assert.Equal(LogBucket.Warning, LogBuckets.Of(LogLevel.Warning));
        Assert.Equal(LogBucket.Error, LogBuckets.Of(LogLevel.Error));
        Assert.Equal(LogBucket.Error, LogBuckets.Of(LogLevel.Critical));

        // The trace line, and the critical one.
        Assert.Equal(1, bed.View.CountOf(LogBucket.Debug));
        Assert.Equal(1, bed.View.CountOf(LogBucket.Info));
        Assert.Equal(1, bed.View.CountOf(LogBucket.Warning));
        Assert.Equal(1, bed.View.CountOf(LogBucket.Error));
        Assert.Equal("Debug 1", bed.Chip("console-debug").Text);
        Assert.Equal("Info 1", bed.Chip("console-info").Text);
        Assert.Equal("Warnings 1", bed.Chip("console-warnings").Text);
        Assert.Equal("Errors 1", bed.Chip("console-errors").Text);
    }

    /// The Debug chip shows and hides the trace and debug lines and no others, as the other
    /// chips leave them be; the critical lines go with Errors.
    [Fact]
    public void TheDebugChipHidesOnlyTheTraceAndDebugLines()
    {
        ConsoleBed bed = new ConsoleBed();
        bed.View.AddEntry(LogLevel.Trace, "A", "trace");
        bed.View.AddEntry(LogLevel.Debug, "A", "debug");
        bed.View.AddEntry(LogLevel.Information, "A", "info");
        bed.View.AddEntry(LogLevel.Warning, "A", "warn");
        bed.View.AddEntry(LogLevel.Error, "A", "error");
        bed.View.AddEntry(LogLevel.Critical, "A", "critical");
        Assert.Equal(2, bed.View.CountOf(LogBucket.Debug));
        Assert.Equal(2, bed.View.CountOf(LogBucket.Error));

        Button debug = bed.Chip("console-debug");

        // The sheet's colour for it.
        Assert.True(debug.HasClass("debug"));
        Assert.True(debug.HasClass("checked"));

        // Off.
        Assert.True(debug.HandleActivate());
        Assert.False(bed.View.IsBucketVisible(LogBucket.Debug));
        Assert.False(debug.HasClass("checked"));
        Assert.True(bed.View.IsBucketVisible(LogBucket.Info));
        Assert.True(bed.View.IsBucketVisible(LogBucket.Warning));
        Assert.True(bed.View.IsBucketVisible(LogBucket.Error));
        Assert.True(bed.Chip("console-info").HasClass("checked"));
        Assert.Equal(4, bed.View.ShownCount);
        Assert.Equal("[A] info", bed.View.ShownText(0));
        Assert.Equal("[A] critical", bed.View.ShownText(3));

        // Hidden while its chip is off, counted all the same.
        bed.View.AddEntry(LogLevel.Trace, "A", "trace2");
        Assert.Equal(4, bed.View.ShownCount);
        Assert.Equal("Debug 3", bed.Chip("console-debug").Text);

        // On again: in order.
        Assert.True(debug.HandleActivate());
        Assert.Equal(7, bed.View.ShownCount);
        Assert.Equal("[A] trace", bed.View.ShownText(0));
        Assert.Equal("[A] debug", bed.View.ShownText(1));
        Assert.Equal("[A] trace2", bed.View.ShownText(6));

        // Info's chip leaves the debug lines; Errors' takes the critical one with the errors.
        bed.View.SetBucketVisible(LogBucket.Info, false);
        Assert.Equal(6, bed.View.ShownCount);
        Assert.Equal("[A] debug", bed.View.ShownText(1));
        bed.View.SetBucketVisible(LogBucket.Info, true);
        bed.View.SetBucketVisible(LogBucket.Error, false);
        Assert.Equal(5, bed.View.ShownCount);
        Assert.Equal("[A] warn", bed.View.ShownText(3));
        Assert.Equal("[A] trace2", bed.View.ShownText(4));
    }

    [Fact]
    public void AChipHidesAndShowsItsLinesInTheirOrderTheSearchNarrowsThem()
    {
        ConsoleBed bed = new ConsoleBed();
        bed.View.AddEntry(LogLevel.Information, "A", "info");
        bed.View.AddEntry(LogLevel.Warning, "A", "warn");
        bed.View.AddEntry(LogLevel.Error, "A", "error");

        Button warnings = bed.Chip("console-warnings");
        Assert.True(warnings.HasClass("checked"));

        // Off.
        Assert.True(warnings.HandleActivate());
        Assert.False(bed.View.IsBucketVisible(LogBucket.Warning));
        Assert.False(warnings.HasClass("checked"));
        Assert.Equal(2, bed.View.ShownCount);
        Assert.Equal("[A] error", bed.View.ShownText(1));

        // Hidden while its chip is off, counted all the same.
        bed.View.AddEntry(LogLevel.Warning, "A", "warn2");
        Assert.Equal(2, bed.View.ShownCount);
        Assert.Equal(2, bed.View.CountOf(LogBucket.Warning));

        // On again: in order.
        Assert.True(warnings.HandleActivate());
        Assert.True(warnings.HasClass("checked"));
        Assert.Equal(4, bed.View.ShownCount);
        Assert.Equal("[A] warn", bed.View.ShownText(1));
        Assert.Equal("[A] warn2", bed.View.ShownText(3));

        // A call moves the chip too.
        bed.View.SetBucketVisible(LogBucket.Error, false);
        Assert.False(bed.Chip("console-errors").HasClass("checked"));
        bed.View.SetBucketVisible(LogBucket.Error, true);

        bed.View.SetSearch("WARN");
        Assert.Equal(2, bed.View.ShownCount);

        // The category is part of a line.
        bed.View.SetSearch("[a]");
        Assert.Equal(4, bed.View.ShownCount);
        bed.View.SetSearch("nowhere");
        Assert.Equal(0, bed.View.ShownCount);
        Assert.True(bed.Empty.Displayed);
        Assert.Equal("No line matches.", bed.Empty.Text);
        Assert.True(bed.Chip("console-clear-search").HandleActivate());
        Assert.Equal(4, bed.View.ShownCount);
    }

    [Fact]
    public void TheCapTrimsTheOldestASelectionKeptByEntryClearEmptiesIt()
    {
        ConsoleBed bed = new ConsoleBed();
        for (int i = 0; i < LogView.MaxEntries; i++)
        {
            bed.View.AddEntry(LogLevel.Information, "N",
                string.Create(CultureInfo.InvariantCulture, $"line {i}"));
        }

        ListView list = bed.List;

        // "line 10".
        list.SelectedItem = 10;
        bed.View.AddEntry(LogLevel.Information, "N", "one more");
        Assert.Equal(LogView.MaxEntries, bed.View.EntryCount);
        Assert.Equal("[N] line 1", bed.View.ShownText(0));

        // The same line, one up.
        Assert.True(list.IsItemSelected(9));
        Assert.Equal("[N] line 10", bed.View.SelectedText());

        Assert.True(bed.Chip("console-clear").HandleActivate());
        Assert.Equal(0, bed.View.EntryCount);
        Assert.Equal(0, bed.View.ShownCount);
        Assert.Equal(0, bed.View.CountOf(LogBucket.Info));
        Assert.Equal("Info", bed.Chip("console-info").Text);
        Assert.True(bed.Empty.Displayed);
        Assert.Equal("No messages yet.", bed.Empty.Text);
    }

    /// A line rolling off the cap leaves its level's count.
    [Fact]
    public void ALineTrimmedLeavesItsLevelsCount()
    {
        ConsoleBed bed = new ConsoleBed();
        bed.View.AddEntry(LogLevel.Error, "A", "e1");
        for (int i = 0; i < LogView.MaxEntries - 1; i++)
        {
            bed.View.AddEntry(LogLevel.Information, "N", "line");
        }

        Assert.Equal(1, bed.View.CountOf(LogBucket.Error));
        bed.View.AddEntry(LogLevel.Information, "N", "line");
        Assert.Equal(0, bed.View.CountOf(LogBucket.Error));
        Assert.Equal("Errors", bed.Chip("console-errors").Text);
        Assert.Equal(LogView.MaxEntries, bed.View.CountOf(LogBucket.Info));
        Assert.Equal("Info 1000", bed.Chip("console-info").Text);
    }

    [Fact]
    public void TheSelectedLinesCopiedOldestFirstOnePerLineCtrlCOnTheList()
    {
        ConsoleBed bed = new ConsoleBed();
        bed.View.AddEntry(LogLevel.Information, "A", "first");
        bed.View.AddEntry(LogLevel.Warning, "B", "second");
        bed.View.AddEntry(LogLevel.Error, "C", "third");

        int copied = 0;
        bed.View.SetOnCopied(lines => copied = lines);

        ListView list = bed.List;
        list.SelectAll();
        bed.View.CopySelection();
        Assert.Equal("[A] first\n[B] second\n[C] third", bed.Clipboard.Held);
        Assert.Equal(3, copied);

        list.ClearSelection();
        list.SelectedItem = 2;
        Assert.True(list.FocusElement());
        Assert.True(bed.Press(KeyCode.C, Events.KeyModCtrl));
        Assert.Equal("[C] third", bed.Clipboard.Held);

        // Rows picked out of order copy oldest first: Ctrl moves the keyboard, Ctrl+Space picks.
        Assert.True(bed.Press(KeyCode.Up, Events.KeyModCtrl));
        Assert.True(bed.Press(KeyCode.Up, Events.KeyModCtrl));
        Assert.True(bed.Press(KeyCode.Space, Events.KeyModCtrl));
        Assert.True(bed.Press(KeyCode.C, Events.KeyModCtrl));
        Assert.Equal("[A] first\n[C] third", bed.Clipboard.Held);
        Assert.Equal(2, copied);

        // Nothing selected copies nothing, and says nothing.
        list.ClearSelection();
        bed.Clipboard.Held = "kept";
        copied = 0;
        bed.View.CopySelection();
        Assert.Equal("kept", bed.Clipboard.Held);
        Assert.Equal(0, copied);
    }

    /// A filter keeps the selection of the lines it still shows; a hidden line's goes.
    [Fact]
    public void AFilterKeepsTheSelectionOfTheLinesStillShown()
    {
        ConsoleBed bed = new ConsoleBed();
        bed.View.AddEntry(LogLevel.Information, "A", "info");
        bed.View.AddEntry(LogLevel.Warning, "A", "warn");
        bed.View.AddEntry(LogLevel.Error, "A", "error");
        bed.List.SelectAll();
        bed.View.SetBucketVisible(LogBucket.Warning, false);
        Assert.True(bed.List.IsItemSelected(0));
        Assert.True(bed.List.IsItemSelected(1));
        Assert.Equal("[A] info\n[A] error", bed.View.SelectedText());

        bed.View.SetBucketVisible(LogBucket.Warning, true);

        // Hidden, it left the selection.
        Assert.False(bed.List.IsItemSelected(1));
        Assert.Equal("[A] info\n[A] error", bed.View.SelectedText());
    }

    /// Shift and the arrows extend ONE range from where it started, as far as the user goes:
    /// three presses down select four rows, one back up leaves three.
    [Fact]
    public void ShiftArrowsGrowAndShrinkOneRange()
    {
        ConsoleBed bed = new ConsoleBed();
        for (int i = 0; i < 6; i++)
        {
            bed.View.AddEntry(LogLevel.Information, "A",
                string.Create(CultureInfo.InvariantCulture, $"line{i}"));
        }

        ListView list = bed.List;
        list.SelectedItem = 1;
        Assert.True(list.FocusElement());
        _ = bed.Press(KeyCode.Down, Events.KeyModShift);
        _ = bed.Press(KeyCode.Down, Events.KeyModShift);
        _ = bed.Press(KeyCode.Down, Events.KeyModShift);
        Assert.Equal(4, list.SelectionCount);
        Assert.Equal("[A] line1\n[A] line2\n[A] line3\n[A] line4", bed.View.SelectedText());
        _ = bed.Press(KeyCode.Up, Events.KeyModShift);
        Assert.Equal("[A] line1\n[A] line2\n[A] line3", bed.View.SelectedText());

        // Past the anchor the range flips to the other side of it.
        _ = bed.Press(KeyCode.Up, Events.KeyModShift);
        _ = bed.Press(KeyCode.Up, Events.KeyModShift);
        _ = bed.Press(KeyCode.Up, Events.KeyModShift);
        Assert.Equal("[A] line0\n[A] line1", bed.View.SelectedText());

        // A plain arrow moves outright from where the range ended.
        _ = bed.Press(KeyCode.Down);
        Assert.Equal(1, list.SelectionCount);
        Assert.Equal("[A] line1", bed.View.SelectedText());
    }

    /// A copy the user asks for says so: the console's lines, and every other copy through the
    /// context, which warns instead when there is no clipboard to reach.
    [Fact]
    public void ACopyAnnouncesItself()
    {
        EditorContext context = new EditorContext();
        List<string> notices = [];
        context.OnNotice = (kind, message) => notices.Add(
            string.Create(CultureInfo.InvariantCulture, $"{kind}: {message}"));

        TestClipboard clipboard = new TestClipboard();
        Assert.True(context.CopyText(clipboard, "1234", "GUID"));
        Assert.Equal("1234", clipboard.Held);
        Assert.Equal("Success: Copied GUID", notices[^1]);
        Assert.False(context.CopyText(null, "x", "path"));
        Assert.Equal("Warning: Could not copy path to the clipboard", notices[^1]);

        context.CopyToEditorClipboard("component", [1, 2], "component 'Mesh'");
        Assert.Equal("component", context.ClipboardKind);
        Assert.Equal("Success: Copied component 'Mesh'", notices[^1]);
        Assert.Equal(2, context.ClipboardData("component").Length);

        // Another kind reads nothing.
        Assert.True(context.ClipboardData("entities").IsEmpty);

        // The console reports how many lines it copied.
        ConsoleBed bed = new ConsoleBed();
        int copied = 0;
        bed.View.SetOnCopied(lines => copied = lines);
        bed.View.AddEntry(LogLevel.Information, "A", "one");
        bed.View.AddEntry(LogLevel.Information, "A", "two");
        Assert.True(bed.List.FocusElement());
        _ = bed.Press(KeyCode.A, Events.KeyModCtrl);
        _ = bed.Press(KeyCode.C, Events.KeyModCtrl);
        Assert.Equal(2, copied);
        Assert.Equal("[A] one\n[A] two", bed.Clipboard.Held);
    }

    /// The search field narrows the lines as the user types, together with the chips, and
    /// applies to lines that arrive while it is set; its x shows with text and clears it.
    [Fact]
    public void TheSearchFieldNarrowsAsTheUserTypesItsXClearsIt()
    {
        ConsoleBed bed = new ConsoleBed();
        bed.View.AddEntry(LogLevel.Information, "Editor", "opened scene 'Main'");
        bed.View.AddEntry(LogLevel.Warning, "Resource", "bind failed for 6c26");
        bed.View.AddEntry(LogLevel.Error, "Editor", "Cook FAILED");

        TextField? field = bed.View.Content!.FindElement("console-search") as TextField;
        Button clear = bed.Chip("console-clear-search");
        Assert.NotNull(field);
        Assert.False(clear.Visible);

        Assert.True(field.FocusElement());
        _ = bed.Root.EventDispatcher.InjectText("failed");
        Assert.Equal("failed", bed.View.Search);

        // Either case.
        Assert.Equal(2, bed.View.ShownCount);
        Assert.Equal("[Resource] bind failed for 6c26", bed.View.ShownText(0));
        Assert.True(clear.Visible);

        // Together with the chips.
        bed.View.SetBucketVisible(LogBucket.Warning, false);
        Assert.Equal(1, bed.View.ShownCount);
        Assert.Equal("[Editor] Cook FAILED", bed.View.ShownText(0));
        bed.View.SetBucketVisible(LogBucket.Warning, true);

        // A new line shows only when it matches.
        bed.View.AddEntry(LogLevel.Information, "Editor", "saved");
        Assert.Equal(2, bed.View.ShownCount);
        bed.View.AddEntry(LogLevel.Information, "Editor", "retry failed");
        Assert.Equal(3, bed.View.ShownCount);

        // The x empties the field and shows every line again, and hides.
        Assert.True(clear.HandleActivate());
        Assert.Equal(string.Empty, field.Text);
        Assert.Equal(string.Empty, bed.View.Search);
        Assert.Equal(5, bed.View.ShownCount);
        Assert.False(clear.Visible);
    }

    /// Each row shows its line's time since the editor started and its text, in its level's
    /// colour (the sheet's, by the row's class).
    [Fact]
    public void EachRowShowsItsTimeAndItsLevelsColour()
    {
        ConsoleBed bed = new ConsoleBed();
        bed.SizeList(200.0f);
        bed.View.AddEntry(LogLevel.Debug, "A", "debug", new TimeSpan(0, 1, 5));
        bed.View.AddEntry(LogLevel.Information, "A", "info", new TimeSpan(1, 2, 3));
        bed.View.AddEntry(LogLevel.Warning, "A", "warn");
        bed.View.AddEntry(LogLevel.Critical, "A", "critical");
        bed.View.AddEntry(LogLevel.Trace, "A", "trace");
        bed.Layout();

        string[] times = ["00:01:05", "01:02:03", "00:00:00", "00:00:00", "00:00:00"];
        string[] levels = ["debug", "", "warning", "error", "debug"];
        string[] classes = ["debug", "warning", "error"];
        for (int i = 0; i < 5; i++)
        {
            ItemRow? row = bed.List.RowForItem(i);
            Assert.NotNull(row);
            UIWidget? content = row.Content as UIWidget;
            Assert.NotNull(content);
            Assert.True(content.HasClass("log-row"));
            Assert.Equal(times[i], ((Label)content.GetChildAt(0)!).Text);
            Assert.Equal(bed.View.ShownText(i), ((Label)content.GetChildAt(1)!).Text);
            foreach (string level in classes)
            {
                Assert.Equal(level == levels[i], content.HasClass(level));
            }
        }
    }

    /// The newest line is followed until the user scrolls up, and again once they are back at
    /// the bottom.
    [Fact]
    public void TheNewestLineIsFollowedUntilTheUserScrollsUp()
    {
        ConsoleBed bed = new ConsoleBed();
        bed.SizeList(100.0f);
        for (int i = 0; i < 50; i++)
        {
            bed.View.AddEntry(LogLevel.Information, "N",
                string.Create(CultureInfo.InvariantCulture, $"line {i}"));
        }

        bed.Layout();
        ListView list = bed.List;
        Assert.True(list.ScrollRange.Y > 0.0f);
        Assert.True(list.ScrollOffset.Y >= list.ScrollRange.Y - 0.5f);

        // The user scrolls up.
        list.ScrollOffset = new Float2(0.0f, 0.0f);
        bed.View.AddEntry(LogLevel.Information, "N", "while reading");
        bed.Layout();
        Assert.Equal(0.0f, list.ScrollOffset.Y);

        // Back at the bottom.
        list.ScrollOffset = new Float2(0.0f, list.ScrollRange.Y);
        float bottom = list.ScrollOffset.Y;
        bed.View.AddEntry(LogLevel.Information, "N", "followed again");
        bed.Layout();
        Assert.True(list.ScrollOffset.Y > bottom);
        Assert.True(list.ScrollOffset.Y >= list.ScrollRange.Y - 0.5f);
    }

    /// The list's menu: Copy (Ctrl+C, only with a selection), Select All, Clear.
    [Fact]
    public void TheListsMenuCopiesSelectsAllAndClears()
    {
        ConsoleBed bed = new ConsoleBed();
        bed.SizeList(200.0f);
        bed.View.AddEntry(LogLevel.Information, "A", "one");
        bed.View.AddEntry(LogLevel.Warning, "A", "two");
        Assert.True(bed.List.FocusElement());
        _ = bed.Root.EventDispatcher.InjectContextMenu();

        Menu? menu = bed.View.OpenMenu;
        Assert.NotNull(menu);
        Assert.Equal("Copy|Select All|-|Clear", MenuRows.Labels(menu));

        MenuItem? copy = MenuRows.ItemNamed(menu, "Copy");
        Assert.NotNull(copy);
        Assert.Equal("Ctrl+C", copy.Shortcut);

        // Nothing selected.
        Assert.False(copy.Enabled);
        Assert.True(MenuRows.ItemNamed(menu, "Select All")!.HandleActivate());
        Assert.Equal(2, bed.List.SelectionCount);

        Assert.True(bed.List.FocusElement());
        _ = bed.Root.EventDispatcher.InjectContextMenu();
        menu = bed.View.OpenMenu;
        Assert.NotNull(menu);
        copy = MenuRows.ItemNamed(menu, "Copy");
        Assert.NotNull(copy);
        Assert.True(copy.Enabled);
        Assert.True(copy.HandleActivate());
        Assert.Equal("[A] one\n[A] two", bed.Clipboard.Held);

        Assert.True(bed.List.FocusElement());
        _ = bed.Root.EventDispatcher.InjectContextMenu();
        menu = bed.View.OpenMenu;
        Assert.NotNull(menu);
        Assert.True(MenuRows.ItemNamed(menu, "Clear")!.HandleActivate());
        Assert.Equal(0, bed.View.EntryCount);
    }

    /// Under the editor's sheet every line is one fixed height (the sheet's `.log`), so
    /// scrolling moves the bar rather than resizing it.
    [Fact]
    public void UnderTheEditorsSheetEveryLineIsOneFixedHeight()
    {
        ConsoleBed bed = new ConsoleBed();
        EditorSheet sheet = new EditorSheet();
        for (int i = 0; i < 200; i++)
        {
            bed.View.AddEntry(LogLevel.Information, "N",
                string.Create(CultureInfo.InvariantCulture, $"line {i}"));
        }

        sheet.Apply(bed.Root);
        ListView list = bed.List;
        Assert.Equal(22.0f, list.RowHeight);

        float range = list.ScrollRange.Y;
        Assert.True(range > 0.0f, "the lines overflow the list");
        list.ScrollToItem(0);
        bed.Layout();
        Assert.Equal(0.0f, list.ScrollOffset.Y);
        Assert.True(System.Math.Abs(list.ScrollRange.Y - range) < 0.5f,
            "the content's height holds at the top");
    }

    /// Under the editor's sheet, lines arriving, the Console keeps its panel's height (its list
    /// does not grow past it: a scroller has no automatic minimum) and the wheel scrolls it up
    /// notch by notch, not pulled back down by each new line.
    [Fact]
    public void UnderTheEditorsSheetItKeepsItsPanelsHeightAndTheWheelScrollsItUpNotchByNotch()
    {
        ConsoleBed bed = new ConsoleBed();
        EditorSheet sheet = new EditorSheet();
        sheet.Apply(bed.Root);
        for (int i = 0; i < 100; i++)
        {
            bed.View.AddEntry(LogLevel.Information, "N",
                string.Create(CultureInfo.InvariantCulture, $"line {i}"));
        }

        sheet.Apply(bed.Root);
        ListView list = bed.List;
        Rect bounds = list.ScreenBounds;
        Float2 at = new Float2(bounds.X + 100.0f, bounds.Y + (bounds.Height * 0.5f));
        EventDispatcher d = bed.Root.EventDispatcher;
        _ = d.InjectMouseMove(at);

        // At the newest, following it.
        list.ScrollToItem(bed.View.ShownCount - 1);
        bed.Layout();
        Assert.True(System.Math.Abs(list.ScrollOffset.Y - list.ScrollRange.Y) < 0.5f,
            "at the bottom");

        float last = list.ScrollOffset.Y;
        for (int notch = 0; notch < 6; notch++)
        {
            // Up.
            _ = d.InjectMouseWheel(at, new Float2(0.0f, 1.0f));
            bed.View.AddEntry(LogLevel.Information, "N",
                string.Create(CultureInfo.InvariantCulture, $"more {notch}"));
            sheet.Apply(bed.Root);
            bed.Root.Context.Update(TimeSpan.FromSeconds(0.1));
            bed.Layout();
            Assert.True(list.Size.Y < 400.0f,
                $"its panel's height, not its rows': {list.Size.Y}");
            Assert.True(list.ScrollRange.Y > 0.0f);
            Assert.True(list.ScrollOffset.Y < last,
                $"notch {notch}: up, not pulled back down by the new line");
            last = list.ScrollOffset.Y;
        }
    }

    [Fact]
    public void ALinesReferencesThatCanBeFollowedShowAsLinksAClickFollowsADoubleClickOpens()
    {
        ConsoleBed bed = new ConsoleBed();
        List<(string Kind, bool Open)> followed = [];
        bed.View.SetFollow(reference => reference.Kind == LogReference.Source,
            (reference, open) => followed.Add((reference.Kind, open)));

        const string Message = "bad [x] at /p/a.as:3";
        LogReference source = LogReference.ForSource("/p/a.as", 3);
        source.Start = 11;
        source.Length = 9;

        // Nothing follows a node here.
        LogReference node = new LogReference(LogReference.Node)
        {
            Start = 0,
            Length = 3,
        };

        bed.View.AddEntry(LogLevel.Error, "Script", Message, default, [source, node]);
        bed.View.AddEntry(LogLevel.Information, "Script", "plain");

        Assert.Single(bed.View.ShownReferences(0));
        LogReference shown = bed.View.ShownReferences(0)[0];

        // A copy.
        Assert.NotSame(source, shown);

        // Past "[Script] ".
        Assert.Equal("/p/a.as:3",
            bed.View.ShownText(0).Substring(shown.Start, shown.Length));
        Assert.Equal("[[Script] bad [[x] at [u][link=0]/p/a.as:3[/link][/u]",
            bed.View.ShownMarkup(0));
        Assert.Equal(string.Empty, bed.View.ShownMarkup(1));
        Assert.Empty(bed.View.ShownReferences(1));

        Assert.True(bed.View.FollowReference(0, 0, false));
        Assert.True(bed.View.FollowFirst(0));

        // Nothing to follow.
        Assert.False(bed.View.FollowFirst(1));
        Assert.Equal(2, followed.Count);
        Assert.Equal(LogReference.Source, followed[0].Kind);
        Assert.False(followed[0].Open);
        Assert.True(followed[1].Open);
    }

    /// The Console in a GUI of its own, 800 by 400, with a clipboard the case reads.
    private sealed class ConsoleBed
    {
        internal ConsoleBed()
        {
            Root = GuiFixtures.NewScene(800.0f, 400.0f);
            Root.EventDispatcher.Clipboard = Clipboard;
            View = new LogView(MarkupFixtures.LoadMarkup(LogView.MarkupPath));
            Assert.NotNull(View.Content);
            View.Content.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(800.0f);
                s.Height = LayoutLength.Px(400.0f);
            });

            Root.AddChild(View.Content);
        }

        internal SceneRoot Root { get; }

        internal TestClipboard Clipboard { get; } = new TestClipboard();

        internal LogView View { get; }

        internal ListView List => View.List!;

        internal Label Empty => (Label)View.Content!.FindElement("console-empty")!;

        internal Button Chip(string id) => (Button)View.Content!.FindElement(id)!;

        internal bool Press(KeyCode key, uint modifiers = 0) =>
            Root.EventDispatcher.InjectKeyDown((uint)key, modifiers);

        /// The list a fixed 800 by `height`, so it scrolls and realises its rows; laid out.
        internal void SizeList(float height)
        {
            List.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(800.0f);
                s.Height = LayoutLength.Px(height);
            });

            Layout();
        }

        internal void Layout()
        {
            Root.UpdateLayout();
            Root.UpdateLayout();
        }
    }
}
