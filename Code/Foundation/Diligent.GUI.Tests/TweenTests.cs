using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// A widget in a GUI styled by a sheet; a frame runs the clock, then the style pass, as a host
/// does.
internal sealed class TweenBed
{
    public TweenBed(ReadOnlySpan<char> css)
    {
        Widget.Tag = "box";
        using (new Node.StyleWriteScope(Widget))
        {
            Widget.Size = new Float2(100.0f, 50.0f);
        }

        Root.AddChild(Widget);

        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css, sheet);
        Styles.StyleSheet = sheet;
        Styles.ApplyTree(Root);
    }

    public SceneRoot Root { get; } = SceneFixtures.NewScene();

    public UIWidget Widget { get; } = new UIWidget();

    public StyleManager Styles { get; } = new StyleManager();

    public float Red => Widget.Box.BackgroundColor.R;

    public void Frame(double seconds)
    {
        Root.Context.Update(SceneFixtures.Seconds(seconds));
        Styles.ApplyTree(Root);
        Root.UpdateLayout();
    }
}

/// A GUI whose data holds `score`, a whole number starting at 0, and a label bound to it.
internal sealed class TweenDataBed
{
    public TweenDataBed()
    {
        Root.AddChild(Label);

        Label label = Label;
        GUIContext gui = Root.Context;
        Label.Bind(() => label.Text = GuiValue.Format(gui.Data.Get("score")));

        Data.Set("score", 0);
        Frame(0.0);
    }

    public SceneRoot Root { get; } = SceneFixtures.NewScene();

    public Label Label { get; } = new Label();

    public DataModel Data => Root.Context.Data;

    /// The score now, which must still be a whole number.
    public int Score
    {
        get
        {
            object? v = Data.Peek("score");
            Assert.IsType<int>(v);
            return (int)v!;
        }
    }

    public void Frame(double seconds) => Root.Context.Update(SceneFixtures.Seconds(seconds));
}

/// Tweens: a property a sheet names moves over the cascade on the GUI's clock, from the value
/// underneath or a given start, and holds its end; a tween of the same property replaces the
/// running one from where it shows; delays, repeats, ping-pong and the callback at the end; a
/// property code set moving as code's; springs, groups, and a GUI's data values.
///
/// ALL TWENTY-ONE CASES OF THE BEEF SUITE. The two that waited on Slider land here, and the
/// pause case keeps its destruction half as a recorded divergence rather than a hole. The
/// one that waited on a GUI going under a tween a script still holds lands with GUIContext's
/// disposal, which disposes its roots and closes its table.
public class TweenTests
{
    private static bool Near(float a, float b) => TextFixtures.Near(a, b);

    [Fact]
    public void ASheetsPropertyMovesOverTheCascadeFromTheValueUnderneathAndHoldsItsEnd()
    {
        TweenBed bed = new TweenBed(
            "box { background-color: #000000; } box.lit { background-color: #00ff00; }");
        Tween tween = bed.Widget.Animate("background-color", "#ff0000", 1.0f, "linear");

        bed.Frame(0.5);
        Assert.True(tween.MovesStyle);
        Assert.True(Near(bed.Red, 0.5f));

        bed.Frame(0.5);
        Assert.True(Near(bed.Red, 1.0f));
        Assert.True(tween.IsDone);

        bed.Frame(0.5);
        Assert.True(Near(bed.Red, 1.0f));

        // The sheet changes underneath and the tween's end still shows.
        bed.Widget.AddClass("lit");
        bed.Frame(0.1);
        Assert.True(Near(bed.Red, 1.0f));
        Assert.True(Near(bed.Widget.Box.BackgroundColor.G, 0.0f));

        // Stopped: the property is the sheet's again.
        Assert.True(bed.Widget.StopAnimation("background-color"));
        bed.Frame(0.0);
        Assert.True(Near(bed.Red, 0.0f));
        Assert.True(Near(bed.Widget.Box.BackgroundColor.G, 1.0f));

        // Nothing moves it now.
        Assert.False(bed.Widget.StopAnimation("background-color"));
    }

