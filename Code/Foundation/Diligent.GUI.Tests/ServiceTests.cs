using System;
using Xunit;

namespace Diligent.GUI.Tests;

/// Services a library finds through its GUI (the gamekit's InputPrompts): set, replaced and
/// cleared by key, borrowed, and followed by bindings.
///
/// THE ONE CASE OF THE BEEF SUITE. Where the Beef passed a pointer to an int and read it back
/// through one, a service is an `object?` here, so the case boxes its numbers.
public class ServiceTests
{
    [Fact]
    public void SetReplacedAndClearedByKeyABindingThatReadOneRunsAgainWhenItChanges()
    {
        SceneRoot root = SceneFixtures.NewScene();
        GUIContext gui = root.Context;
        object first = 1;
        object second = 2;
        Assert.Null(gui.GetService("test.thing"));
        UIWidget node = new UIWidget();
        root.AddChild(node);
        int seen = 0;
        _ = node.Bind(() =>
        {
            object? thing = gui.GetService("test.thing");
            seen = (thing != null) ? (int)thing : 0;
        });

        gui.SetService("test.thing", first);
        gui.Update(TimeSpan.Zero);
        Assert.Equal(1, seen);
        gui.SetService("test.thing", second);
        gui.Update(TimeSpan.Zero);
        Assert.Equal(2, seen);
        Assert.Null(gui.GetService("test.other"));
        gui.SetService("test.thing", null);
        gui.Update(TimeSpan.Zero);
        Assert.Equal(0, seen);
    }
}
