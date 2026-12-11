using Diligent.Core;
using Diligent.Fonts;
using Xunit;

namespace Diligent.GUI.Tests;

/// A focused area 54 wide (nine characters a line) and 36 tall (three lines) in the mock font (6px
/// a character, 12px a line). The font, the root and the area go with it.
internal sealed class AreaBed
{
    public AreaBed(string text)
    {
        Font = new CachedFont(new MockFont(), null!);
        Root = SceneFixtures.NewScene(400.0f, 300.0f);
        Area = new TextArea
        {
            Size = new Float2(54.0f, 36.0f),
            Font = Font,
        };

        Root.AddChild(Area);
        Area.Text = text;
        Area.RequestFocus();
    }

    public CachedFont Font { get; }

    public SceneRoot Root { get; }

    public TextArea Area { get; }

    public EventDispatcher D => Root.EventDispatcher;
}

/// TextArea: Return breaks a line, `rows` sizes it, up and down move by the lines it shows, it
/// scrolls to keep the caret in view, and a scroller round it does as it grows.
///
/// ALL FIVE CASES OF THE BEEF SUITE. The mock font measures a CHARACTER at 6px where the Beef's
/// measured a UTF-8 BYTE, which is this port's UTF-16 rule; the text here is ASCII, so every number
/// is the Beef's.
public class TextAreaTests
{
    private static bool Near(float a, float b) => TextFixtures.Near(a, b);

    private static uint Key(KeyCode k) => (uint)k;

    [Fact]
    public void ReturnBreaksALineItIsRowsLinesTallWhenNothingSizesIt()
    {
        AreaBed bed = new AreaBed("ab");
        _ = bed.D.InjectKeyDown(Key(KeyCode.Return));
        _ = bed.D.InjectText("cd");
        Assert.Equal("ab\ncd", bed.Area.Text);
        int submits = 0;
        bed.Area.SetOnSubmit(text => ++submits);
        _ = bed.D.InjectKeyDown(Key(KeyCode.Return));

        // A text area's Return is a line break.
        Assert.Equal(0, submits);
        bed.Area.Rows = 5;
        Assert.True(Near(
            bed.Area.MeasureContent(
                new Float2(LayoutConstraints.Unbounded, LayoutConstraints.Unbounded)).Y,
            60.0f));
    }

    [Fact]
    public void UpAndDownMoveByShownLinesAndKeepTheirColumnHomeAndEndStopAtAWrap()
    {
        // "alpha beta gamma" wraps at nine characters: "alpha " | "beta " | "gamma".
        AreaBed bed = new AreaBed("alpha beta gamma");

        // al|pha.
        bed.Area.Caret = 2;
        _ = bed.D.InjectKeyDown(Key(KeyCode.Down));

        // be|ta.
        Assert.Equal(8, bed.Area.Caret);
        _ = bed.D.InjectKeyDown(Key(KeyCode.Down));

        // ga|mma.
        Assert.Equal(13, bed.Area.Caret);
        _ = bed.D.InjectKeyDown(Key(KeyCode.Up));
        _ = bed.D.InjectKeyDown(Key(KeyCode.Up));
        Assert.Equal(2, bed.Area.Caret);
        _ = bed.D.InjectKeyDown(Key(KeyCode.End));

        // Before the space the line broke at.
        Assert.Equal(5, bed.Area.Caret);
        _ = bed.D.InjectKeyDown(Key(KeyCode.Down), Events.KeyModShift);
        Assert.Equal(" beta", bed.Area.SelectedText);
        _ = bed.D.InjectKeyDown(Key(KeyCode.Home));

        // The start of "beta", the line it shows on.
        Assert.Equal(6, bed.Area.Caret);
    }

    [Fact]
    public void ItScrollsDownToKeepTheCaretInViewPageKeysMoveAPage()
    {
        AreaBed bed = new AreaBed("1\n2\n3\n4\n5\n6\n7\n8");

        // The caret at the end, on the eighth line of three shown: scrolled to show it.
        Assert.True(Near(bed.Area.ScrollY, (8.0f * 12.0f) - 36.0f));
        _ = bed.D.InjectKeyDown(Key(KeyCode.Home), Events.KeyModCtrl);
        Assert.True(Near(bed.Area.ScrollY, 0.0f));
        _ = bed.D.InjectKeyDown(Key(KeyCode.PageDown));

        // Three lines down: the start of "4".
        Assert.Equal(6, bed.Area.Caret);

        // A click maps through the scroll.
        _ = bed.D.InjectKeyDown(Key(KeyCode.End), Events.KeyModCtrl);
        _ = bed.D.InjectMouseDown(new Float2(1.0f, 1.0f), MouseButton.Left);

        // The top shown line is "6".
        Assert.Equal(10, bed.Area.Caret);
    }

    [Fact]
    public void AsTallAsItsTextInAScrollerTheScrollerKeepsTheCaretInViewAsItIsTypedIn()
    {
        CachedFont font = new CachedFont(new MockFont(), null!);
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        UIWidget box = new UIWidget();
        TextArea area = new TextArea();
        root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        box.EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Column;
            s.Width = LayoutLength.Px(100.0f);
            s.Height = LayoutLength.Px(36.0f);
            s.OverflowY = Overflow.Auto;
        });

        area.Font = font;

        // 120 tall, in a box 36 tall.
        area.Rows = 10;
        box.AddChild(area);
        root.AddChild(box);
        _ = root.UpdateLayout();
        area.RequestFocus();
        Assert.True(Near(box.ScrollOffset.Y, 0.0f));
        for (int i = 0; i < 6; ++i)
        {
            _ = root.EventDispatcher.InjectKeyDown(Key(KeyCode.Return));
        }

        // The caret on the seventh line (72 to 84): the box scrolled by the least that shows it.
        Assert.True(Near(area.ScrollY, 0.0f));
        Assert.True(Near(box.ScrollOffset.Y, 84.0f - 36.0f));
        _ = root.EventDispatcher.InjectKeyDown(Key(KeyCode.Home), Events.KeyModCtrl);
        Assert.True(Near(box.ScrollOffset.Y, 0.0f));
        area.Font = null;
    }

    [Fact]
    public void MarkupAndScriptsMakeOneByItsElementName()
    {
        ElementTypes.RegisterGuiElements();
        Assert.Same(TextArea.StaticGuiType, ElementTypes.Find("TextArea"));
        Assert.Same(RichText.StaticGuiType, ElementTypes.Find("RichText"));
    }
}
