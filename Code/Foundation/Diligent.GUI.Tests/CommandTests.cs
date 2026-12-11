using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// A widget that records what its bound command tells it.
internal sealed class StateProbe : UIWidget
{
    public bool Available { get; set; }

    public string Reason { get; set; } = string.Empty;

    public override void OnBoundCommandState(BoundCommandState state)
    {
        base.OnBoundCommandState(state);
        Available = state.Available;
        Reason = state.Reason;
    }
}

/// Commands: one model controls bind to by id; running walks the focus path (capture down, bubble
/// up, a bubble handler stopping it unless it propagates); a command is available when enabled with
/// a handler on the focus path, and its state reaches a bound button or menu item with no
/// bookkeeping; a handler may end the nodes on its path.
///
/// ALL SEVEN CASES OF THE BEEF SUITE.
public class CommandTests
{
    [Fact]
    public void RunningWalksTheFocusPathCaptureDownThenBubbleUp()
    {
        SceneRoot root = SceneFixtures.NewScene();
        UIWidget panel = new UIWidget();
        Button field = new Button
        {
            TabFocusable = true,
        };

        root.AddChild(panel);
        panel.AddChild(field);
        List<string> order = [];
        _ = root.OnCommand(
            "save", (ref CommandEvent command) => order.Add("root-capture"), CommandPhase.Capture);

        _ = panel.OnCommand(
            "save", (ref CommandEvent command) => order.Add("panel-capture"),
            CommandPhase.Capture);

        _ = field.OnCommand("save", (ref CommandEvent command) => order.Add("field"));
        _ = panel.OnCommand("save", (ref CommandEvent command) => order.Add("panel"));
        _ = root.OnCommand("save", (ref CommandEvent command) => order.Add("root"));
        root.EventDispatcher.FocusNode = field;

        Assert.True(root.RunCommand("save"));

        // The field's bubble handler stopped it.
        Assert.Equal(3, order.Count);
        Assert.Equal("root-capture", order[0]);
        Assert.Equal("panel-capture", order[1]);
        Assert.Equal("field", order[2]);

        // A bubble handler that propagates lets it go on up.
        _ = field.OnCommand("open", (ref CommandEvent command) => command.Propagate = true);
        bool reachedRoot = false;
        _ = root.OnCommand("open", (ref CommandEvent command) => reachedRoot = true);
        Assert.True(root.RunCommand("open"));
        Assert.True(reachedRoot);

        // When every handler passes it on (each says: not mine), nothing took it.
        _ = field.OnCommand("undo", (ref CommandEvent command) => command.Propagate = true);
        _ = root.OnCommand("undo", (ref CommandEvent command) => command.Propagate = true);
        Assert.False(root.RunCommand("undo"));

        // Disabled, it does not run; unhandled, it reports so.
        root.Context.DefineCommand("save").Enabled = false;
        order.Clear();
        Assert.False(root.RunCommand("save"));
        Assert.Empty(order);
        Assert.False(root.RunCommand("nobody"));
    }

    [Fact]
    public void AHandlerThatEndsTheNodesOnItsPathTheLastHoldOnThemFinishesTheWalkSafely()
    {
        SceneRoot root = SceneFixtures.NewScene();
        UIWidget? panel = new UIWidget();
        Button field = new Button
        {
            TabFocusable = true,
        };

        root.AddChild(panel);
        panel.AddChild(field);
        root.EventDispatcher.FocusNode = field;

        // The panel's handler takes it out of the tree and lets go of it: the walk still has it.
        //
        // WHERE THE BEEF RELEASED ITS LAST REFERENCE the port drops its own, since nothing is
        // reference counted here; what the case is for is that the walk, holding the node itself,
        // finishes and reaches the root.
        bool reachedRoot = false;
        _ = panel.OnCommand("close", (ref CommandEvent command) =>
        {
            command.Propagate = true;
            UIWidget gone = panel!;
            panel = null;
            gone.RemoveFromParent();
        });

        _ = root.OnCommand("close", (ref CommandEvent command) => reachedRoot = true);
        Assert.True(root.RunCommand("close"));
        Assert.Null(panel);
        Assert.True(reachedRoot);
    }

