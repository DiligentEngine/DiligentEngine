using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// Expander: HTML's details element. Its header toggles `open` and reports `toggle`; one of a name
/// per GUI open at a time; content built on first open; an optional eased height.
///
/// ALL FOUR CASES OF THE BEEF SUITE.
public class ExpanderTests
{
    private static bool Near(float a, float b, float epsilon = 1.2e-5f) =>
        TextFixtures.Near(a, b, epsilon);

    /// An expander titled "Advanced" whose content is a panel `contentHeight` tall, the last child
    /// of `root`.
    private static Expander AddExpander(SceneRoot root, float contentHeight)
    {
        Expander e = new Expander
        {
            Title = "Advanced",
        };

        Panel body = new Panel();
        body.EditLayoutStyle(s => s.Height = LayoutLength.Px(contentHeight));
        e.Content.AddChild(body);
        root.AddChild(e);
        return e;
    }

    [Fact]
    public void MarkupsChildrenAreItsContentOpenNameTitleAndAnimateAreAttributes()
    {
        Node? tree = MarkupFixtures.Load(
            "<Expander title=\"More\" open=\"true\" name=\"g\" animate=\"true\">"
            + "<Label text=\"inside\"/></Expander>");

        Assert.NotNull(tree);
        Expander? e = tree as Expander;
        Assert.NotNull(e);
        Assert.True(e.Open);
        Assert.True(e.Animated);
        Assert.Equal("g", e.Name);
        Assert.Equal("More", e.Title);
        Assert.Equal(1, e.Content.ChildCount);
    }

    [Fact]
    public void ItsHeaderTogglesItReportingToggleClosedItTakesOnlyItsHeadersHeight()
    {
        SceneRoot root = SceneFixtures.NewScene(300.0f, 400.0f);
        Expander expander = AddExpander(root, 80.0f);
        int toggles = 0;
        bool lastOpen = false;
        _ = expander.AddEventListener(EventType.Toggle, e =>
        {
            toggles++;
            lastOpen = ((ToggleEvent)e).Open;
        });

        root.UpdateLayout();
        float closed = expander.Size.Y;
        Assert.Equal("Advanced", expander.Header.Text);
        Assert.False(expander.Open);

        EventDispatcher d = root.EventDispatcher;
        Rect header = expander.Header.ScreenBounds;
        d.InjectMouseDown(new Float2(header.X + 30.0f, header.Y + (header.Height * 0.5f)),
            MouseButton.Left);

        d.InjectMouseUp(new Float2(header.X + 30.0f, header.Y + (header.Height * 0.5f)),
            MouseButton.Left);

        Assert.True(expander.Open);
        Assert.Equal(1, toggles);
        Assert.True(lastOpen);
        Assert.NotEqual(0u, expander.WidgetStateFlags & WidgetStates.Checked);
        root.UpdateLayout();
        Assert.True(Near(expander.Size.Y, closed + 80.0f));

        // The keyboard: the header is a button.
        expander.Header.RequestFocus();
        d.InjectKeyDown((uint)KeyCode.Return);
        Assert.False(expander.Open);
        Assert.Equal(2, toggles);
    }

    [Fact]
    public void OneOfANameInAGUIOpenAtATimeContentBuiltOnFirstOpen()
    {
        SceneRoot root = SceneFixtures.NewScene(300.0f, 400.0f);
        Expander a = AddExpander(root, 40.0f);
        Expander b = AddExpander(root, 40.0f);
        a.Name = "faq";
        b.Name = "faq";

        SceneRoot otherRoot = SceneFixtures.NewScene(300.0f, 400.0f);
        Expander elsewhere = AddExpander(otherRoot, 40.0f);
        elsewhere.Name = "faq";
        elsewhere.Open = true;

        a.Open = true;
        b.Open = true;
        Assert.False(a.Open);
        Assert.True(b.Open);

        // Another GUI.
        Assert.True(elsewhere.Open);

        int built = 0;
        Expander lazy = AddExpander(root, 10.0f);
        lazy.SetContentFactory(content =>
        {
            built++;
            content.AddChild(new Panel());
        });

        Assert.Equal(0, built);
        lazy.Open = true;
        lazy.Open = false;
        lazy.Open = true;
        Assert.Equal(1, built);
        Assert.Equal(2, lazy.Content.ChildCount);
    }

    [Fact]
    public void AnimatedItsHeightEasesOpenThroughAClipAndBack()
    {
        SceneRoot root = SceneFixtures.NewScene(300.0f, 400.0f);
        root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        Expander e = AddExpander(root, 100.0f);
        e.Animated = true;
        root.UpdateLayout();
        float closed = e.Size.Y;
        GUIContext gui = root.Context;

        e.Open = true;
        root.UpdateLayout();

        // Half way: smoothstep(0.5) is 0.5.
        gui.Update(SceneFixtures.Seconds(0.09));
        root.UpdateLayout();
        Assert.True(Near(e.Size.Y, closed + 50.0f, 0.05f));

        gui.Update(SceneFixtures.Seconds(0.2));
        root.UpdateLayout();
        Assert.True(Near(e.Size.Y, closed + 100.0f));
        Assert.True(Near(e.Reveal, 1.0f));

        e.Open = false;
        gui.Update(SceneFixtures.Seconds(0.3));
        root.UpdateLayout();
        Assert.True(Near(e.Size.Y, closed));
    }
}
