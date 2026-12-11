using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Fonts;
using Xunit;
using static Diligent.GUI.ToolkitTests.ToolkitFixtures;

namespace Diligent.GUI.ToolkitTests;

/// A bar 400 wide at the root's top-left, over a path of five segments.
public sealed class BreadcrumbBed
{
    public BreadcrumbBed(float width = 400.0f)
    {
        Root = NewRoot(800.0f, 600.0f);
        Root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        Bar.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(width);
            s.Height = LayoutLength.Px(24.0f);
        });

        Root.AddChild(Bar);
        Bar.SetPath("/home/robert/Projects/Game");
        Fonts();
        Bar.SetOnNavigate(item => Went.Add(item.Id));
        Frame();
    }

    public CachedFont Font { get; } = new CachedFont(new SixFont(), null!);

    public SceneRoot Root { get; }

    public BreadcrumbBar Bar { get; } = new BreadcrumbBar();

    public List<string> Went { get; } = [];

    public EventDispatcher D => Root.EventDispatcher!;

    public static Float2 Middle(Node node)
    {
        ArgumentNullException.ThrowIfNull(node);

        Rect r = node.ScreenBounds;
        return new Float2(r.X + (r.Width * 0.5f), r.Y + (r.Height * 0.5f));
    }

    /// The menu's items' texts, in order, into `outTexts`.
    public static void MenuTexts(Menu menu, List<string> outTexts)
    {
        ArgumentNullException.ThrowIfNull(menu);
        ArgumentNullException.ThrowIfNull(outTexts);

        for (int i = 0; i < menu.ChildCount; i++)
        {
            if (menu.GetChildAt(i) is MenuItem item)
            {
                outTexts.Add(item.Text);
            }
        }
    }

    public static MenuItem? MenuItemAt(Menu menu, int at)
    {
        ArgumentNullException.ThrowIfNull(menu);

        int n = 0;
        for (int i = 0; i < menu.ChildCount; i++)
        {
            if ((menu.GetChildAt(i) is MenuItem item) && (n++ == at))
            {
                return item;
            }
        }

        return null;
    }

    /// The mock font on what shows text (a font object is not inherited; a family name is, through
    /// a font service the bed has none of).
    public void Fonts()
    {
        Bar.OverflowButton.Font = Font;
        for (int i = 0; i < Bar.ItemCount; i++)
        {
            Bar.SegmentAt(i).Font = Font;
        }
    }

    /// A frame: styles (the bar's font reaching its segments), then layout.
    public void Frame() => ToolkitFixtures.Frame(Root);

    public void Click(Float2 at) => ToolkitFixtures.Click(D, at);

    public void Key(KeyCode key) => _ = D.InjectKeyDown((uint)key);
}

/// The breadcrumb bar: segments carrying their target, from items or a path; a click navigating on
/// release, the current segment inert; the segments that do not fit folded from the root into a "…"
/// menu; one tab stop, the arrows moving along it; right to left, run the other way with the
/// chevrons turned. Its chevrons' menus of children, its segments' drops, and its path edited as
/// text.
public class BreadcrumbBarTests
{
    [Fact]
    public void SegmentsFromAPathEachCarryingThePathUpToItTheLastTheCurrentOne()
    {
        BreadcrumbBed bed = new BreadcrumbBed();
        Assert.Equal(5, bed.Bar.ItemCount);
        Assert.Equal("/", bed.Bar.ItemAt(0).Text);
        Assert.Equal("/", bed.Bar.ItemAt(0).Id);
        Assert.Equal("robert", bed.Bar.ItemAt(2).Text);
        Assert.Equal("/home/robert", bed.Bar.ItemAt(2).Id);
        Assert.Equal("/home/robert", bed.Bar.ItemAt(2).Tooltip);
        Assert.Equal("/home/robert/Projects/Game", bed.Bar.ItemAt(4).Id);
        Assert.True(bed.Bar.SegmentAt(4).HasClass("current"));
        Assert.False(bed.Bar.SegmentAt(3).HasClass("current"));
        Assert.Equal("current", bed.Bar.SegmentAt(4).AccessDescription);
        Assert.Empty(bed.Bar.SegmentAt(3).AccessDescription);

        // A drive is a segment of its own; empty parts are skipped.
        bed.Bar.SetPath("C:/Users//me/");
        Assert.Equal(3, bed.Bar.ItemCount);
        Assert.Equal("C:", bed.Bar.ItemAt(0).Text);
        Assert.Equal("C:/Users", bed.Bar.ItemAt(1).Id);
        Assert.Equal("C:/Users//me", bed.Bar.ItemAt(2).Id);

        // Given items, as they are (an icon and a tooltip the application's).
        BreadcrumbItem content = new BreadcrumbItem("g1", "Content", "All content");
        BreadcrumbItem models = new BreadcrumbItem("g7", "models");
        BreadcrumbItem[] items = [content, models];
        bed.Bar.SetItems(items);
        bed.Frame();
        Assert.Equal(2, bed.Bar.ItemCount);
        Assert.Equal("All content", bed.Bar.SegmentAt(0).TooltipText);
        Assert.True(bed.Bar.SegmentAt(1).HasClass("current"));
    }

