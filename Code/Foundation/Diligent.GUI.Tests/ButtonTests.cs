using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// The button core: toggle, activation on the press, repeat on the GUI's clock, groups by a name
/// or a ButtonGroup, the arrows round a group, and the text, icon and indicator parts.
///
/// ALL TWELVE CASES OF THE BEEF SUITE. The checked-icon one waited on MarkupFixtures for its
/// second half and lands with it.
public class ButtonTests
{
    private static bool Near(float a, float b) => TextFixtures.Near(a, b);

    /// A root 400 by 300 whose children each keep their own size.
    private static SceneRoot NewRoot()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);

        // Each at its own size, rather than stretched.
        root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        return root;
    }

    /// A new `T` at `at`, of `size`, the last child of `root`.
    private static T Place<T>(SceneRoot root, Float2 at, Float2 size)
        where T : UIWidget, new()
    {
        T b = new T
        {
            Position = at,
            Size = size,
        };

        root.AddChild(b);
        return b;
    }

    /// A new `T` at `at`, 80 by 30.
    private static T Place<T>(SceneRoot root, Float2 at)
        where T : UIWidget, new() =>
        Place<T>(root, at, new Float2(80.0f, 30.0f));

    /// The pointer over `at`, then a press and its release there.
    private static void Click(EventDispatcher d, Float2 at)
    {
        d.InjectMouseMove(at);
        d.InjectMouseDown(at, MouseButton.Left);
        d.InjectMouseUp(at, MouseButton.Left);
    }

    [Fact]
    public void AToggleReportsTheUsersChangeNotCodes()
    {
        SceneRoot root = NewRoot();
        Button b = Place<Button>(root, new Float2(0.0f, 0.0f));

        int toggled = 0;
        int changes = 0;
        bool last = false;
        b.SetOnToggled(on =>
        {
            toggled++;
            last = on;
        });

        b.AddEventListener(EventType.Changed, e => changes++);

        // Not a toggle yet, so there is no state to set.
        b.Checked = true;
        Assert.False(b.Checked);

        b.IsToggle = true;
        Click(root.EventDispatcher, new Float2(10.0f, 10.0f));
        Assert.True(b.Checked);
        Assert.Equal(1, toggled);
        Assert.True(last);
        Assert.Equal(1, changes);
        Assert.NotEqual(0u, b.WidgetStateFlags & WidgetStates.Checked);

        // Code's change is reported to bindings only.
        b.Checked = false;
        Assert.False(b.Checked);
        Assert.Equal(1, toggled);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void ActingOnThePressActivatesOnceWithNoClickOnTheRelease()
    {
        SceneRoot root = NewRoot();
        Button b = Place<Button>(root, new Float2(0.0f, 0.0f));
        b.ActionOnName = "press";
        Assert.Equal(ButtonAction.Press, b.ActionOn);

        int clicks = 0;
        int heard = 0;
        b.SetOnClick(() => clicks++);
        b.AddEventListener(EventType.MouseClick, e => heard++);

        EventDispatcher d = root.EventDispatcher;

        d.InjectMouseDown(new Float2(10.0f, 10.0f), MouseButton.Left);
        Assert.Equal(1, clicks);

        // A listener hears the activation as a click.
        Assert.Equal(1, heard);

        // The release makes no second click.
        d.InjectMouseUp(new Float2(10.0f, 10.0f), MouseButton.Left);
        Assert.Equal(1, clicks);
        Assert.Equal(1, heard);

        // The next ordinary press clicks as usual on another button.
        Button other = Place<Button>(root, new Float2(100.0f, 0.0f));
        int otherClicks = 0;
        other.SetOnClick(() => otherClicks++);
        Click(d, new Float2(110.0f, 10.0f));
        Assert.Equal(1, otherClicks);
    }

    [Fact]
    public void ARepeatButtonRepeatsAfterItsDelayWhileHeldAndOverIt()
    {
        SceneRoot root = NewRoot();
        Button b = Place<Button>(root, new Float2(0.0f, 0.0f));
        b.Repeat = true;
        b.RepeatDelay = 0.5f;
        b.RepeatInterval = 0.1f;

        int clicks = 0;
        b.SetOnClick(() => clicks++);

        EventDispatcher d = root.EventDispatcher;
        GUIContext gui = root.Context;

        d.InjectMouseMove(new Float2(10.0f, 10.0f));
        d.InjectMouseDown(new Float2(10.0f, 10.0f), MouseButton.Left);

        // The press itself.
        Assert.Equal(1, clicks);

        gui.Update(SceneFixtures.Seconds(0.4));

        // Within the delay.
        Assert.Equal(1, clicks);

        // 0.05 past the delay, which is not yet one interval.
        gui.Update(SceneFixtures.Seconds(0.15));
        Assert.Equal(1, clicks);

        // 0.15 past: one interval.
        gui.Update(SceneFixtures.Seconds(0.1));
        Assert.Equal(2, clicks);

        // OFF IT, IT PAUSES; back over it, it goes on.
        d.InjectMouseMove(new Float2(300.0f, 200.0f));
        gui.Update(SceneFixtures.Seconds(0.5));
        Assert.Equal(2, clicks);

        d.InjectMouseMove(new Float2(10.0f, 10.0f));
        gui.Update(SceneFixtures.Seconds(0.1));
        Assert.Equal(3, clicks);

        // Released: no second click from the release, and no more repeats.
        d.InjectMouseUp(new Float2(10.0f, 10.0f), MouseButton.Left);
        Assert.Equal(3, clicks);
        gui.Update(SceneFixtures.Seconds(1.0));
        Assert.Equal(3, clicks);
    }

    [Fact]
    public void RadiosOfOneNameAreAGroupWithinTheirGUIOnly()
    {
        SceneRoot root = NewRoot();
        RadioButton low = Place<RadioButton>(root, new Float2(0.0f, 0.0f));
        RadioButton mid = Place<RadioButton>(root, new Float2(0.0f, 40.0f));
        RadioButton high = Place<RadioButton>(root, new Float2(0.0f, 80.0f));
        foreach (RadioButton r in new[] { low, mid, high })
        {
            r.Name = "quality";
        }

        // ANOTHER GUI'S RADIO OF THE SAME NAME IS ANOTHER GROUP.
        SceneRoot otherRoot = NewRoot();
        RadioButton elsewhere = Place<RadioButton>(otherRoot, new Float2(0.0f, 0.0f));
        elsewhere.Name = "quality";
        elsewhere.Checked = true;

        List<ButtonBase> group = [];
        mid.CollectGroup(group);
        Assert.Equal(3, group.Count);
        Assert.Same(low, group[0]);
        Assert.Same(high, group[2]);

        EventDispatcher d = root.EventDispatcher;
        Click(d, new Float2(10.0f, 50.0f));
        Assert.True(mid.Checked);

        Click(d, new Float2(10.0f, 90.0f));
        Assert.True(high.Checked);
        Assert.False(mid.Checked);
        Assert.False(low.Checked);

        // A checked radio stays checked.
        Click(d, new Float2(10.0f, 90.0f));
        Assert.True(high.Checked);

        // The other GUI's is untouched.
        Assert.True(elsewhere.Checked);

        // Code too keeps the group exclusive.
        low.Checked = true;
        Assert.False(high.Checked);
    }

    [Fact]
    public void AButtonGroupMakesTogglesExclusiveAndMayAllowNone()
    {
        SceneRoot root = NewRoot();
        ButtonGroup group = new ButtonGroup();
        Button a = Place<Button>(root, new Float2(0.0f, 0.0f));
        Button b = Place<Button>(root, new Float2(100.0f, 0.0f));

        ButtonBase? changedTo = null;
        group.SetOnChanged(button => changedTo = button);

        foreach (Button x in new[] { a, b })
        {
            x.IsToggle = true;
            x.Group = group;
        }

        Assert.Equal(2, group.Buttons.Count);

        EventDispatcher d = root.EventDispatcher;
        Click(d, new Float2(10.0f, 10.0f));
        Assert.True(a.Checked);
        Assert.Same(a, changedTo);

        Click(d, new Float2(110.0f, 10.0f));
        Assert.True(b.Checked);
        Assert.False(a.Checked);
        Assert.Same(b, group.Checked);

        // Kept, since the group does not allow none.
        Click(d, new Float2(110.0f, 10.0f));
        Assert.True(b.Checked);

        group.AllowsNone = true;
        Click(d, new Float2(110.0f, 10.0f));
        Assert.False(b.Checked);
        Assert.Null(group.Checked);

        // A button that goes leaves its group.
        b.RemoveFromParent();
        b.Group = null;
        Assert.Single(group.Buttons);
    }

    [Fact]
    public void TheArrowsMoveRoundAnExclusiveGroupCheckingAsTheyGo()
    {
        SceneRoot root = NewRoot();
        RadioButton r0 = Place<RadioButton>(root, new Float2(0.0f, 0.0f));
        RadioButton r1 = Place<RadioButton>(root, new Float2(0.0f, 40.0f));
        RadioButton r2 = Place<RadioButton>(root, new Float2(0.0f, 80.0f));
        foreach (RadioButton r in new[] { r0, r1, r2 })
        {
            r.Name = "g";
        }

        int changes = 0;
        r1.AddEventListener(EventType.Changed, e => changes++);
        r1.Enabled = false;

        EventDispatcher d = root.EventDispatcher;

        r0.RequestFocus();

        // Past the disabled one.
        d.InjectKeyDown((uint)KeyCode.Down);
        Assert.True(r2.IsFocused);
        Assert.True(r2.Checked);

        // Round to the first.
        d.InjectKeyDown((uint)KeyCode.Down);
        Assert.True(r0.IsFocused);
        Assert.True(r0.Checked);
        Assert.False(r2.Checked);

        r1.Enabled = true;
        d.InjectKeyDown((uint)KeyCode.Right);
        Assert.True(r1.Checked);
        Assert.Equal(1, changes);

        d.InjectKeyDown((uint)KeyCode.Up);
        Assert.True(r0.Checked);

        // AN UNGROUPED TOGGLE LEAVES THE ARROWS TO NAVIGATION.
        CheckBox lone = Place<CheckBox>(root, new Float2(200.0f, 0.0f));
        lone.RequestFocus();
        d.InjectKeyDown((uint)KeyCode.Down);
        Assert.False(lone.Checked);
    }

    [Fact]
    public void InRightToLeftLeftMovesOnThroughAnExclusiveGroupAndRightBack()
    {
        SceneRoot root = NewRoot();
        root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);

        RadioButton r0 = Place<RadioButton>(root, new Float2(0.0f, 0.0f));
        RadioButton r1 = Place<RadioButton>(root, new Float2(0.0f, 40.0f));
        r0.Name = "g";
        r1.Name = "g";

        EventDispatcher d = root.EventDispatcher;
        r0.RequestFocus();

        d.InjectKeyDown((uint)KeyCode.Left);
        Assert.True(r1.Checked);

        d.InjectKeyDown((uint)KeyCode.Right);
        Assert.True(r0.Checked);
    }

    [Fact]
    public void ItsTextAndIconArePartsAfterItsIndicatorInItsTextStyle()
    {
        Button b = new Button();
        Assert.Null(b.TextPart);
        Assert.Equal(0, b.ChildCount);

        b.Text = "Save";
        Assert.NotNull(b.TextPart);
        Assert.Equal("text", b.TextPart.Tag);
        Assert.Equal("Save", b.Text);
        Assert.False(b.TextPart.HitTestVisible);

        // An icon: image content.
        ImageDrawable icon = new ImageDrawable();
        b.SetIcon(icon);
        Assert.NotNull(b.IconPart);
        Assert.Same(b.IconPart, b.GetChildAt(0));
        Assert.Same(b.TextPart, b.GetChildAt(1));

        b.TextColor = Color.Green;
        Assert.Equal(Color.Green, b.TextPart.TextColor);

        b.SetIcon(null);
        Assert.Null(b.IconPart);
        Assert.Equal(1, b.ChildCount);

        // An indicator comes first of all.
        CheckBox check = new CheckBox();
        check.Text = "Music";
        Assert.Equal(2, check.ChildCount);
        Assert.Same(check.IndicatorPart, check.GetChildAt(0));
        Assert.Equal("indicator", ((UIWidget)check.IndicatorPart!).Tag);
        Assert.Same(check.TextPart, check.GetChildAt(1));
    }

    [Fact]
    public void MarkupContentSitsInsideItAndItsSizeIsItsContents()
    {
        SceneRoot root = NewRoot();
        CheckBox check = new CheckBox();
        root.AddChild(check);
        root.UpdateLayout();

        // The indicator alone.
        Assert.True(Near(check.Size.X, 20.0f));
        Assert.True(Near(check.Size.Y, 20.0f));

        ToggleSwitch sw = new ToggleSwitch();
        root.AddChild(sw);

        Panel extra = new Panel { Size = new Float2(30.0f, 10.0f) };
        sw.AddChild(extra);
        root.UpdateLayout();

        // The track, the gap, and the content.
        Assert.True(Near(sw.Size.X, 36.0f + 6.0f + 30.0f));
    }

    [Fact]
    public void ACommandsLabelFillsAButtonWithNoTextOfItsOwn()
    {
        Button b = new Button();
        b.OnBoundCommandText("Play", "", "");
        Assert.Equal("Play", b.Text);

        b.OnBoundCommandText("Pause", "", "");
        Assert.Equal("Pause", b.Text);

        // Its own text wins from then on.
        b.Text = "Mine";
        b.OnBoundCommandText("Stop", "", "");
        Assert.Equal("Mine", b.Text);
    }

    [Fact]
    public void ItsTextPartIsAlignedAsTheButtonIsCentredOnAButtonAtItsStartBesideAnIndicator()
    {
        Button b = new Button();
        b.Text = "OK";
        Assert.Equal(TextHAlign.Center, b.TextPart!.TextAlignH);

        b.SetTextAlignment(TextHAlign.Right, TextVAlign.Middle);
        Assert.Equal(TextHAlign.Right, b.TextPart.TextAlignH);

        CheckBox check = new CheckBox();
        check.Text = "Music";
        Assert.Equal(TextHAlign.Start, check.TextPart!.TextAlignH);
    }

    [Fact]
    public void AToggleShowsItsCheckedIconWhileCheckedItsOwnIconOtherwise()
    {
        // A play button showing pause while it plays: what a click does then.
        SceneRoot root = NewRoot();
        Button b = Place<Button>(root, new Float2(0.0f, 0.0f));
        b.IsToggle = true;
        b.Icon = "icons/play.svg";
        b.CheckedIcon = "icons/pause.svg";
        Assert.NotNull(b.IconPart);
        Assert.Equal("icons/play.svg", b.IconPart.Source);

        // From code (a bound action checked).
        b.Checked = true;
        Assert.Equal("icons/pause.svg", b.IconPart.Source);

        // Its own icon is still its own.
        Assert.Equal("icons/play.svg", b.Icon);

        // By the user.
        Click(root.EventDispatcher, new Float2(10.0f, 10.0f));
        Assert.False(b.Checked);
        Assert.Equal("icons/play.svg", b.IconPart.Source);

        // From markup.
        Node? loaded = MarkupFixtures.Load(
            "<Button toggle=\"true\" icon=\"icons/play.svg\" checked-icon=\"icons/pause.svg\"/>");

        Assert.NotNull(loaded);
        Button? marked = loaded as Button;
        Assert.NotNull(marked);
        Assert.Equal("icons/pause.svg", marked.CheckedIcon);
        marked.Checked = true;
        Assert.NotNull(marked.IconPart);
        Assert.Equal("icons/pause.svg", marked.IconPart.Source);
    }
}