    [Fact]
    public void APropertyCodeSetMovesFromCodesValueAsCodesAndCodeCanSetItAgainAfter()
    {
        // Code's opacity is the node's own, pinned as an inline style: the sheet's under it does
        // not show, and a tween of it moves code's value rather than the cascade's.
        TweenBed bed = new TweenBed("box { opacity: 1; }");
        bed.Widget.Alpha = 0.0f;
        bed.Frame(0.0);
        Assert.True(Near(bed.Widget.Alpha, 0.0f));

        Tween up = bed.Widget.Animate("opacity", "1", 1.0f, "linear");
        bed.Frame(0.5);
        Assert.False(up.MovesStyle);
        Assert.True(Near(bed.Widget.Alpha, 0.5f));

        bed.Frame(0.5);
        Assert.True(Near(bed.Widget.Alpha, 1.0f));
        Assert.True(up.IsDone);

        // Down again from code's value, and code sets it after with nothing in the way.
        bed.Widget.Alpha = 0.8f;
        bed.Widget.Animate("opacity", "0", 1.0f, "linear");
        bed.Frame(0.5);
        Assert.True(Near(bed.Widget.Alpha, 0.4f));

        bed.Frame(0.5);
        Assert.True(Near(bed.Widget.Alpha, 0.0f));

        bed.Widget.Alpha = 0.25f;
        bed.Frame(0.1);
        Assert.True(Near(bed.Widget.Alpha, 0.25f));

        // A node code never set still moves over the cascade.
        TweenBed sheet = new TweenBed("box { opacity: 1; }");
        Tween styled = sheet.Widget.Animate("opacity", "0", 1.0f, "linear");
        sheet.Frame(0.5);
        Assert.True(styled.MovesStyle);
        Assert.True(Near(sheet.Widget.Alpha, 0.5f));
    }

    [Fact]
    public void EveryValueKindATransitionMovesANumberALengthBoxShadowsATransform()
    {
        TweenBed bed = new TweenBed(
            "box { opacity: 1; width: 100; box-shadow: 0 0 0 transparent; "
            + "transform: rotate(0deg); }");

        bed.Widget.Animate("opacity", "0", 1.0f, "linear");
        bed.Widget.Animate("width", "200", 1.0f, "linear");
        bed.Widget.Animate("box-shadow", "0 4px 8px #000000", 1.0f, "linear");
        bed.Widget.Animate("transform", "rotate(90deg)", 1.0f, "linear");

        bed.Frame(0.5);
        Assert.True(Near(bed.Widget.Alpha, 0.5f));
        Assert.True(Near(bed.Widget.Size.X, 150.0f));
        Assert.Single(bed.Widget.Box.Shadows);
        Assert.True(Near(bed.Widget.Box.Shadows[0].Offset.Y, 2.0f));
        Assert.Single(bed.Widget.StyleTransforms);
        Assert.True(Near(bed.Widget.StyleTransforms[0].Angle, 0.7853982f));

        bed.Frame(0.5);
        Assert.True(Near(bed.Widget.Alpha, 0.0f));
        Assert.True(Near(bed.Widget.Size.X, 200.0f));
    }

    [Fact]
    public void AGivenStartTheEasingAndNothingToMoveFrom()
    {
        TweenBed bed = new TweenBed("box { }");
        Tween fade = bed.Widget.Animate("opacity", "1", 1.0f, "ease-in-quad");
        fade.From("0");

        // Eased in: a quarter at half the time.
        bed.Frame(0.5);
        Assert.True(Near(bed.Widget.Alpha, 0.25f));

        // A property no sheet sets, with no start, moves from its initial value, transparent.
        bed.Widget.Animate("background-color", "#ff0000", 1.0f, "linear");
        bed.Frame(0.5);
        Assert.True(Near(bed.Red, 0.5f));
        Assert.True(Near(bed.Widget.Box.BackgroundColor.A, 0.5f));
    }