    [Fact]
    public void AClickNavigatesOnReleaseWithTheSegmentsItemTheCurrentSegmentIsInert()
    {
        BreadcrumbBed bed = new BreadcrumbBed();
        Float2 home = BreadcrumbBed.Middle(bed.Bar.SegmentAt(1));
        _ = bed.D.InjectMouseMove(home);
        _ = bed.D.InjectMouseDown(home, MouseButton.Left);

        // Not on the press.
        Assert.Empty(bed.Went);
        _ = bed.D.InjectMouseUp(home, MouseButton.Left);
        Assert.Single(bed.Went);
        Assert.Equal("/home", bed.Went[0]);

        bed.Click(BreadcrumbBed.Middle(bed.Bar.SegmentAt(4)));
        Assert.Single(bed.Went);
        Assert.False(bed.Bar.Navigate(4));
        Assert.True(bed.Bar.Navigate(0));
        Assert.Equal("/", bed.Went[^1]);

        // Laid out in order, a chevron between each two.
        for (int i = 1; i < 5; i++)
        {
            Assert.True(
                bed.Bar.SeparatorBefore(i).ScreenBounds.X
                    >= (bed.Bar.SegmentAt(i - 1).ScreenBounds.Right - 0.5f));
            Assert.True(
                bed.Bar.SegmentAt(i).ScreenBounds.X
                    >= (bed.Bar.SeparatorBefore(i).ScreenBounds.Right - 0.5f));
        }

        Assert.Equal(0, bed.Bar.FoldedCount);
        Assert.False(bed.Bar.OverflowButton.Visible);
    }

    [Fact]
    public void WhatDoesNotFitFoldsFromTheRootIntoTheOverflowMenuTheCurrentSegmentKept()
    {
        BreadcrumbBed bed = new BreadcrumbBed(150.0f);
        int folded = bed.Bar.FoldedCount;
        Assert.True(folded > 0);
        Assert.True(folded < 5);
        Assert.True(bed.Bar.OverflowButton.Visible);
        for (int i = 0; i < folded; i++)
        {
            Assert.False(bed.Bar.SegmentAt(i).Visible);
        }

        for (int i = folded; i < 5; i++)
        {
            Assert.True(bed.Bar.SegmentAt(i).Visible);
        }

        // Everything shown inside the bar, the "…" first.
        Rect barAt = bed.Bar.ContentBounds;
        Assert.True(bed.Bar.SegmentAt(4).ScreenBounds.Right <= (barAt.Right + 0.5f));
        Assert.True(
            bed.Bar.OverflowButton.ScreenBounds.X
                < bed.Bar.SegmentAt(folded).ScreenBounds.X);

        // Its menu lists the folded ones; choosing one navigates there.
        bed.Click(BreadcrumbBed.Middle(bed.Bar.OverflowButton));
        Menu? menu = bed.Bar.GetOpenMenu();
        Assert.NotNull(menu);
        int items = 0;
        MenuItem? firstItem = null;
        for (int i = 0; i < menu!.ChildCount; i++)
        {
            if (menu.GetChildAt(i) is MenuItem item)
            {
                firstItem ??= item;
                items++;
            }
        }

        Assert.Equal(folded, items);
        Assert.NotNull(firstItem);
        Assert.Equal("/", firstItem!.Text);
        _ = firstItem.HandleActivate();
        Assert.Single(bed.Went);
        Assert.Equal("/", bed.Went[0]);

        // Too narrow for even the current one: it takes what is left.
        bed.Bar.EditLayoutStyle(s => s.Width = LayoutLength.Px(60.0f));
        bed.Frame();
        Assert.Equal(4, bed.Bar.FoldedCount);
        Assert.True(
            bed.Bar.SegmentAt(4).ScreenBounds.Right
                <= (bed.Bar.ScreenBounds.Right + 0.5f));
    }

