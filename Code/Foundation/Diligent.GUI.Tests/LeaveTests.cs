using System;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

// Node.Leave puts a node in `:leaving`, where the sheet's exit transition or animation plays, keeps
// input off it, and removes it once that ends; `transitionend` and `animationend` tell a node a
// sheet's motion on it ended.

/// A GUI with a sheet and one button of class "card" under its root, sized 400 x 300.
internal sealed class LeaveBed
{
    public LeaveBed(string css)
    {
        Root = SceneFixtures.NewScene(400.0f, 300.0f);
        Card = new Button
        {
            Size = new Float2(100.0f, 40.0f),
        };

        Card.AddClass("card");
        Root.AddChild(Card);
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css, sheet);
        Styles = new StyleManager
        {
            StyleSheet = sheet,
        };

        Frame(0.0);
    }

    public SceneRoot Root { get; }

    public Button Card { get; }

    public StyleManager Styles { get; }

    public bool Attached => Card.Parent == Root;

    /// One frame as a host runs it: the GUI's update, then the style pass.
    public void Frame(double seconds)
    {
        Root.Context.Update(SceneFixtures.Seconds(seconds));
        Styles.ApplyTree(Root);
    }
}

/// What a motion's end told: its name, its elapsed time, how many times.
internal sealed class LeaveHeard
{
    public string Name { get; set; } = string.Empty;

    public float Elapsed { get; set; } = -1.0f;

    public int Count { get; set; }

    /// Listens on `node` for `type` (a MotionEndEvent), into this.
    public void Listen(Node node, EventType type) =>
        node.AddEventListener(type, e =>
        {
            MotionEndEvent end = (MotionEndEvent)e;
            Name = end.Name;
            Elapsed = end.Elapsed;
            Count++;
        });
}