    [Fact]
    public void ATweenOfTheSamePropertyReplacesTheRunningOneFromWhereItShows()
    {
        TweenBed bed = new TweenBed("box { opacity: 1; }");
        Tween first = bed.Widget.Animate("opacity", "0", 1.0f, "linear");

        bool firstFinished = false;
        first.OnFinished(() => firstFinished = true);

        bed.Frame(0.5);
        Assert.True(Near(bed.Widget.Alpha, 0.5f));

        bed.Widget.Animate("opacity", "1", 1.0f, "linear");
        Assert.True(first.IsDone);

        // No jump: the new one starts from the value showing.
        bed.Frame(0.0);
        Assert.True(Near(bed.Widget.Alpha, 0.5f));

        bed.Frame(0.5);
        Assert.True(Near(bed.Widget.Alpha, 0.75f));

        bed.Frame(0.5);
        Assert.True(Near(bed.Widget.Alpha, 1.0f));

        // Replaced, not finished, so its callback never ran.
        Assert.False(firstFinished);
    }

    [Fact]
    public void ADelayWaitsRepeatsRunAgainPingPongComesBackAndTheEndCallsBackOnce()
    {
        TweenBed bed = new TweenBed("box { opacity: 1; }");
        int finished = 0;

        Tween tween = bed.Widget.Animate("opacity", "0", 1.0f, "linear");
        tween.Delay(0.5f).Repeat(2).PingPong().OnFinished(() => finished++);

        // Waiting.
        bed.Frame(0.25);
        Assert.True(Near(bed.Widget.Alpha, 1.0f));

        // Half a second into the first run.
        bed.Frame(0.75);
        Assert.True(Near(bed.Widget.Alpha, 0.5f));

        // A quarter into the second, coming back.
        bed.Frame(0.75);
        Assert.True(Near(bed.Widget.Alpha, 0.25f));
        Assert.Equal(0, finished);

        // Back at the start.
        bed.Frame(1.0);
        Assert.True(Near(bed.Widget.Alpha, 1.0f));
        Assert.Equal(1, finished);

        // Called back once, not once per frame after.
        bed.Frame(1.0);
        Assert.Equal(1, finished);

        // Forever: still running long after, and Cancel gives the property back.
        Tween forever = bed.Widget.Animate("opacity", "0", 0.1f, "linear");
        forever.Repeat(-1);
        for (int i = 0; i < 40; i++)
        {
            bed.Frame(0.25);
        }

        Assert.False(forever.IsDone);
        forever.Cancel();
        bed.Frame(0.0);

        // The sheet's again.
        Assert.True(Near(bed.Widget.Alpha, 1.0f));
    }

    [Fact]
    public void APausedGUIsTweensStandStill()
    {
        TweenBed bed = new TweenBed("box { opacity: 1; }");
        bed.Widget.Animate("opacity", "0", 1.0f, "linear");

        bed.Frame(0.25);
        Assert.True(Near(bed.Widget.Alpha, 0.75f));

        bed.Root.Paused = true;
        bed.Frame(0.5);
        Assert.True(Near(bed.Widget.Alpha, 0.75f));

        // A GUI's own time, apart from the game's.
        bed.Root.Paused = false;
        bed.Root.TimeScale = 2.0f;
        bed.Frame(0.25);
        Assert.True(Near(bed.Widget.Alpha, 0.25f));
    }

    [Fact]
    public void OverARunningTransitionAndASheetTransitionAfterItEnds()
    {
        TweenBed bed = new TweenBed(
            "box { opacity: 1; transition: opacity 1s linear; } box.dim { opacity: 0; }");

        bed.Widget.ToggleClass("dim");
        bed.Styles.ApplyTree(bed.Root);
        bed.Frame(0.25);
        Assert.True(Near(bed.Widget.Alpha, 0.75f));

        Tween tween = bed.Widget.Animate("opacity", "1", 0.5f, "linear");
        tween.From("0.5");

        // The tween's value, over the transition's 0.5.
        bed.Frame(0.25);
        Assert.True(Near(bed.Widget.Alpha, 0.75f));

        bed.Frame(0.25);
        Assert.True(Near(bed.Widget.Alpha, 1.0f));

        // The transition ended; the tween still holds.
        bed.Frame(1.0);
        Assert.True(Near(bed.Widget.Alpha, 1.0f));
    }