    [Fact]
    public void AvailabilityFollowsFocusAndABoundButtonGreysAndLightsWithIt()
    {
        SceneRoot root = SceneFixtures.NewScene();

        // Handles "cut" while focus is inside it.
        UIWidget editor = new UIWidget();
        Button inside = new Button
        {
            TabFocusable = true,
        };

        Button outside = new Button
        {
            TabFocusable = true,
        };

        // A toolbar button bound to "cut".
        Button cut = new Button();
        root.AddChild(editor);
        editor.AddChild(inside);
        root.AddChild(outside);
        root.AddChild(cut);
        int cuts = 0;
        _ = editor.OnCommand("cut", (ref CommandEvent command) => ++cuts);
        cut.Command = "cut";
        EventDispatcher d = root.EventDispatcher;

        d.FocusNode = outside;
        root.Context.Update(SceneFixtures.Frame);

        // No handler on the focus path.
        Assert.False(cut.Enabled);

        d.FocusNode = inside;
        root.Context.Update(SceneFixtures.Frame);
        Assert.True(cut.Enabled);
        cut.Position = new Float2(0.0f, 0.0f);
        cut.Size = new Float2(40.0f, 20.0f);

        // A click (Return) on it runs the command along the focus path.
        Assert.True(cut.HandleActivate());
        Assert.Equal(1, cuts);

        // One switch greys every control bound to it.
        root.Context.DefineCommand("cut").Enabled = false;
        root.Context.Update(SceneFixtures.Frame);
        Assert.False(cut.Enabled);
    }

    [Fact]
    public void ACaptureHandlerThatStopsItTakesItNothingBelowRunsNorAnyBubbleHandler()
    {
        SceneRoot root = SceneFixtures.NewScene();
        UIWidget panel = new UIWidget();
        Button field = new Button
        {
            TabFocusable = true,
        };

        root.AddChild(panel);
        panel.AddChild(field);
        List<string> order = [];
        _ = panel.OnCommand(
            "save",
            (ref CommandEvent command) =>
            {
                order.Add("panel-capture");
                command.Stop = true;
            },
            CommandPhase.Capture);

        _ = field.OnCommand("save", (ref CommandEvent command) => order.Add("field"));
        _ = root.OnCommand("save", (ref CommandEvent command) => order.Add("root"));
        root.EventDispatcher.FocusNode = field;
        Assert.True(root.RunCommand("save"));
        Assert.Single(order);
        Assert.Equal("panel-capture", order[0]);
    }

    [Fact]
    public void ABoundControlHearsWhyItsCommandIsDisabledAndOnlyWhileItIs()
    {
        SceneRoot root = SceneFixtures.NewScene();
        StateProbe probe = new StateProbe();
        root.AddChild(probe);
        _ = root.OnCommand("save", (ref CommandEvent command) => { });
        Command save = root.Context.DefineCommand("save");
        save.DisabledReason = "Nothing to save";
        probe.Command = "save";
        root.Context.Update(SceneFixtures.Frame);
        Assert.True(probe.Available);

        // Enabled: the reason is not said.
        Assert.Equal(0, probe.Reason.Length);

        save.Enabled = false;
        root.Context.Update(SceneFixtures.Frame);
        Assert.False(probe.Available);
        Assert.Equal("Nothing to save", probe.Reason);

        // Followed as it changes.
        save.DisabledReason = "Read only";
        root.Context.Update(SceneFixtures.Frame);
        Assert.Equal("Read only", probe.Reason);

        // Unavailable for want of a handler where the focus is: no reason.
        save.Enabled = true;
        probe.Command = "unhandled";
        root.Context.Update(SceneFixtures.Frame);
        Assert.False(probe.Available);
        Assert.Equal(0, probe.Reason.Length);
    }

    [Fact]
    public void ACheckBoxAndAMenuItemShowTheCommandsCheckedStateAndRunIt()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Command music = root.Context.DefineCommand("music");
        _ = root.OnCommand("music", (ref CommandEvent command) => music.Checked = !music.Checked);
        CheckBox check = new CheckBox
        {
            Size = new Float2(20.0f, 20.0f),
        };

        MenuItem item = new MenuItem
        {
            Checkable = true,
        };

        root.AddChild(check);
        root.AddChild(item);
        check.Command = "music";
        item.Command = "music";
        root.Context.Update(SceneFixtures.Frame);
        Assert.True(check.Enabled);
        Assert.False(check.Checked);

        // The box asks the command; the handler toggles it.
        Assert.True(check.HandleActivate());
        root.Context.Update(SceneFixtures.Frame);
        Assert.True(music.Checked);
        Assert.True(check.Checked);

        // The menu item follows the same command.
        Assert.True(item.Checked);
    }

    [Fact]
    public void MarkupBindsAControlToACommandByIdBeforeItIsAttached()
    {
        SceneRoot root = SceneFixtures.NewScene();
        _ = root.OnCommand("play", (ref CommandEvent command) => { });
        root.Context.DefineCommand("play").Enabled = false;
        Node? tree = MarkupFixtures.Load("<Button command=\"play\" text=\"Play\"/>");
        Assert.NotNull(tree);
        Button? play = tree as Button;
        Assert.NotNull(play);
        Assert.Equal("play", play.Command);

        // Joining the GUI reaches its binding.
        root.AddChild(tree);
        root.Context.Update(SceneFixtures.Frame);
        Assert.False(play.Enabled);
        root.Context.DefineCommand("play").Enabled = true;
        root.Context.Update(SceneFixtures.Frame);
        Assert.True(play.Enabled);
    }
}
