using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// UINode and UIWidget: padding and content bounds, and the CSS identity surface (tag, id,
/// classes).
///
/// ALL SIX CASES OF THE BEEF SUITE.
public class WidgetTests
{
    [Fact]
    public void UINodePaddingInsetsTheContentBounds()
    {
        UINode n = new UINode
        {
            Size = new Float2(100.0f, 80.0f),
            Padding = new Thickness(5.0f, 10.0f, 15.0f, 20.0f),
        };

        Rect content = n.ContentBounds;

        // 100 less 5 less 15, and 80 less 10 less 20.
        Assert.Equal(new Rect(5.0f, 10.0f, 80.0f, 50.0f), content);
    }

    [Fact]
    public void UINodeOverLargePaddingClampsToZeroNotNegative()
    {
        UINode n = new UINode
        {
            Size = new Float2(20.0f, 20.0f),
            Padding = new Thickness(30.0f),
        };

        Rect content = n.ContentBounds;
        Assert.Equal(0.0f, content.Width);
        Assert.Equal(0.0f, content.Height);
    }

    [Fact]
    public void UIWidgetTagAndId()
    {
        UIWidget w = new UIWidget();
        Assert.Equal(0, w.Tag.Length);
        w.Tag = "button";
        w.Id = "ok";
        Assert.Equal("button", w.Tag);
        Assert.Equal("ok", w.Id);
    }

    [Fact]
    public void UIWidgetStyleClassesAddRemoveToggle()
    {
        UIWidget w = new UIWidget();
        Assert.Equal(0, w.ClassCount);

        w.AddClass("primary");
        w.AddClass("large");

        // Duplicate ignored.
        w.AddClass("primary");
        Assert.Equal(2, w.ClassCount);
        Assert.True(w.HasClass("primary"));
        Assert.True(w.HasClass("large"));
        Assert.False(w.HasClass("small"));

        w.RemoveClass("large");
        Assert.False(w.HasClass("large"));
        Assert.Equal(1, w.ClassCount);

        w.ToggleClass("active");
        Assert.True(w.HasClass("active"));
        w.ToggleClass("active");
        Assert.False(w.HasClass("active"));
    }

    [Fact]
    public void UIWidgetMarginAndInheritedPadding()
    {
        UIWidget w = new UIWidget
        {
            Margin = new Thickness(4.0f),
        };

        Assert.Equal(4.0f, w.Margin.Left);

        // Inherited from UINode.
        w.Padding = new Thickness(2.0f);
        Assert.Equal(2.0f, w.Padding.Top);
    }

    [Fact]
    public void UINodeItsStatesFollowThePointerTheFocusAndBeingEnabled()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        UINode w = new UINode
        {
            Size = new Float2(100.0f, 100.0f),

            // A click focuses what takes focus.
            TabFocusable = true,
        };

        root.AddChild(w);
        EventDispatcher d = root.EventDispatcher;

        // Hover then leave (before any click, so no focus yet).
        _ = d.InjectMouseMove(new Float2(50.0f, 50.0f));
        Assert.True(w.Hovered);
        _ = d.InjectMouseMove(new Float2(150.0f, 150.0f));
        Assert.False(w.Hovered);

        // Press and release (a click focuses the node).
        _ = d.InjectMouseMove(new Float2(50.0f, 50.0f));
        _ = d.InjectMouseDown(new Float2(50.0f, 50.0f), MouseButton.Left);
        Assert.True(w.Pressed);
        _ = d.InjectMouseUp(new Float2(50.0f, 50.0f), MouseButton.Left);
        Assert.False(w.Pressed);
        Assert.True(w.Hovered);

        // Leave while focused, from the click.
        _ = d.InjectMouseMove(new Float2(150.0f, 150.0f));
        Assert.False(w.Hovered);
        Assert.True(w.IsFocused);

        w.Enabled = false;
        Assert.False(w.IsTreeEnabled);
    }
}