    [Fact]
    public void ASequenceRunsItsStepsInOrderEachFromWhereTheLastLeftTheTime()
    {
        TweenBed bed = new TweenBed("box { opacity: 1; background-color: #000000; }");
        List<int> order = [];

        TweenSequence sequence = new TweenSequence();
        Tween fade = bed.Widget.CreateTween("opacity", "0", 1.0f, "linear");
        Tween colour = bed.Widget.CreateTween("background-color", "#ff0000", 1.0f, "linear");

        sequence.Add(fade)
            .Call(() => order.Add(1))
            .Wait(0.5f)
            .Add(colour)
            .Call(() => order.Add(2));

        int finished = 0;
        sequence.OnFinished(() => finished++);
        bed.Widget.RunAction(sequence);

        bed.Frame(0.5);
        Assert.True(Near(bed.Widget.Alpha, 0.5f));
        Assert.True(Near(bed.Red, 0.0f));

        // The fade ends at 1.0, then the call, then the wait to 1.5, then 0.25 of the colour.
        bed.Frame(1.25);
        Assert.True(Near(bed.Widget.Alpha, 0.0f));
        Assert.Single(order);
        Assert.True(Near(bed.Red, 0.25f));

        bed.Frame(1.0);
        Assert.True(Near(bed.Red, 1.0f));
        Assert.Equal(2, order.Count);
        Assert.Equal(2, order[1]);
        Assert.Equal(1, finished);
        Assert.True(sequence.IsDone);
    }

    [Fact]
    public void AParallelGroupRunsItsStepsTogetherAndEndsWithTheLastAGroupRepeats()
    {
        TweenBed bed = new TweenBed("box { opacity: 1; background-color: #000000; }");

        TweenParallel together = new TweenParallel();
        Tween fade = bed.Widget.CreateTween("opacity", "0", 0.5f, "linear");
        Tween colour = bed.Widget.CreateTween("background-color", "#ff0000", 1.0f, "linear");
        together.Add(fade).Add(colour).Repeat(2);

        int finished = 0;
        together.OnFinished(() => finished++);
        bed.Widget.RunAction(together);

        bed.Frame(0.25);
        Assert.True(Near(bed.Widget.Alpha, 0.5f));
        Assert.True(Near(bed.Red, 0.25f));

        // The fade ended at 0.5; the colour runs on.
        bed.Frame(0.5);
        Assert.True(Near(bed.Widget.Alpha, 0.0f));
        Assert.True(Near(bed.Red, 0.75f));

        // The first run ended at 1.0; a quarter into the second, each from where it showed.
        bed.Frame(0.5);
        Assert.Equal(0, finished);
        Assert.True(Near(bed.Red, 1.0f));
        Assert.True(Near(bed.Widget.Alpha, 0.0f));

        bed.Frame(1.0);
        Assert.Equal(1, finished);
        Assert.True(together.IsDone);
    }

    [Fact]
    public void ATweenStartedOnItsOwnTakesItsPropertyFromAGroupsStep()
    {
        TweenBed bed = new TweenBed("box { opacity: 1; }");

        TweenSequence sequence = new TweenSequence();
        Tween inGroup = bed.Widget.CreateTween("opacity", "0", 1.0f, "linear");
        sequence.Add(inGroup);
        bed.Widget.RunAction(sequence);

        bed.Frame(0.5);
        Assert.True(Near(bed.Widget.Alpha, 0.5f));

        // A tween started on its own finds the one inside the group.
        bed.Widget.Animate("opacity", "1", 0.5f, "linear");
        Assert.True(inGroup.IsDone);

        bed.Frame(0.25);
        Assert.True(Near(bed.Widget.Alpha, 0.75f));

        Assert.True(bed.Widget.StopAnimation("opacity"));
        bed.Frame(0.0);
        Assert.True(Near(bed.Widget.Alpha, 1.0f));
    }

