using System.Collections.Generic;
using Diligent.Core;
using Xunit;
using static Diligent.GUI.ToolkitTests.ToolkitFixtures;

namespace Diligent.GUI.ToolkitTests;

/// A tool bar `width` across and 28 tall in a root 800 by 600.
public sealed class ToolBed
{
    public ToolBed(float width = 200.0f)
    {
        Root = NewRoot(800.0f, 600.0f);
        Root.AddChild(Bar);
        Width(width);
    }

    public SceneRoot Root { get; }

    public ToolBar Bar { get; } = new ToolBar();

    public EventDispatcher? D => Root.EventDispatcher;

    public void Width(float width)
    {
        Bar.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(width);
            s.Height = LayoutLength.Px(28.0f);
        });

        Lay();
    }

    public void Lay() => Root.UpdateLayout();

    public void Frame() => ToolkitFixtures.Frame(Root);

    /// A button of a size of its own (no sheet, no font).
    public ToolButton Button(float width = 40.0f)
    {
        ToolButton b = new ToolButton();
        b.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(width);
            s.Height = LayoutLength.Px(24.0f);
        });

        Bar.AddChild(b);
        return b;
    }

    public Separator Line()
    {
        Separator s = new Separator();
        Bar.AddChild(s);
        return s;
    }

    // The Beef's bed held what it made and released it; nothing owns a widget here, so the tests
    // make theirs directly and its Hold is gone.
}

/// The tool bar: its buttons name commands and show what the command says (label, keys, checked,
/// why it is disabled) in their tooltips; what does not fit goes into an overflow menu, the lowest
/// priority then the last first, separators only between shown items, a widget no menu row can
/// stand for never going; drop-down and split menu buttons; a column, right to left, and markup.
public class ToolBarTests
{
    [Fact]
    public void AButtonBoundToACommandShowsItsIconAloneItsTooltipTheLabelTheKeysAndWhyItIsDisabled()
    {
        ToolBed bed = new ToolBed();
        ToolButton save = bed.Button();
        save.Icon = "save.svg";
        _ = bed.Root.OnCommand("file.save", (ref CommandEvent command) => { });
        Command definition = bed.Root.Context.DefineCommand("file.save");
        definition.Label = "Save";
        definition.DisabledReason = "Nothing to save";
        Assert.True(bed.Root.Context.Keymap.Bind("ctrl-s", "file.save"));
        save.Command = "file.save";
        bed.Frame();

        Assert.Equal("Save", save.Label);
        Assert.NotNull(save.TextPart);

        // An icon: its text does not show.
        Assert.False(save.TextPart!.Displayed);
        Assert.Equal("Save (Ctrl+S)", save.TooltipText);

        definition.Enabled = false;
        bed.Frame();
        Assert.False(save.Enabled);
        Assert.Equal("Save (Ctrl+S)\nNothing to save", save.TooltipText);

        // Asked: its text beside its icon.
        save.ShowsText = true;
        Assert.True(save.TextPart.Displayed);

        // Its own tooltip wins.
        save.Tooltip = "Write the scene";
        Assert.Equal("Write the scene", save.TooltipText);

        // With no icon its text shows.
        ToolButton plain = bed.Button();
        plain.Text = "Build";
        Assert.True(plain.TextPart!.Displayed);
        Assert.Equal("Build", plain.TooltipText);
    }

    [Fact]
    public void WhatDoesNotFitOverflowsTheLowestPriorityFirstThenTheLastTheOverflowButtonAtTheEnd()
    {
        // 192 inside its padding.
        ToolBed bed = new ToolBed(200.0f);
        List<ToolButton> b = [];
        for (int i = 0; i < 6; i++)
        {
            b.Add(bed.Button());
        }

        b[1].OverflowPriority = -1;
        bed.Lay();

        // Six of 40 with gaps of 2 ask 250; four fit with the overflow button (12) after them.
        Assert.False(b[1].Visible);
        Assert.False(b[5].Visible);
        Assert.True(b[0].Visible);
        Assert.True(b[2].Visible);
        Assert.True(b[4].Visible);
        Assert.Equal(2, bed.Bar.Overflowed.Count);

        // In bar order.
        Assert.Same(b[1], bed.Bar.Overflowed[0]);
        Assert.Same(b[5], bed.Bar.Overflowed[1]);
        Node overflow = bed.Bar.OverflowButton;
        Assert.True(overflow.Visible);
        CheckNear(b[0].Position.X, 4.0f);

        // The hidden one leaves no gap.
        CheckNear(b[2].Position.X, 46.0f);

        // At the end.
        CheckNear(overflow.Position.X + overflow.Size.X, 196.0f);

        // Room again: everything shows, and no overflow button.
        bed.Width(400.0f);
        foreach (ToolButton button in b)
        {
            Assert.True(button.Visible);
        }

        Assert.Empty(bed.Bar.Overflowed);
        Assert.False(overflow.Visible);
    }

