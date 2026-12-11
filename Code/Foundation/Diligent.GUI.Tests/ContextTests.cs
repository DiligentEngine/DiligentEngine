using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// GUIContext: one GUI of several roots (windows, render targets). Its roots share the clock, the
/// deferred edits, one bindings flush a frame, the data, the commands and keymap, and the element
/// table; the active root (the one last given input) takes keystrokes and decides command
/// availability; every root is made in one.
///
/// ALL SIX CASES OF THE BEEF SUITE. [SceneRootTests] holds its CountingScene. Where the Beef let a
/// root go by releasing its last reference, whose destructor took it out of its context, this calls
/// the context's RemoveRoot itself; the case says so.
public class ContextTests
{
    [Fact]
    public void AGUIOfOneRootIsAContextWithOne()
    {
        GUIContext gui = new GUIContext();
        Assert.Equal(0, gui.RootCount);
        Assert.Null(gui.ActiveRoot);
        SceneRoot root = new SceneRoot(gui);
        Assert.Equal(1, gui.RootCount);

        // The first, until input picks another.
        Assert.Same(root, gui.ActiveRoot);
        Assert.Same(gui, root.Context);
    }

    [Fact]
    public void OneUpdateAdvancesEveryRootAndDrainsTheirDeferredEdits()
    {
        GUIContext gui = new GUIContext();
        CountingScene a = new CountingScene(gui);
        CountingScene b = new CountingScene(gui);
        Node doomed = new Node();
        b.AddChild(doomed);
        doomed.Close();

        // The GUI's one update.
        gui.Update(SceneFixtures.Frame);
        Assert.Equal(1, a.Ticks);
        Assert.Equal(1, b.Ticks);
        Assert.Equal(0, b.ChildCount);
    }

    [Fact]
    public void AHandleSurvivesItsNodeMovingBetweenRoots()
    {
        GUIContext gui = new GUIContext();
        SceneRoot hud = new SceneRoot(gui)
        {
            Size = new Float2(200.0f, 200.0f),
        };

        SceneRoot menu = new SceneRoot(gui)
        {
            Size = new Float2(200.0f, 200.0f),
        };

        UIWidget panel = new UIWidget();
        hud.AddChild(panel);
        Node.ElementRef before = panel.TakeElementRef();
        hud.RemoveChild(panel);

        // Docked into the other window.
        menu.AddChild(panel);
        Node.ElementRef after = panel.TakeElementRef();
        Assert.Same(before.Table, after.Table);
        Assert.Equal(before.Slot, after.Slot);
        Assert.Same(panel, after.Table!.Resolve(after.Slot, after.Generation));
    }

    [Fact]
    public void ARootsAnimationsPauseOrSlowOnTheSharedClock()
    {
        GUIContext gui = new GUIContext();
        SceneRoot hud = new SceneRoot(gui)
        {
            Size = new Float2(200.0f, 200.0f),
        };

        SceneRoot menu = new SceneRoot(gui)
        {
            Size = new Float2(200.0f, 200.0f),
        };

        Node a = new Node();
        Node b = new Node();
        hud.AddChild(a);
        menu.AddChild(b);
        Tween aMoves = a.Animate("x", "100", 1.0f, "linear");
        Tween bMoves = b.Animate("x", "100", 1.0f, "linear");
        Assert.NotNull(aMoves);
        Assert.NotNull(bMoves);

        // The game paused under its menu: the menu's own root keeps going.
        menu.Paused = true;
        gui.Update(SceneFixtures.Seconds(0.5));
        Assert.True(NodeFixtures.Near(a.Position.X, 50.0f));
        Assert.True(NodeFixtures.Near(b.Position.X, 0.0f));
        menu.Paused = false;
        menu.TimeScale = 0.5f;
        gui.Update(SceneFixtures.Seconds(0.5));

        // Half speed.
        Assert.True(NodeFixtures.Near(b.Position.X, 25.0f));
    }

    [Fact]
    public void TheActiveRootFollowsInputAndTakesCommandsAndKeystrokes()
    {
        GUIContext gui = new GUIContext();
        SceneRoot hud = new SceneRoot(gui)
        {
            Size = new Float2(200.0f, 200.0f),
        };

        SceneRoot menu = new SceneRoot(gui)
        {
            Size = new Float2(200.0f, 200.0f),
        };

        Button inHud = new Button
        {
            Size = new Float2(40.0f, 20.0f),
        };

        Button inMenu = new Button
        {
            Size = new Float2(40.0f, 20.0f),
        };

        hud.AddChild(inHud);
        menu.AddChild(inMenu);
        hud.EventDispatcher.FocusNode = inHud;
        menu.EventDispatcher.FocusNode = inMenu;
        int menuBacks = 0;
        int hudBacks = 0;
        _ = inMenu.OnCommand("back", (ref CommandEvent command) => menuBacks++);
        _ = inHud.OnCommand("back", (ref CommandEvent command) => hudBacks++);
        Assert.True(gui.Keymap.Bind("escape", "back"));

        // A toolbar button in the HUD bound to "back" follows the active root's focus path.
        Button toolbar = new Button();
        hud.AddChild(toolbar);
        toolbar.Command = "back";

        // Input in the menu.
        _ = menu.EventDispatcher.InjectKeyDown((uint)KeyCode.Escape);
        Assert.Same(menu, gui.ActiveRoot);
        Assert.Equal(1, menuBacks);
        Assert.Equal(0, hudBacks);
        Assert.True(gui.RunCommand("back"));
        Assert.Equal(2, menuBacks);

        _ = hud.EventDispatcher.InjectKeyDown((uint)KeyCode.Escape);
        Assert.Same(hud, gui.ActiveRoot);
        Assert.Equal(1, hudBacks);

        // A root going away leaves the context; the active root falls back to the first. WHERE THE
        // BEEF RELEASED ITS LAST REFERENCE, whose destructor called RemoveRoot, this calls it: the
        // context's internal RemoveRoot is what a host's window close reaches, and nothing frees a
        // root here.
        gui.RemoveRoot(hud);
        Assert.Equal(1, gui.RootCount);
        Assert.Same(menu, gui.ActiveRoot);
    }

    [Fact]
    public void TwoRootsShareDataOneFlushAFrameRunsABindingInEither()
    {
        GUIContext gui = new GUIContext();
        SceneRoot hud = new SceneRoot(gui)
        {
            Size = new Float2(200.0f, 200.0f),
        };

        SceneRoot menu = new SceneRoot(gui)
        {
            Size = new Float2(200.0f, 200.0f),
        };

        Assert.Equal(2, gui.RootCount);
        Assert.Same(menu.Context, hud.Context);
        Label score = new Label();
        hud.AddChild(score);
        Assert.True(score.BindProperty("text", () => gui.Data.Get("score")));

        // Written from the other root.
        _ = menu.Context.Data.Set("score", 7);
        gui.Update(SceneFixtures.Frame);
        Assert.Equal("7", score.Text);
        Assert.Equal(1u, gui.LastBindingCount);
    }
}