    [Fact]
    public void ASpringSettlesOnItsEndLittleDampingOvershootsAndRingsBack()
    {
        TweenBed bed = new TweenBed("box { opacity: 0; }");
        int finished = 0;

        Tween spring = bed.Widget.SpringTo("opacity", "1");
        spring.OnFinished(() => finished++);
        Assert.True(spring.IsSpring);

        float last = 0.0f;
        bool rising = true;
        for (int i = 0; (i < 30) && !spring.IsDone; i++)
        {
            bed.Frame(1.0 / 60.0);

            // A damped spring comes straight in.
            rising = rising && (bed.Widget.Alpha >= last);
            last = bed.Widget.Alpha;
        }

        Assert.True(rising);

        for (int i = 0; (i < 600) && !spring.IsDone; i++)
        {
            bed.Frame(1.0 / 60.0);
        }

        Assert.True(spring.IsDone);
        Assert.Equal(1, finished);
        Assert.True(Near(bed.Widget.Alpha, 1.0f));

        // Loose: past the end, then back under it.
        TweenBed loose = new TweenBed("box { width: 100; }");
        loose.Widget.SpringTo("width", "200", 300.0f, 4.0f);

        float most = 0.0f;
        float leastAfter = 1000.0f;
        for (int i = 0; i < 240; i++)
        {
            loose.Frame(1.0 / 60.0);
            float w = loose.Widget.Size.X;
            most = (w > most) ? w : most;
            if (most > 200.0f)
            {
                leastAfter = (w < leastAfter) ? w : leastAfter;
            }
        }

        Assert.True(most > 210.0f);
        Assert.True(leastAfter < 200.0f);
    }

    [Fact]
    public void ASpringRetargetedMidFlightTurnsFromWhereItIsWithItsSpeed()
    {
        TweenBed bed = new TweenBed("box { width: 100; }");
        Tween spring = bed.Widget.SpringTo("width", "300");

        for (int i = 0; i < 6; i++)
        {
            bed.Frame(1.0 / 60.0);
        }

        float before = bed.Widget.Size.X;
        bed.Frame(1.0 / 60.0);

        // Per frame.
        float speed = bed.Widget.Size.X - before;
        Assert.True(speed > 0.0f);

        Tween again = bed.Widget.SpringTo("width", "400");

        // The SAME spring, turned, rather than a second one.
        Assert.Same(spring, again);

        float at = bed.Widget.Size.X;
        bed.Frame(1.0 / 60.0);
        float step = bed.Widget.Size.X - at;
        Assert.True(step > 0.0f);

        // No jolt: about the speed it had.
        Assert.True(TextFixtures.Near(step, speed, 0.5f));

        for (int i = 0; (i < 600) && !spring.IsDone; i++)
        {
            bed.Frame(1.0 / 60.0);
        }

        Assert.True(TextFixtures.Near(bed.Widget.Size.X, 400.0f, 0.01f));

        // Toward a value of a different kind of distance, a colour: still continuous.
        TweenBed colour = new TweenBed("box { background-color: #000000; }");
        colour.Widget.SpringTo("background-color", "#ff0000");
        for (int i = 0; i < 6; i++)
        {
            colour.Frame(1.0 / 60.0);
        }

        float shown = colour.Red;
        colour.Widget.SpringTo("background-color", "#0000ff");
        colour.Frame(0.0);
        Assert.True(Near(colour.Red, shown));
    }

    [Fact]
    public void ADataValuesNewTweenReplacesTheRunningOneFromTheValueShowing()
    {
        TweenDataBed bed = new TweenDataBed();
        Tween first = bed.Root.Context.AnimateData("score", 100.0, 1.0f, "linear");

        bed.Frame(0.5);
        Assert.Equal(50, bed.Score);

        bed.Root.Context.AnimateData("score", 0.0, 1.0f, "linear");
        bed.Frame(0.5);
        Assert.True(first.IsDone);

        // From 50 toward 0.
        Assert.Equal(25, bed.Score);

        bed.Frame(0.5);
        Assert.Equal(0, bed.Score);
    }

