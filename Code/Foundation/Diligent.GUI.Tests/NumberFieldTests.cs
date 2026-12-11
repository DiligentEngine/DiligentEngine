using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// A number field 120 by 24 at the root's top left beside a focusable panel, counting what it
/// reports.
internal sealed class NumberBed
{
    public NumberBed()
    {
        Root = SceneFixtures.NewScene(400.0f, 300.0f);
        Field = new NumberField();
        Other = new Panel();

        Root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        Field.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(120.0f);
            s.Height = LayoutLength.Px(24.0f);
        });

        Root.AddChild(Field);
        Other.TabFocusable = true;
        Other.EditLayoutStyle(s =>
        {
            s.Height = LayoutLength.Px(20.0f);
            s.Width = LayoutLength.Px(20.0f);
        });

        Root.AddChild(Other);
        Root.UpdateLayout();
        Field.SetOnValueChanging(value => Inputs++);
        Field.SetOnValueChanged(value => Changes++);
        _ = Field.AddEventListener(EventType.Changed, e => ChangeEvents++);
    }

    public SceneRoot Root { get; }

    public NumberField Field { get; }

    public Panel Other { get; }

    public int Inputs { get; set; }

    public int Changes { get; set; }

    public int ChangeEvents { get; set; }

    public EventDispatcher D => Root.EventDispatcher;

    public static uint K(KeyCode k) => (uint)k;

    /// A press let go on the field: editing, all of it selected.
    public void ClickToEdit()
    {
        D.InjectMouseDown(new Float2(30.0f, 12.0f), MouseButton.Left);
        D.InjectMouseUp(new Float2(30.0f, 12.0f), MouseButton.Left);
    }
}