    [Fact]
    public void AnItemThatMayShrinkToAMinimumOfItsOwnGivesUpItsRoomBeforeAnyToolOverflows()
    {
        // 192 inside its padding.
        ToolBed bed = new ToolBed(200.0f);
        List<ToolButton> b = [];
        for (int i = 0; i < 3; i++)
        {
            b.Add(bed.Button());
        }

        // A long status, 160 wide, that shrinks and may go to nothing (min-width: 0, as a label
        // that ellipsizes); three tools of 40 with gaps of 2 beside it ask 290.
        UIWidget status = new UIWidget();
        status.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(160.0f);
            s.Height = LayoutLength.Px(20.0f);
            s.MinWidth = LayoutLength.Px(0.0f);
            s.Shrink = 1.0f;
        });

        bed.Bar.AddChild(status);
        bed.Lay();
        foreach (ToolButton button in b)
        {
            Assert.True(button.Visible, "no tool went to the overflow menu");
        }

        Assert.Empty(bed.Bar.Overflowed);
        Assert.False(bed.Bar.OverflowButton.Visible);

        // What is left: 66.
        CheckNear(status.Size.X, 192.0f - (3 * 40.0f) - (3 * 2.0f));

        // Below its minimum it holds, and only then do tools overflow.
        status.EditLayoutStyle(s => s.MinWidth = LayoutLength.Px(100.0f));
        bed.Lay();
        CheckNear(status.Size.X, 100.0f);
        Assert.NotEmpty(bed.Bar.Overflowed);

        // With an automatic minimum (its content) it never shrinks: the tools overflow as before.
        status.EditLayoutStyle(s => s.MinWidth = default);
        bed.Lay();
        CheckNear(status.Size.X, 160.0f);
    }

    [Fact]
    public void ASeparatorShowsOnlyBetweenShownItemsAWidgetNoMenuRowStandsForNeverOverflows()
    {
        ToolBed bed = new ToolBed(400.0f);

        // Nothing before it.
        Separator lead = bed.Line();
        _ = bed.Button();
        Separator between = bed.Line();

        // Right after another.
        Separator twice = bed.Line();
        _ = bed.Button();

        // Nothing after it.
        Separator trailing = bed.Line();
        bed.Lay();
        Assert.False(lead.Visible);
        Assert.True(between.Visible);
        Assert.False(twice.Visible);
        Assert.False(trailing.Visible);

        // The separators left out.
        Assert.Equal(3, bed.Bar.Overflowed.Count);

        // But no item: nothing overflows.
        Assert.False(bed.Bar.OverflowButton.Visible);

        // A field wider than the bar: the buttons go, the field stays.
        ToolBed narrow = new ToolBed(100.0f);
        ToolButton button = narrow.Button();
        Panel field = new Panel();
        field.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(150.0f);
            s.Height = LayoutLength.Px(20.0f);
        });

        narrow.Bar.AddChild(field);
        narrow.Lay();
        Assert.False(button.Visible);
        Assert.True(field.Visible);
    }

    [Fact]
    public void TheOverflowMenuStandsForEachButtonACommandsRowWithItsCheckedStateAClicksRow()
    {
        // Two fit with the overflow button.
        ToolBed bed = new ToolBed(110.0f);
        ToolButton first = bed.Button();
        _ = bed.Button();
        ToolButton grid = bed.Button();
        ToolButton snap = bed.Button();
        int grids = 0;
        int snaps = 0;
        _ = bed.Root.OnCommand("view.grid", (ref CommandEvent command) => grids++);
        Command definition = bed.Root.Context.DefineCommand("view.grid");
        definition.Label = "Grid";
        definition.Checked = true;
        grid.IsToggle = true;
        grid.Command = "view.grid";
        snap.Text = "Snap";
        snap.SetOnClick(() => snaps++);
        bed.Frame();
        Assert.False(grid.Visible);
        Assert.False(snap.Visible);

        Float2 barSize = bed.Bar.Size;
        Float2 firstAt = first.Position;
        Click(bed.D!, Middle(bed.Bar.OverflowButton));
        bed.Frame();
        Menu? menu = bed.Bar.OverflowMenu;
        Assert.NotNull(menu);

        // The open menu is the bar's child (in the top layer), not one of its items.
        Assert.Same(bed.Bar, menu!.Parent);
        CheckNear(bed.Bar.Size.Y, barSize.Y);
        CheckNear(first.Position.X, firstAt.X);
        Assert.True(first.Visible);
        Assert.Equal(2, bed.Bar.Overflowed.Count);
        List<MenuItem> rows = [];
        Collect(menu, rows);
        Assert.Equal(2, rows.Count);

        // The command's label.
        Assert.Equal("Grid", rows[0].Text);
        Assert.True(rows[0].Checkable);
        Assert.True(rows[0].Checked);
        Assert.Equal("Snap", rows[1].Text);

        Click(bed.D!, Middle(rows[0]));
        bed.Frame();
        Assert.Equal(1, grids);

        // Picked: it closed.
        Assert.Null(bed.Bar.OverflowMenu);

        Click(bed.D!, Middle(bed.Bar.OverflowButton));
        bed.Frame();
        rows.Clear();
        Collect(bed.Bar.OverflowMenu!, rows);
        Assert.Equal(2, rows.Count);
        Click(bed.D!, Middle(rows[1]));
        Assert.Equal(1, snaps);
    }

    [Fact]
    public void ADropDownOpensItsMenuOnAClickASplitButtonRunsItsCommandItsArrowOpensTheMenu()
    {
        ToolBed bed = new ToolBed(400.0f);
        ToolMenuButton drop = new ToolMenuButton();
        drop.Text = "Add";
        _ = drop.Menu.AddItem("Cube", () => { });
        bed.Bar.AddChild(drop);
        ToolMenuButton split = new ToolMenuButton();
        split.Text = "Play";
        split.IsSplit = true;
        int plays = 0;
        split.SetOnClick(() => plays++);
        _ = split.Menu.AddItem("Play from here", () => { });
        bed.Bar.AddChild(split);
        ToolMenuButton[] both = [drop, split];
        foreach (ToolMenuButton b in both)
        {
            b.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(80.0f);
                s.Height = LayoutLength.Px(24.0f);
            });
        }

        bed.Frame();

        Click(bed.D!, Middle(drop));
        bed.Frame();
        Assert.NotNull(drop.GetOpenMenu());
        drop.Menu.Close();
        bed.Frame();

        // The body runs it; the arrow opens the menu.
        Click(bed.D!, split.ConvertToWorldSpace(new Float2(10.0f, 12.0f)));
        bed.Frame();
        Assert.Equal(1, plays);
        Assert.Null(split.GetOpenMenu());
        Click(bed.D!, Middle(split.ArrowPart));
        bed.Frame();
        Assert.Equal(1, plays);
        Assert.NotNull(split.GetOpenMenu());
    }

    [Fact]
    public void InAColumnItsItemsRunDownAndOverflowAtTheBottomRightToLeftTheyStartAtTheRight()
    {
        ToolBed bed = new ToolBed(36.0f);
        bed.Bar.IsVertical = true;
        bed.Bar.EditLayoutStyle(s => s.Height = LayoutLength.Px(100.0f));
        ToolButton a = bed.Button(28.0f);
        ToolButton b = bed.Button(28.0f);
        _ = bed.Button(28.0f);
        ToolButton d = bed.Button(28.0f);
        bed.Lay();
        CheckNear(a.Position.Y, 2.0f);

        // 24 tall and a gap of 2.
        CheckNear(b.Position.Y, 28.0f);
        Assert.False(d.Visible);
        Assert.True(bed.Bar.OverflowButton.Visible);

        ToolBed rtl = new ToolBed(400.0f);
        rtl.Root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        ToolButton first = rtl.Button();
        ToolButton second = rtl.Button();
        rtl.Lay();
        CheckNear(first.Position.X + first.Size.X, 396.0f);
        CheckNear(second.Position.X + second.Size.X, 354.0f);
    }

    [Fact]
    public void MarkupMakesABarOfToolButtonsASeparatorAndAMenuButtonWhoseChildrenAreItsMenus()
    {
        Node? made = Load(
            "<ToolBar orientation=\"horizontal\">\n"
            + "    <ToolButton command=\"file.save\" icon=\"save.svg\" overflow-priority=\"2\"/>\n"
            + "    <Separator/>\n"
            + "    <ToolMenuButton text=\"Add\" split=\"true\">\n"
            + "        <MenuItem text=\"Cube\"/>\n"
            + "        <MenuItem text=\"Sphere\"/>\n"
            + "    </ToolMenuButton>\n"
            + "</ToolBar>");
        Assert.NotNull(made);
        ToolBar? bar = made as ToolBar;
        Assert.NotNull(bar);
        List<ToolButton> buttons = [];
        Collect(bar!, buttons);
        Assert.Equal(2, buttons.Count);
        Assert.Equal("file.save", buttons[0].Command);
        Assert.Equal(2, buttons[0].OverflowPriority);
        ToolMenuButton? add = buttons[1] as ToolMenuButton;
        Assert.NotNull(add);
        Assert.True(add!.IsSplit);
        List<MenuItem> rows = [];
        Collect(add.Menu, rows);
        Assert.Equal(2, rows.Count);
    }

    [Fact]
    public void MarkupsVerticalBarStaysAColumnThroughARestyleItsSeparatorsLyingAcross()
    {
        Node? made = Load(
            "<ToolBar orientation=\"vertical\" height=\"200\">\n"
            + "    <ToolButton text=\"A\"/>\n"
            + "    <Separator/>\n"
            + "    <ToolButton text=\"B\"/>\n"
            + "</ToolBar>");
        ToolBar? bar = made as ToolBar;
        Assert.NotNull(bar);
        SceneRoot root = NewRoot(400.0f, 400.0f);
        root.AddChild(bar!);
        StyleManager styles = new StyleManager();
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(Toolkit.ToolkitSheetCSS(), sheet);
        styles.UserAgentSheet = sheet;
        styles.ApplyTree(root);

        // And again: a restyle keeps it.
        styles.ApplyTree(root);
        root.UpdateLayout();
        Assert.True(bar!.IsVertical);
        Assert.Equal("vertical", bar.OrientationName);
        List<ToolButton> buttons = [];
        Collect(bar, buttons);
        Assert.Equal(2, buttons.Count);

        // One below the other.
        Assert.True(buttons[1].Position.Y > buttons[0].Position.Y);
        CheckNear(buttons[1].Position.X, buttons[0].Position.X);
        List<Separator> lines = [];
        Collect(bar, lines);
        Assert.Single(lines);

        // It lies across a column.
        Assert.False(lines[0].IsVertical);
    }

    [Fact]
    public void AnItemsBoxSitsInsideItsMarginsASeparatorASheetMakesShorterIsCentredNotStretched()
    {
        ToolBed bed = new ToolBed(400.0f);
        ToolButton a = bed.Button();
        Separator line = bed.Line();
        ToolButton b = bed.Button();
        line.EditLayoutStyle(s =>
        {
            s.Margin = new Thickness(4.0f, 0.0f, 4.0f, 0.0f);
            s.Width = LayoutLength.Px(1.0f);
            s.Height = LayoutLength.Px(12.0f);
        });

        bed.Lay();
        Assert.True(line.Visible);
        float aEnd = a.Position.X + a.Size.X;

        // Its own width, not its slot with its margins.
        CheckNear(line.Size.X, 1.0f);

        // Past the gap and its margin.
        CheckNear(line.Position.X, aEnd + 2.0f + 4.0f);

        // Its slot: 4 + 1 + 4.
        CheckNear(b.Position.X, aEnd + 2.0f + 9.0f + 2.0f);

        // Its height, not the bar's.
        CheckNear(line.Size.Y, 12.0f);
        float content = 28.0f - bed.Bar.Padding.TotalVertical;
        CheckNear(line.Position.Y, bed.Bar.Padding.Top + ((content - 12.0f) * 0.5f));

        // With no height of its own it stands across the whole bar, inside its margins.
        line.EditLayoutStyle(s => s.Height = default);
        bed.Lay();
        CheckNear(line.Size.Y, content);
    }

    // Further cases: the orientation's name either way, and a disabled reason's line with no keys.
    [Fact]
    public void TheOrientationReadsBackAndATooltipWithNoKeysHasOnlyTheReason()
    {
        ToolBed bed = new ToolBed(400.0f);
        Assert.Equal("horizontal", bed.Bar.OrientationName);
        bed.Bar.OrientationName = "vertical";
        Assert.True(bed.Bar.IsVertical);
        Assert.Equal(FlexDirection.Column, bed.Bar.LayoutStyle.Direction);
        bed.Bar.OrientationName = "sideways";
        Assert.False(bed.Bar.IsVertical);

        ToolButton button = bed.Button();
        _ = bed.Root.OnCommand("edit.cut", (ref CommandEvent command) => { });
        Command definition = bed.Root.Context.DefineCommand("edit.cut");
        definition.Label = "Cut";
        definition.DisabledReason = "Nothing selected";
        definition.Enabled = false;
        button.Command = "edit.cut";
        bed.Frame();
        Assert.Equal("Cut\nNothing selected", button.TooltipText);
    }
}
