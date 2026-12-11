using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// Label and Button control tests: text properties, click handling through the dispatcher,
/// control-state reaction, and CSS targeting the default `button` tag; a label's box drawn (text is
/// a no-op without a font).
///
/// ALL SIX CASES OF THE BEEF SUITE.
public class LabelButtonTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    [Fact]
    public void LabelTextProperties()
    {
        Label label = new Label
        {
            Text = "Hello",
        };

        Assert.Equal("Hello", label.Text);
        label.TextColor = Color.Red;
        Assert.True(Near(label.TextColor.R, 1.0f));

        // No font yet: a zero measure.
        Assert.Equal(0.0f, label.MeasureText().X);
    }

    [Fact]
    public void LabelDrawsItsBoxTextIsANoOpWithoutAFont()
    {
        Label label = new Label
        {
            Size = new Float2(100.0f, 40.0f),
            Text = "Hi",
        };

        label.SetBox(NodeBox.FilledBox(Color.Blue, new NodeBox()));

        // Its fill.
        Assert.True(WidgetFixtures.DrawnGeometry(label) > 0);
    }

    [Fact]
    public void AButtonsDefaultsTagAndCenteredText()
    {
        Button btn = new Button();

        // CSS `button` targets it.
        Assert.Equal("button", btn.Tag);
        btn.Text = "OK";
        Assert.Equal("OK", btn.Text);
        Assert.False(btn.HasOnClick);
    }

    [Fact]
    public void AButtonsClickCallbackFiresOnPressAndRelease()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        Button btn = new Button
        {
            Size = new Float2(100.0f, 100.0f),
        };

        root.AddChild(btn);
        EventDispatcher d = root.EventDispatcher;

        int clicks = 0;
        btn.SetOnClick(() => ++clicks);
        Assert.True(btn.HasOnClick);

        _ = d.InjectMouseDown(new Float2(50.0f, 50.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(50.0f, 50.0f), MouseButton.Left);
        Assert.Equal(1, clicks);

        // Press on the button, release elsewhere: not a click.
        _ = d.InjectMouseDown(new Float2(50.0f, 50.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(300.0f, 300.0f), MouseButton.Left);
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void AButtonsStatesFollowThePointer()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        Button btn = new Button
        {
            Size = new Float2(100.0f, 100.0f),
        };

        root.AddChild(btn);
        EventDispatcher d = root.EventDispatcher;

        Assert.False(btn.Hovered);
        _ = d.InjectMouseMove(new Float2(50.0f, 50.0f));
        Assert.True(btn.Hovered);
        _ = d.InjectMouseDown(new Float2(50.0f, 50.0f), MouseButton.Left);
        Assert.True(btn.Pressed);
    }

    [Fact]
    public void AButtonIsStyledByCSSThroughTheDefaultTag()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        Button btn = new Button
        {
            Size = new Float2(100.0f, 100.0f),
        };

        root.AddChild(btn);
        EventDispatcher d = root.EventDispatcher;

        StyleManager mgr = new StyleManager();
        WidgetFixtures.UseSheet(mgr, "button { opacity: 1; } button:hover { opacity: 0.3; }");
        mgr.ApplyTree(root);
        Assert.True(Near(btn.Alpha, 1.0f));

        // Hover.
        _ = d.InjectMouseMove(new Float2(50.0f, 50.0f));

        // Resolved again: :hover applies.
        mgr.ApplyTree(root);
        Assert.True(Near(btn.Alpha, 0.3f));
    }
}