    [Fact]
    public void ADataValueNeverSetMovesAsANumberRetargetedItTurnsFromWhereItIsCancelledItStays()
    {
        TweenDataBed bed = new TweenDataBed();
        GUIContext gui = bed.Root.Context;

        Tween fill = gui.AnimateData("health", 1.0, 1.0f, "linear");
        bed.Frame(0.5);

        // A value never set moves as a plain number.
        Assert.IsType<double>(gui.Data.Peek("health"));
        Assert.True(Near((float)(double)gui.Data.Peek("health")!, 0.5f));

        fill.Retarget("0");
        bed.Frame(0.5);
        Assert.True(Near((float)(double)gui.Data.Peek("health")!, 0.25f));

        fill.Cancel();
        bed.Frame(1.0);
        Assert.True(fill.IsDone);

        // Cancelled, so the value stays where it was.
        Assert.True(Near((float)(double)gui.Data.Peek("health")!, 0.25f));
    }

    [Fact]
    public void ADataValuesTweenRunsAsAGroupsStepAfterAWait()
    {
        TweenDataBed bed = new TweenDataBed();
        TweenSequence sequence = new TweenSequence();
        Tween count = bed.Root.Context.CreateDataTween("score", 10.0, 0.5f, "linear");
        sequence.Wait(0.5f).Add(count);
        bed.Label.Play(sequence);

        bed.Frame(0.5);
        Assert.Equal(0, bed.Score);

        bed.Frame(0.25);
        Assert.Equal(5, bed.Score);

        bed.Frame(0.25);
        Assert.Equal(10, bed.Score);
        Assert.True(sequence.IsDone);
    }

    [Fact]
    public void ADataValueAScriptSetAFractionsTypeCountsInWholeNumbersWhenAsked()
    {
        TweenDataBed bed = new TweenDataBed();
        GUIContext gui = bed.Root.Context;

        // As a script's numbers arrive: a fraction's type, counting in whole numbers.
        gui.Data.Set("points", 0.0);
        Tween counting = gui.AnimateData("points", 100.0, 1.0f, "linear");
        counting.Whole();

        for (int i = 0; i < 7; i++)
        {
            bed.Frame(1.0 / 7.0);
            object? value = gui.Data.Peek("points");
            Assert.IsType<double>(value);

            double now = (double)value!;
            Assert.Equal(now, (long)now);
        }

        Assert.True(Near((float)(double)gui.Data.Peek("points")!, 100.0f));
    }

    [Fact]
    public void ADataValueCountsUpWithNoWidgetToDriveItInItsOwnTypeAndABoundLabelFollows()
    {
        TweenDataBed bed = new TweenDataBed();
        Tween tween = bed.Root.Context.AnimateData("score", 1500.0, 1.0f, "linear");
        Assert.True(tween.MovesData);

        // A whole number stays one, and the bound label follows it.
        bed.Frame(0.25);
        Assert.Equal(375, bed.Score);
        Assert.Equal("375", bed.Label.Text);

        bed.Frame(0.75);
        Assert.Equal(1500, bed.Score);
        Assert.Equal("1500", bed.Label.Text);
        Assert.True(tween.IsDone);
    }

    [Fact]
    public void APausedGUIsTweensStandStillAnEndedNodeTakesItsTweensWithIt()
    {
        TweenBed bed = new TweenBed("box { opacity: 1; }");
        Tween tween = bed.Widget.Animate("opacity", "0", 1.0f, "linear");
        Assert.NotNull(tween);
        bed.Frame(0.25);
        Assert.True(Near(bed.Widget.Alpha, 0.75f));
        bed.Root.Paused = true;
        bed.Frame(0.5);
        Assert.True(Near(bed.Widget.Alpha, 0.75f));
        bed.Root.Paused = false;

        // A GUI's own time, apart from the game's.
        bed.Root.TimeScale = 2.0f;
        bed.Frame(0.25);
        Assert.True(Near(bed.Widget.Alpha, 0.25f));

        // WHERE THE BEEF FREED THE WIDGET and its tween went with it, the port disposes it, and
        // the tween goes the same way: the manager held its target weakly in both.
        bed.Styles.Forget(bed.Widget);
        bed.Widget.Dispose();
        bed.Frame(0.1);
        Assert.True(bed.Root.ActionManager!.IsEmpty);
    }