    [Fact]
    public void OneTabStopTheCurrentSegmentLeftRightHomeAndEndMoveAlongItReturnNavigates()
    {
        BreadcrumbBed bed = new BreadcrumbBed();
        for (int i = 0; i < 4; i++)
        {
            Assert.False(bed.Bar.SegmentAt(i).TabFocusable);
        }

        Assert.True(bed.Bar.SegmentAt(4).TabFocusable);
        bed.Bar.SegmentAt(4).RequestFocus();
        bed.Key(KeyCode.Left);
        Assert.True(bed.Bar.SegmentAt(3).IsFocused);

        // The tab stop goes with it.
        Assert.True(bed.Bar.SegmentAt(3).TabFocusable);
        Assert.False(bed.Bar.SegmentAt(4).TabFocusable);
        bed.Key(KeyCode.Return);
        Assert.Single(bed.Went);
        Assert.Equal("/home/robert/Projects", bed.Went[0]);
        bed.Key(KeyCode.Home);
        Assert.True(bed.Bar.SegmentAt(0).IsFocused);

        // At the start, it stays.
        bed.Key(KeyCode.Left);
        Assert.True(bed.Bar.SegmentAt(0).IsFocused);
        bed.Key(KeyCode.End);
        Assert.True(bed.Bar.SegmentAt(4).IsFocused);
        bed.Key(KeyCode.Right);
        Assert.True(bed.Bar.SegmentAt(4).IsFocused);
    }

    [Fact]
    public void RightToLeftItsSegmentsRunFromTheRightItsChevronsTurnedLeftTowardTheCurrentOne()
    {
        BreadcrumbBed bed = new BreadcrumbBed();
        bed.Root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        bed.Frame();
        Assert.True(
            bed.Bar.SegmentAt(0).ScreenBounds.X > bed.Bar.SegmentAt(4).ScreenBounds.X);
        Assert.True(
            bed.Bar.SegmentAt(0).ScreenBounds.Right
                <= (bed.Bar.ScreenBounds.Right + 0.5f));
        Assert.True(bed.Bar.SeparatorBefore(1).IsMirrored);
        bed.Bar.SegmentAt(2).RequestFocus();

        // Toward the inline end.
        bed.Key(KeyCode.Left);
        Assert.True(bed.Bar.SegmentAt(3).IsFocused);
    }

    [Fact]
    public void GivenChildrenAChevronOpensTheMenuOfTheSegmentBeforeItDownOnASegmentToo()
    {
        BreadcrumbBed bed = new BreadcrumbBed();

        // Without a callback, the chevrons are marks a click passes through.
        Assert.False(bed.Bar.SeparatorBefore(2).HitTestVisible);
        List<string> asked = [];
        bed.Bar.SetOnChildren((of, children) =>
        {
            asked.Add(of.Id);
            children.Add(
                new BreadcrumbItem(
                    string.Create(CultureInfo.InvariantCulture, $"{of.Id}/alpha"),
                    "alpha"));
            children.Add(
                new BreadcrumbItem(
                    string.Create(CultureInfo.InvariantCulture, $"{of.Id}/beta"),
                    "beta"));
        });

        bed.Frame();
        Assert.True(bed.Bar.SeparatorBefore(2).HitTestVisible);
        Assert.True(bed.Bar.SeparatorBefore(2).HasClass("menu"));
        Assert.Equal(1, bed.Bar.SeparatorBefore(2).Owner);

        // The chevron between "home" and "robert" lists what lies in "home".
        bed.Click(BreadcrumbBed.Middle(bed.Bar.SeparatorBefore(2)));
        Assert.Single(asked);
        Assert.Equal("/home", asked[0]);
        Menu? menu = bed.Bar.GetOpenMenu();
        Assert.NotNull(menu);
        List<string> texts = [];
        BreadcrumbBed.MenuTexts(menu!, texts);
        Assert.Equal(2, texts.Count);
        Assert.Equal("beta", texts[1]);
        _ = BreadcrumbBed.MenuItemAt(menu!, 1)!.HandleActivate();
        Assert.Single(bed.Went);
        Assert.Equal("/home/beta", bed.Went[0]);
        Assert.Null(bed.Bar.GetOpenMenu());

        // Down on the focused current segment lists its own children.
        bed.Bar.SegmentAt(4).RequestFocus();
        bed.Key(KeyCode.Down);
        Assert.Equal(2, asked.Count);
        Assert.Equal("/home/robert/Projects/Game", asked[1]);
        Assert.NotNull(bed.Bar.GetOpenMenu());
        bed.D.CloseAllPopups();

        // No children: no menu.
        bed.Bar.SetOnChildren((of, children) => { });
        Assert.False(bed.Bar.OpenChildren(1, bed.Bar.SeparatorBefore(2)));
    }

