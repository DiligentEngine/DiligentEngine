using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

// Inert subtrees (HTML's `inert`): an inert node and what it holds draw but take no pointer, focus,
// navigation, keys or commands, and let go of what the dispatcher held in them; made live again,
// they take input again.

/// A "lower" screen with a button, and an "upper" button beside it.
internal sealed class InertBed
{
    public InertBed()
    {
        Root = SceneFixtures.NewScene(400.0f, 300.0f);
        Lower = new UIWidget
        {
            Size = new Float2(200.0f, 300.0f),
        };

        Root.AddChild(Lower);
        LowerButton = new Button
        {
            Size = new Float2(80.0f, 30.0f),
        };

        Lower.AddChild(LowerButton);
        UpperButton = new Button
        {
            Position = new Float2(0.0f, 100.0f),
            Size = new Float2(80.0f, 30.0f),
        };

        Root.AddChild(UpperButton);
        _ = Root.UpdateLayout();
    }

    public SceneRoot Root { get; }

    public UIWidget Lower { get; }

    public Button LowerButton { get; }

    public Button UpperButton { get; }

    public EventDispatcher D => Root.EventDispatcher;
}

/// Inert: no pointer, focus, navigation or commands in it, and what was held there let go.
///
/// BOTH CASES OF THE BEEF SUITE.
public class InertTests
{
    [Fact]
    public void WhatItHoldsTakesNoPointerFocusOrNavigationAndLetsGoOfTheFocusAndAPress()
    {
        InertBed bed = new InertBed();
        bed.D.FocusNode = bed.LowerButton;

        // A press held on it.
        _ = bed.D.InjectMouseDown(new Float2(10.0f, 10.0f), MouseButton.Left);
        int clicks = 0;
        bed.LowerButton.SetOnClick(() => clicks++);
        bed.Lower.SetInert(true);
        Assert.True(bed.LowerButton.IsTreeInert);
        Assert.Null(bed.D.FocusNode);
        _ = bed.D.InjectMouseUp(new Float2(10.0f, 10.0f), MouseButton.Left);

        // The press it held was let go.
        Assert.Equal(0, clicks);
        Assert.NotSame(bed.LowerButton, bed.Root.OverFind(new Float2(10.0f, 10.0f)));
        bed.LowerButton.RequestFocus();
        Assert.Null(bed.D.FocusNode);
        _ = bed.D.MoveFocus(NavDirection.Down);

        // Navigation finds only what is live.
        Assert.Same(bed.UpperButton, bed.D.FocusNode);
        _ = bed.D.MoveFocus(NavDirection.Up);
        Assert.Same(bed.UpperButton, bed.D.FocusNode);

        bed.Lower.SetInert(false);
        _ = bed.D.InjectMouseDown(new Float2(10.0f, 10.0f), MouseButton.Left);
        _ = bed.D.InjectMouseUp(new Float2(10.0f, 10.0f), MouseButton.Left);
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void CommandsAndBindingsOnTheFocusPathSkipIt()
    {
        InertBed bed = new InertBed();
        int ran = 0;
        _ = bed.Lower.OnCommand("test.cmd", (ref CommandEvent command) => ran++);
        bed.D.FocusNode = bed.LowerButton;
        Assert.True(bed.Root.RunCommand("test.cmd"));
        Assert.Equal(1, ran);
        bed.Lower.SetInert(true);
        Assert.False(bed.Root.RunCommand("test.cmd"));
        Assert.Equal(1, ran);
    }
}