    [Fact]
    public void AReflectedPropertyMovesThroughItsAccessorsAsCodes()
    {
        TweenBed bed = new TweenBed("box { }");
        Slider slider = new Slider
        {
            Max = 100.0,
        };

        Label label = new Label();
        bed.Root.AddChild(slider);
        bed.Root.AddChild(label);
        Tween value = slider.Animate("value", "80", 1.0f, "linear");

        // The start is the value it has at its first frame.
        slider.Value = 20.0;
        Tween colour = label.Animate("textColor", "#ffffff", 1.0f, "linear");
        _ = colour.From("#000000");
        Tween x = label.Animate("x", "40", 1.0f, "linear");
        Assert.NotNull(x);
        bed.Frame(0.5);
        Assert.False(value.MovesStyle);
        Assert.True(Near((float)slider.Value, 50.0f));
        Assert.True(Near(label.TextColor.R, 0.5f));
        Assert.True(Near(label.X, 20.0f));
        bed.Frame(0.5);
        Assert.True(Near((float)slider.Value, 80.0f));

        // A name nothing has: the tween ends at once, touching nothing.
        Tween nothing = label.Animate("no-such-thing", "1", 1.0f);
        bed.Frame(0.1);
        Assert.True(nothing.IsDone);
    }

    [Fact]
    public void ASpringMovesAReflectedPropertyAndRunsAsAGroupsStep()
    {
        TweenBed bed = new TweenBed("box { }");
        Slider slider = new Slider
        {
            Max = 100.0,
        };

        bed.Root.AddChild(slider);
        Tween spring = slider.SpringTo("value", "60");
        for (int i = 0; (i < 600) && !spring.IsDone; ++i)
        {
            bed.Frame(1.0 / 60.0);
        }

        Assert.True(System.Math.Abs(slider.Value - 60.0) < 1.2e-5 * 61.0);

        TweenSequence sequence = new TweenSequence();
        Tween step = bed.Widget.CreateTween("opacity", "0", 0.0f);
        _ = step.Spring(400.0f, 40.0f);
        bool after = false;
        _ = sequence.Add(step).Call(() => after = true);
        bed.Widget.RunAction(sequence);
        for (int i = 0; (i < 600) && !sequence.IsDone; ++i)
        {
            bed.Frame(1.0 / 60.0);
        }

        Assert.True(after);
        Assert.True(Near(bed.Widget.Alpha, 0.0f));
    }
    [Fact]
    public void ATweenKeptPastItsGUIFindsNoTargetAndTouchesNothingThatHasGone()
    {
        SceneRoot root = SceneFixtures.NewScene();
        UIWidget widget = new UIWidget
        {
            Tag = "box",
        };

        root.AddChild(widget);
        StyleManager styles = new StyleManager();
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse("box { opacity: 1; }", sheet);
        styles.StyleSheet = sheet;
        styles.ApplyTree(root);
        Tween tween = widget.Animate("opacity", "0", 1.0f, "linear");
        root.Context.Update(SceneFixtures.Seconds(0.25));
        styles.ApplyTree(root);
        Assert.True(Near(widget.Alpha, 0.75f));
        Assert.Same(widget, tween.ResolveTarget());

        // The GUI goes, its widget and its manager with it; the tween is held here, as a script
        // would hold one. Its weak target's table is kept by it, closed: no target, and nothing of
        // what has gone is reached. WHERE THE BEEF DROPPED THE ROOT'S LAST REFERENCE, this disposes
        // the context, which disposes its roots and closes its table.
        styles.Forget(widget);
        root.Context.Dispose();
        Assert.Null(tween.ResolveTarget());
        tween.Retarget("1");
        tween.Cancel();
        Assert.Null(tween.ResolveTarget());
        Assert.True(tween.IsDone);
    }
}