    [Fact]
    public void SegmentsButTheCurrentTakeDropsOfTheBarsTypesTheApplicationToldWhich()
    {
        BreadcrumbBed bed = new BreadcrumbBed();
        Panel source = new Panel();
        source.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(60.0f);
            s.Height = LayoutLength.Px(40.0f);
        });

        string type = "asset";
        source.SetDragSource(r =>
        {
            r.Payload.Type = type;
            r.Payload.Label = "fox.glb";
            return true;
        });

        bed.Root.AddChild(source);
        bed.Frame();
        bed.Bar.SetSegmentDropTypes("asset files");
        List<string> dropped = [];
        bed.Bar.SetOnSegmentDrop((item, payload, effect) => dropped.Add(
            string.Create(
                CultureInfo.InvariantCulture, $"{item.Id} <- {payload.Label}")));

        void DragTo(Float2 to)
        {
            Float2 from = BreadcrumbBed.Middle(source);
            _ = bed.D.InjectMouseMove(from);
            _ = bed.D.InjectMouseDown(from, MouseButton.Left);
            _ = bed.D.InjectMouseMove(new Float2(from.X + 10.0f, from.Y));
            _ = bed.D.InjectMouseMove(to);
            _ = bed.D.InjectMouseMove(new Float2(to.X + 1.0f, to.Y));
            _ = bed.D.InjectMouseUp(new Float2(to.X + 1.0f, to.Y), MouseButton.Left);
        }

        DragTo(BreadcrumbBed.Middle(bed.Bar.SegmentAt(1)));
        Assert.Single(dropped);
        Assert.Equal("/home <- fox.glb", dropped[0]);

        // The current one takes none.
        DragTo(BreadcrumbBed.Middle(bed.Bar.SegmentAt(4)));
        Assert.Single(dropped);

        // Nor a type not the bar's.
        type = "colour";
        DragTo(BreadcrumbBed.Middle(bed.Bar.SegmentAt(2)));
        Assert.Single(dropped);
    }

    [Fact]
    public void WhereEditableAClickOnItsEmptyEndEditsThePathReturnGivesItEscapeLeavesIt()
    {
        BreadcrumbBed bed = new BreadcrumbBed();
        Float2 end = new Float2(
            bed.Bar.ScreenBounds.Right - 6.0f, BreadcrumbBed.Middle(bed.Bar).Y);
        bed.Click(end);

        // Not editable by default.
        Assert.False(bed.Bar.IsEditingPath);

        bed.Bar.IsPathEditable = true;
        List<string> typed = [];
        bed.Bar.SetOnPathSubmitted(text => typed.Add(text));
        bed.Click(end);
        Assert.True(bed.Bar.IsEditingPath);
        TextField? field = bed.Bar.PathField;
        Assert.NotNull(field);
        field!.Font = bed.Font;
        bed.Frame();
        Assert.Equal("/home/robert/Projects/Game", field.Text);
        Assert.Equal("/home/robert/Projects/Game", field.SelectedText);
        Assert.True(field.IsFocused);
        Assert.False(bed.Bar.SegmentAt(4).Visible);
        CheckNear(field.Size.X, bed.Bar.ContentBounds.Width);

        _ = bed.D.InjectText("/tmp/x");
        bed.Key(KeyCode.Return);
        Assert.False(bed.Bar.IsEditingPath);
        Assert.Single(typed);
        Assert.Equal("/tmp/x", typed[0]);
        bed.Frame();
        Assert.True(bed.Bar.SegmentAt(4).Visible);

        // Focus back on the bar's tab stop.
        Assert.True(bed.Bar.SegmentAt(4).IsFocused);

        // Escape puts the segments back, giving nothing.
        bed.Bar.BeginPathEdit();
        _ = bed.D.InjectText("nowhere");
        bed.Key(KeyCode.Escape);
        Assert.False(bed.Bar.IsEditingPath);
        Assert.Single(typed);
    }

    [Fact]
    public void AnElementMarkupPlaces()
    {
        Node? made = Load("<Panel><BreadcrumbBar/></Panel>");
        Assert.NotNull(made);
        Assert.Equal(1, made!.ChildCount);
        Assert.IsType<BreadcrumbBar>(made.GetChildAt(0));
    }

    // Further cases: a path edit ended from code, submitted or not, and the overflow opened from
    // code.
    [Fact]
    public void APathEditEndedFromCodeGivesItsTextOnlyWhenSubmitted()
    {
        BreadcrumbBed bed = new BreadcrumbBed();
        bed.Bar.IsPathEditable = true;
        List<string> typed = [];
        bed.Bar.SetOnPathSubmitted(text => typed.Add(text));
        bed.Bar.BeginPathEdit();
        Assert.True(bed.Bar.IsEditingPath);
        bed.Bar.EndPathEdit(false);
        Assert.False(bed.Bar.IsEditingPath);
        Assert.Empty(typed);
        bed.Bar.BeginPathEdit();
        bed.Bar.EndPathEdit(true);
        Assert.Single(typed);
        Assert.Equal("/home/robert/Projects/Game", typed[0]);
    }
}