/// Leaving: a node that goes plays its way out first, out of input at once.
///
/// ALL NINE CASES OF THE BEEF SUITE.
public class LeaveTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    [Fact]
    public void InAGUINoStylePassRunsOverItGoesAtTheNextUpdateNeverInsideTheEventThatSentItDetachedAtOnce()
    {
        SceneRoot root = SceneFixtures.NewScene();
        UIWidget widget = new UIWidget();
        root.AddChild(widget);
        widget.Leave();

        // A click handler that closed it still finds it there.
        Assert.Same(root, widget.Parent);
        Assert.True(widget.IsLeaving);
        root.Context.Update(TimeSpan.Zero);
        Assert.Null(widget.Parent);
        Assert.False(widget.IsLeaving);

        UIWidget parent = new UIWidget();
        UIWidget child = new UIWidget();
        parent.AddChild(child);
        child.Leave();
        Assert.Null(child.Parent);
    }

    [Fact]
    public void ALeavingNodeTakesNoPointerFocusOrNavigation()
    {
        LeaveBed bed = new LeaveBed(
            ".card { opacity: 1; transition: opacity 1s linear; } .card:leaving { opacity: 0; }");

        _ = bed.Root.UpdateLayout();
        EventDispatcher dispatcher = bed.Root.EventDispatcher;
        bed.Card.RequestFocus();
        Assert.Same(bed.Card, dispatcher.FocusNode);
        Float2 over = new Float2(10.0f, 10.0f);
        Assert.Same(bed.Card, bed.Root.OverFind(over));

        bed.Card.Leave();

        // Dropped, as from a removed subtree.
        Assert.Null(dispatcher.FocusNode);
        Assert.NotSame(bed.Card, bed.Root.OverFind(over));
        bed.Card.RequestFocus();

        // Refused while it leaves.
        Assert.Null(dispatcher.FocusNode);
        int clicks = 0;
        bed.Card.SetOnClick(() => clicks++);
        _ = dispatcher.InjectMouseDown(over, MouseButton.Left);
        _ = dispatcher.InjectMouseUp(over, MouseButton.Left);
        Assert.Equal(0, clicks);

        // Nothing else to reach, and not it.
        _ = dispatcher.MoveFocus(NavDirection.Down);
        Assert.Null(dispatcher.FocusNode);
    }

    [Fact]
    public void TheSheetsExitTransitionPlaysThenTheNodeGoes()
    {
        LeaveBed bed = new LeaveBed(
            ".card { opacity: 1; transition: opacity 0.5s linear; } .card:leaving { opacity: 0; }");

        LeaveHeard ended = new LeaveHeard();
        ended.Listen(bed.Card, EventType.TransitionEnd);

        bed.Card.Leave();
        Assert.True(bed.Card.IsLeaving);

        // The style pass: `:leaving` matches, the transition starts.
        bed.Frame(0.0);
        Assert.True(bed.Attached);
        Assert.True(Near(bed.Card.Alpha, 1.0f));

        bed.Frame(0.25);
        Assert.True(bed.Attached);
        Assert.True(Near(bed.Card.Alpha, 0.5f));
        Assert.Equal(0, ended.Count);

        // It ends: told, and taken off at the update's drain.
        bed.Frame(0.25);
        Assert.Equal(1, ended.Count);
        Assert.Equal("opacity", ended.Name);
        Assert.True(Near(ended.Elapsed, 0.5f));
        Assert.False(bed.Attached);

        // Out of its parent, it has left.
        Assert.False(bed.Card.IsLeaving);
    }

    [Fact]
    public void WithNoExitInTheSheetItGoesAtTheNextUpdate()
    {
        LeaveBed bed = new LeaveBed(".card { opacity: 1; }");
        bed.Card.Leave();
        bed.Styles.ApplyTree(bed.Root);

        // Never inside the style pass's walk.
        Assert.True(bed.Attached);
        bed.Root.Context.Update(SceneFixtures.Seconds(0.0));
        Assert.False(bed.Attached);
    }

    [Fact]
    public void AKeyframeExitIsToldOnceAsAnimationendAndAForwardsFillStillLetsItGo()
    {
        LeaveBed bed = new LeaveBed(
            "@keyframes out { from { opacity: 1; } to { opacity: 0; } }"
            + ".card:leaving { animation: out 0.3s linear forwards; }");

        LeaveHeard ended = new LeaveHeard();
        ended.Listen(bed.Card, EventType.AnimationEnd);
        bed.Card.Leave();
        bed.Frame(0.0);
        bed.Frame(0.15);
        Assert.True(bed.Attached);
        Assert.True(Near(bed.Card.Alpha, 0.5f));
        bed.Frame(0.15);
        Assert.Equal(1, ended.Count);
        Assert.Equal("out", ended.Name);
        Assert.True(Near(ended.Elapsed, 0.3f));
        Assert.False(bed.Attached);
    }

    [Fact]
    public void AnInfiniteAnimationRunningIsNotWaitedFor()
    {
        LeaveBed bed = new LeaveBed(
            "@keyframes pulse { from { opacity: 1; } to { opacity: 0.5; } }"
            + ".card { animation: pulse 1s infinite; }");

        bed.Frame(0.25);
        bed.Card.Leave();
        bed.Frame(0.0);
        bed.Root.Context.Update(SceneFixtures.Seconds(0.0));
        Assert.False(bed.Attached);
    }

    [Fact]
    public void ANodeTakenBackBeforeItsExitEndsStaysWhole()
    {
        LeaveBed bed = new LeaveBed(
            ".card { opacity: 1; transition: opacity 0.5s linear; } .card:leaving { opacity: 0; }");

        UIWidget shelf = new UIWidget();
        bed.Root.AddChild(shelf);
        bed.Frame(0.0);
        bed.Card.Leave();
        bed.Frame(0.0);

        // Moved elsewhere mid-exit.
        shelf.AddChild(bed.Card);
        Assert.False(bed.Card.IsLeaving);
        for (int i = 0; i < 4; i++)
        {
            bed.Frame(0.25);
        }

        Assert.Same(shelf, bed.Card.Parent);
        Assert.True(Near(bed.Card.Alpha, 1.0f));
    }

    [Fact]
    public void TransitionendTellsEachPropertyOnceAndAReplacedTransitionIsNotTold()
    {
        LeaveBed bed = new LeaveBed(
            ".card { opacity: 1; transition: opacity 0.4s linear; } .card.dim { opacity: 0.2; }");

        LeaveHeard ended = new LeaveHeard();
        ended.Listen(bed.Card, EventType.TransitionEnd);
        bed.Card.AddClass("dim");
        bed.Frame(0.0);
        bed.Frame(0.2);

        // Replaced halfway: back toward 1.
        bed.Card.RemoveClass("dim");
        bed.Frame(0.0);
        Assert.Equal(0, ended.Count);
        bed.Frame(0.4);

        // The one that ran to its end.
        Assert.Equal(1, ended.Count);
        Assert.Equal("opacity", ended.Name);
        bed.Frame(1.0);
        Assert.Equal(1, ended.Count);

        // A node not leaving stays.
        Assert.True(bed.Attached);
    }

    [Fact]
    public void LeavingReadsThroughAnAncestor()
    {
        LeaveBed bed = new LeaveBed(".card:leaving .label { opacity: 0.25; }");
        UIWidget label = new UIWidget();
        label.AddClass("label");
        bed.Card.AddChild(label);
        bed.Frame(0.0);
        Assert.True(Near(label.Alpha, 1.0f));
        bed.Card.Leave();
        bed.Styles.ApplyTree(bed.Root);
        Assert.True(Near(label.Alpha, 0.25f));
    }
}