/// NumberField: expressions, its form, typed values committed, stepped by its arrows, keys and the
/// wheel, scrubbed, a scrub cancelled, and its mixed state; its arrows hidden when too narrow.
///
/// ALL ELEVEN CASES OF THE BEEF SUITE.
public class NumberFieldTests
{
    private static bool Near(double a, double b) =>
        System.Math.Abs(a - b)
            < 1.2e-5 * (1.0 + System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)));

    [Fact]
    public void MarkupSetsItsRangeItsFormAndItsValue()
    {
        Node? tree = MarkupFixtures.Load(
            "<NumberField min=\"-10\" max=\"10\" step=\"0.1\" value=\"2.25\" suffix=\" m\"/>");

        Assert.NotNull(tree);
        NumberField? f = tree as NumberField;
        Assert.NotNull(f);
        Assert.True(System.Math.Abs(f.Min - -10.0) < 1e-9);

        // To the step.
        Assert.True(System.Math.Abs(f.Value - 2.3) < 1e-9);
        Assert.Equal("2.3 m", f.Text);
    }

    [Fact]
    public void ExpressionsAreReadAsArithmeticOrNotAtAll()
    {
        Assert.True(Near(NumberField.EvaluateExpression("2*3")!.Value, 6.0));
        Assert.True(Near(NumberField.EvaluateExpression(" 1 + 2 * (3 - 1) / 4 ")!.Value, 2.0));
        Assert.True(Near(NumberField.EvaluateExpression("-1.5")!.Value, -1.5));
        Assert.True(Near(NumberField.EvaluateExpression("10/4")!.Value, 2.5));
        Assert.False(NumberField.EvaluateExpression("abc").HasValue);
        Assert.False(NumberField.EvaluateExpression("1/0").HasValue);
        Assert.False(NumberField.EvaluateExpression("(1+2").HasValue);
        Assert.False(NumberField.EvaluateExpression("").HasValue);
    }

    /// Signs and parentheses nested past any reasonable depth are refused, not a stack overflow;
    /// nesting a person would type still evaluates.
    [Fact]
    public void AnExpressionNestedPastAnyReasonableDepthIsRefused()
    {
        string deep = new string('(', 1000000) + "1";
        Assert.False(NumberField.EvaluateExpression(deep).HasValue);

        string signs = new string('-', 1000000) + "1";
        Assert.False(NumberField.EvaluateExpression(signs).HasValue);

        Assert.True(Near(
            NumberField.EvaluateExpression("((((((((((2))))))))))*-(-3)")!.Value, 6.0));
    }

    [Fact]
    public void WrittenWithTheStepsDecimalsBetweenItsPrefixAndSuffix()
    {
        NumberBed b = new NumberBed();
        b.Field.Step = 0.25;
        b.Field.Value = 1.5;
        Assert.Equal("1.5", b.Field.Text);
        b.Field.Prefix = "$";
        b.Field.Suffix = " ea";
        Assert.Equal("$1.5 ea", b.Field.Text);
        b.Field.IsInteger = true;

        // Whole numbers.
        Assert.True(Near(b.Field.Value, 2.0));
        Assert.Equal("$2 ea", b.Field.Text);

        // Code reports nothing.
        Assert.Equal(0, b.Changes);
    }

    [Fact]
    public void TypedTextCommitsOnReturnAsItsExpressionSnappedAndKeptInRange()
    {
        NumberBed b = new NumberBed();
        b.Field.Step = 0.5;
        b.ClickToEdit();
        Assert.True(b.Field.IsEditing);
        b.D.InjectText("2*3.6");
        b.D.InjectKeyDown(NumberBed.K(KeyCode.Return));

        // 7.2 to the step.
        Assert.True(Near(b.Field.Value, 7.0));
        Assert.Equal("7", b.Field.Text);
        Assert.Equal(1, b.Changes);
        Assert.Equal(1, b.ChangeEvents);

        b.ClickToEdit();
        b.D.InjectText("500");

        // Leaving commits too.
        b.Other.RequestFocus();

        // The maximum.
        Assert.True(Near(b.Field.Value, 100.0));
        Assert.Equal(2, b.Changes);

        b.Field.RequestFocus();
        b.ClickToEdit();
        b.D.InjectText("nonsense");
        b.D.InjectKeyDown(NumberBed.K(KeyCode.Return));

        // Back as it was.
        Assert.True(Near(b.Field.Value, 100.0));
        Assert.Equal("100", b.Field.Text);
        Assert.Equal(2, b.Changes);

        // Its prefix and suffix may be typed or left out.
        b.Field.Suffix = " px";
        b.ClickToEdit();
        b.D.InjectText("12 px");
        b.D.InjectKeyDown(NumberBed.K(KeyCode.Return));
        Assert.True(Near(b.Field.Value, 12.0));
    }

    [Fact]
    public void TheArrowsTheKeysAndTheWheelStepItEachACommittedChange()
    {
        NumberBed b = new NumberBed();
        b.Field.Step = 2.0;
        b.Field.Page = 10.0;
        b.Field.RequestFocus();
        b.D.InjectKeyDown(NumberBed.K(KeyCode.Up));
        Assert.True(Near(b.Field.Value, 2.0));
        b.D.InjectKeyDown(NumberBed.K(KeyCode.PageUp));
        Assert.True(Near(b.Field.Value, 12.0));
        b.D.InjectKeyDown(NumberBed.K(KeyCode.Down));
        Assert.True(Near(b.Field.Value, 10.0));
        Assert.Equal(3, b.Changes);

        b.D.InjectMouseWheel(new Float2(30.0f, 12.0f), new Float2(0.0f, 1.0f));
        Assert.True(Near(b.Field.Value, 12.0));

        // The up arrow, held: once on the press, then repeating.
        Rect up = b.Field.UpButton.ScreenBounds;
        Float2 at = new Float2(up.X + (up.Width * 0.5f), up.Y + (up.Height * 0.5f));
        b.D.InjectMouseMove(at);
        b.D.InjectMouseDown(at, MouseButton.Left);
        Assert.True(Near(b.Field.Value, 14.0));

        // Past the delay, then two intervals.
        b.Root.Context.Update(SceneFixtures.Seconds(0.5));
        b.Root.Context.Update(SceneFixtures.Seconds(0.13));
        b.D.InjectMouseUp(at, MouseButton.Left);
        Assert.True(b.Field.Value > 14.0);

        // The field keeps the focus.
        Assert.True(b.Field.IsFocused);
    }

    [Fact]
    public void APressAndADragScrubsItShiftFineCtrlCoarse()
    {
        NumberBed b = new NumberBed();
        b.D.InjectMouseDown(new Float2(30.0f, 12.0f), MouseButton.Left);

        // Within the threshold.
        b.D.InjectMouseMove(new Float2(32.0f, 12.0f));
        Assert.True(Near(b.Field.Value, 0.0));

        // 20 pixels: five steps.
        b.D.InjectMouseMove(new Float2(50.0f, 12.0f));
        Assert.True(Near(b.Field.Value, 5.0));
        Assert.Equal(1, b.Inputs);
        Assert.Equal(0, b.Changes);
        b.D.InjectMouseUp(new Float2(50.0f, 12.0f), MouseButton.Left);
        Assert.Equal(1, b.Changes);

        // A scrub, not a click.
        Assert.False(b.Field.IsEditing);

        // Continuous: a two-hundredth of the range per four pixels.
        b.Field.Step = 0.0;
        b.D.InjectMouseDown(new Float2(30.0f, 12.0f), MouseButton.Left);

        // A tenth: 40 pixels is 0.5.
        b.D.InjectMouseMove(new Float2(70.0f, 12.0f), Events.KeyModShift);
        Assert.True(Near(b.Field.Value, 5.5));
        b.D.InjectMouseUp(new Float2(70.0f, 12.0f), MouseButton.Left);
    }

    [Fact]
    public void EscapeMidScrubPutsTheValueBackAndReportsTheCancel()
    {
        NumberBed b = new NumberBed();
        b.Field.Value = 3.0;
        int cancels = 0;
        b.Field.SetOnValueCancelled(() => cancels++);
        b.D.InjectMouseDown(new Float2(30.0f, 12.0f), MouseButton.Left);
        b.D.InjectMouseMove(new Float2(50.0f, 12.0f));
        Assert.True(Near(b.Field.Value, 8.0));
        b.D.InjectKeyDown(NumberBed.K(KeyCode.Escape));
        Assert.True(Near(b.Field.Value, 3.0));
        Assert.Equal("3", b.Field.Text);
        Assert.Equal(1, cancels);

        // The press no longer scrubs.
        b.D.InjectMouseMove(new Float2(90.0f, 12.0f));
        b.D.InjectMouseUp(new Float2(90.0f, 12.0f), MouseButton.Left);
        Assert.True(Near(b.Field.Value, 3.0));
        Assert.Equal(0, b.Changes);
        Assert.False(b.Field.IsEditing);

        // Escape on a press not yet a scrub cancels nothing that changed.
        b.D.InjectMouseDown(new Float2(30.0f, 12.0f), MouseButton.Left);
        b.D.InjectKeyDown(NumberBed.K(KeyCode.Escape));
        b.D.InjectMouseUp(new Float2(30.0f, 12.0f), MouseButton.Left);
        Assert.Equal(1, cancels);
    }

    [Fact]
    public void MixedNoNumberShowsAndTheUsersNextChangeCommitsEvenTheValueItHeld()
    {
        NumberBed b = new NumberBed();
        b.Field.Placeholder = "Mixed";
        b.Field.Value = 4.0;
        b.Field.IsMixed = true;
        Assert.True(b.Field.IsMixed);
        Assert.Empty(b.Field.Text);

        // A press let go and Return with nothing typed: still mixed, nothing committed.
        b.ClickToEdit();
        b.D.InjectKeyDown(NumberBed.K(KeyCode.Return));
        Assert.True(b.Field.IsMixed);
        Assert.Equal(0, b.Changes);

        // Typed: the value it already held is committed all the same.
        b.D.InjectText("4");
        b.D.InjectKeyDown(NumberBed.K(KeyCode.Return));
        Assert.False(b.Field.IsMixed);
        Assert.True(Near(b.Field.Value, 4.0));
        Assert.Equal(1, b.Changes);

        // A scrub from mixed, given up: mixed again.
        b.Field.Value = 4.0;
        b.Field.IsMixed = true;
        b.Other.RequestFocus();
        b.D.InjectMouseDown(new Float2(30.0f, 12.0f), MouseButton.Left);
        b.D.InjectMouseMove(new Float2(50.0f, 12.0f));
        Assert.False(b.Field.IsMixed);
        b.D.InjectKeyDown(NumberBed.K(KeyCode.Escape));
        Assert.True(b.Field.IsMixed);
        Assert.Empty(b.Field.Text);
        b.D.InjectMouseUp(new Float2(50.0f, 12.0f), MouseButton.Left);

        // Setting the value clears it.
        b.Field.Value = 2.0;
        Assert.False(b.Field.IsMixed);
        Assert.Equal("2", b.Field.Text);
    }

    [Fact]
    public void WithWheelStepsOffTheWheelGoesOnToWhatScrolls()
    {
        NumberBed b = new NumberBed();
        b.Field.StepsOnWheel = false;
        b.Field.RequestFocus();
        b.D.InjectMouseWheel(new Float2(30.0f, 12.0f), new Float2(0.0f, 1.0f));
        Assert.True(Near(b.Field.Value, 0.0));
        Assert.Equal(0, b.Changes);
    }

    [Fact]
    public void AFieldTooNarrowForItsNumberAndItsArrowsGivesTheArrowsRoomToTheNumber()
    {
        NumberBed b = new NumberBed();

        // 120 wide: both fit.
        Assert.True(b.Field.ShowsArrows);
        Assert.True(b.Field.UpButton.Visible);

        b.Field.EditLayoutStyle(s => s.Width = LayoutLength.Px(40.0f));
        b.Root.UpdateLayout();
        Assert.False(b.Field.ShowsArrows);
        Assert.False(b.Field.UpButton.Visible);
        Assert.False(b.Field.DownButton.Visible);

        // Its keys still step it.
        b.Field.Step = 1.0;
        b.Field.Value = 5.0;
        b.Field.RequestFocus();
        b.D.InjectKeyDown(NumberBed.K(KeyCode.Up));
        Assert.True(Near(b.Field.Value, 6.0));
    }
}
