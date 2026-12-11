using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;
using Xunit;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.Tests;

/// The buttons beyond the ported tests: each element type built by its tag through its GUI table
/// and its reflected properties set by a sheet's CSS names; the reflection's flags and access names
/// and each widget's role; a click from a press and a release inside it (none released outside);
/// activation by Return, Space and the pad's South; a toggle bound to a command following the
/// command's checked state, and greyed with it; a check box's three states and `:indeterminate`; a
/// ButtonGroup's radios and the arrows; a switch's knob moving to the end of its track; an expander
/// opened and closed by its header's keys, reporting each change.
///
/// ALL ELEVEN CASES OF THE BEEF SUITE. Its two ButtonGroup reference-count assertions have no
/// counterpart, since nothing is reference counted here; the comments say what they read.
public class ButtonsTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    /// A new instance of `info`'s type made by its creator; null when it has none.
    private static Node? Make(GuiTypeInfo info) => info.Create() as Node;

    /// A root 400 by 300 whose children each keep their own size.
    private static SceneRoot NewRoot()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        return root;
    }

    [Fact]
    public void EachButtonTypeIsMadeByItsCreatorUnderItsTypesNameTheirPartsHaveNone()
    {
        GuiTypeInfo[] elements =
        [
            Button.StaticGuiType, CheckBox.StaticGuiType, RadioButton.StaticGuiType,
            ToggleSwitch.StaticGuiType, Expander.StaticGuiType,
        ];

        string[] tags = ["Button", "CheckBox", "RadioButton", "ToggleSwitch", "Expander"];
        string[] cssTags = ["button", "checkbox", "radio", "switch", "expander"];
        for (int i = 0; i < elements.Length; i++)
        {
            GuiTypeInfo info = elements[i];
            Assert.True(info.Tag == tags[i], $"{tags[i]}: tagged {info.Tag}");
            Assert.True(info.CanCreate);
            Node? made = Make(info);
            Assert.NotNull(made);
            Assert.Equal(info.Type, made.GetType());

            // An instance answers for its own type.
            Assert.Same(info, made.GuiType);

            // What a sheet selects it by.
            Assert.Equal(cssTags[i], ((UIWidget)made).Tag);
        }

        // Reflected, but no element: markup builds none of them by a tag.
        Assert.False(ButtonBase.StaticGuiType.CanCreate);
        Assert.False(ButtonIndicator.StaticGuiType.CanCreate);
        Assert.False(ExpanderHeader.StaticGuiType.CanCreate);

        // Each answers for its own type, its base's table after it.
        Assert.True(CheckBox.StaticGuiType.Is(ButtonBase.StaticGuiType));
        Assert.True(ExpanderHeader.StaticGuiType.Is(ButtonBase.StaticGuiType));
        Assert.True(ButtonIndicator.StaticGuiType.Is(UIWidget.StaticGuiType));
        Assert.False(Expander.StaticGuiType.Is(ButtonBase.StaticGuiType));
    }

    [Fact]
    public void TheReflectedPropertiesCarryTheirFlagsAndAccessNamesAndEachButtonItsRole()
    {
        GuiPropertyInfo? text = Button.StaticGuiType.Find("text");
        Assert.NotNull(text);
        Assert.True(text.IsTranslatable);
        Assert.Equal("name", text.Access);

        // Markup's, not a sheet's.
        Assert.Empty(text.Css);

        // Through its base's table.
        GuiPropertyInfo? checkedProperty = CheckBox.StaticGuiType.FindCss("checked");
        Assert.NotNull(checkedProperty);
        Assert.True(checkedProperty.IsTwoWay);
        Assert.False(Button.StaticGuiType.FindCss("toggle")!.IsTwoWay);
        GuiPropertyInfo? open = Expander.StaticGuiType.FindCss("open");
        Assert.NotNull(open);
        Assert.True(open.IsTwoWay);
        Assert.Equal("expanded", open.Access);
        Assert.Equal("name", Expander.StaticGuiType.FindCss("title")!.Access);
        Assert.Equal("Animated", Expander.StaticGuiType.FindCss("animate")!.Name);
        Assert.Equal("ActionOnName", Button.StaticGuiType.FindCss("action-on")!.Name);

        Button button = new Button();
        Assert.Equal("button", button.AccessRoleName);
        CheckBox check = new CheckBox();
        Assert.Equal("checkbox", check.AccessRoleName);
        RadioButton radio = new RadioButton();
        Assert.Equal("radio", radio.AccessRoleName);
        ToggleSwitch toggle = new ToggleSwitch();
        Assert.Equal("switch", toggle.AccessRoleName);
        Expander expander = new Expander();
        Assert.Equal("group", expander.AccessRoleName);

        // Its header is a button.
        Assert.Equal("button", expander.Header.AccessRoleName);
    }

    [Fact]
    public void ASheetSetsEachButtonsReflectedPropertiesByTheirCSSNames()
    {
        SceneRoot root = NewRoot();
        Button button = (Button)Make(Button.StaticGuiType)!;
        CheckBox check = (CheckBox)Make(CheckBox.StaticGuiType)!;
        RadioButton radio = (RadioButton)Make(RadioButton.StaticGuiType)!;
        ToggleSwitch toggle = (ToggleSwitch)Make(ToggleSwitch.StaticGuiType)!;
        Expander expander = (Expander)Make(Expander.StaticGuiType)!;
        Node[] all = [button, check, radio, toggle, expander];
        foreach (Node node in all)
        {
            root.AddChild(node);
        }

        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(
            styles,
            "button { toggle: true; action-on: press; repeat: true; repeat-delay: 0.25;"
            + " repeat-interval: 0.05; name: tools; icon: pic.png; } "
            + "checkbox { indeterminate: true; } "
            + "radio { name: quality; checked: true; } "
            + "switch { checked: true; } "
            + "expander { title: More; name: faq; animate: true; open: true; }");

        styles.ApplyTree(root);

        Assert.True(button.IsToggle);
        Assert.Equal(ButtonAction.Press, button.ActionOn);
        Assert.Equal("press", button.ActionOnName);
        Assert.True(button.Repeat);
        Assert.True(Near(button.RepeatDelay, 0.25f));
        Assert.True(Near(button.RepeatInterval, 0.05f));
        Assert.Equal("tools", button.Name);
        Assert.Equal("pic.png", button.Icon);

        // The icon is a part of its own.
        Assert.NotNull(button.IconPart);
        Assert.True(check.Indeterminate);
        Assert.Equal("quality", radio.Name);
        Assert.True(radio.Checked);
        Assert.True(toggle.Checked);
        Assert.Equal("More", expander.Title);
        Assert.Equal("faq", expander.Name);
        Assert.True(expander.Animated);
        Assert.True(expander.Open);
    }

    [Fact]
    public void AClickIsAPressAndAReleaseInsideItNoneWhenReleasedOutside()
    {
        SceneRoot root = NewRoot();
        Button b = new Button
        {
            Size = new Float2(80.0f, 30.0f),
        };

        root.AddChild(b);
        int clicks = 0;
        b.SetOnClick(() => clicks++);
        EventDispatcher d = root.EventDispatcher;
        _ = d.InjectMouseDown(new Float2(10.0f, 10.0f), MouseButton.Left);

        // A release button: not on the press.
        Assert.Equal(0, clicks);

        // Released elsewhere inside it.
        _ = d.InjectMouseUp(new Float2(70.0f, 20.0f), MouseButton.Left);
        Assert.Equal(1, clicks);
        _ = d.InjectMouseDown(new Float2(10.0f, 10.0f), MouseButton.Left);

        // Released outside.
        _ = d.InjectMouseUp(new Float2(200.0f, 200.0f), MouseButton.Left);
        Assert.Equal(1, clicks);

        // Not the primary button.
        _ = d.InjectMouseDown(new Float2(10.0f, 10.0f), MouseButton.Right);
        _ = d.InjectMouseUp(new Float2(10.0f, 10.0f), MouseButton.Right);
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void ReturnSpaceAndThePadsSouthActivateTheFocusedButton()
    {
        SceneRoot root = NewRoot();
        Button b = new Button
        {
            Size = new Float2(80.0f, 30.0f),
        };

        root.AddChild(b);
        int clicks = 0;
        b.SetOnClick(() => clicks++);
        EventDispatcher d = root.EventDispatcher;
        d.FocusNode = b;
        Assert.True(d.InjectKeyDown((uint)KeyCode.Return));
        Assert.Equal(1, clicks);
        _ = d.InjectKeyDown((uint)KeyCode.Space);
        Assert.Equal(2, clicks);
        d.InjectPadButton(PadButton.South);
        Assert.Equal(3, clicks);

        // A disabled button takes none of them.
        b.Enabled = false;
        _ = d.InjectKeyDown((uint)KeyCode.Return);
        d.InjectPadButton(PadButton.South);
        Assert.Equal(3, clicks);
    }

    [Fact]
    public void AToggleBoundToACommandShowsTheCommandsCheckedStateAndIsGreyedWithIt()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Command music = root.Context.DefineCommand("music");
        _ = root.OnCommand("music", (ref CommandEvent command) => music.Checked = !music.Checked);
        CheckBox area = new CheckBox
        {
            Size = new Float2(20.0f, 20.0f),
        };

        root.AddChild(area);
        area.Command = "music";
        root.Context.Update(SceneFixtures.Frame);
        Assert.True(area.Enabled);
        Assert.False(area.Checked);

        // The box asks the command; the handler toggles it.
        Assert.True(area.HandleActivate());

        // Not by itself: the command decides.
        Assert.False(area.Checked);
        root.Context.Update(SceneFixtures.Frame);
        Assert.True(music.Checked);
        Assert.True(area.Checked);

        // The command changed elsewhere: the box follows.
        music.Checked = false;
        root.Context.Update(SceneFixtures.Frame);
        Assert.False(area.Checked);
        music.Enabled = false;
        root.Context.Update(SceneFixtures.Frame);
        Assert.False(area.Enabled);
    }

    [Fact]
    public void ACheckBoxIsCheckedUncheckedOrMixedAndASheetReadsEach()
    {
        SceneRoot root = NewRoot();
        CheckBox area = new CheckBox();
        root.AddChild(area);
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(
            styles,
            "checkbox:indeterminate { opacity: 0.5; } checkbox:checked { opacity: 0.25; }");

        styles.ApplyTree(root);
        Assert.True(Near(area.Alpha, 1.0f));

        area.Indeterminate = true;
        Assert.False(area.Checked);
        Assert.Equal(WidgetStates.Indeterminate, area.WidgetStateFlags);
        styles.ApplyTree(root);
        Assert.True(Near(area.Alpha, 0.5f));

        // From the mixed state: checked, and settled.
        area.Toggle();
        Assert.True(area.Checked);
        Assert.False(area.Indeterminate);
        Assert.Equal(WidgetStates.Checked, area.WidgetStateFlags);
        styles.ApplyTree(root);
        Assert.True(Near(area.Alpha, 0.25f));

        // Mixed over checked: checked stays, the mixed state shows.
        area.Indeterminate = true;
        Assert.True(area.Checked);
        Assert.Equal(
            WidgetStates.Checked | WidgetStates.Indeterminate, area.WidgetStateFlags);

        // A choice settles it.
        area.Checked = false;
        Assert.Equal(WidgetStates.None, area.WidgetStateFlags);
    }

    [Fact]
    public void RadiosOfAButtonGroupAreExclusiveAndTheArrowsMoveRoundIt()
    {
        SceneRoot root = NewRoot();
        ButtonGroup group = new ButtonGroup();
        RadioButton[] radios = new RadioButton[3];
        for (int i = 0; i < 3; i++)
        {
            radios[i] = new RadioButton
            {
                Position = new Float2(0.0f, 40.0f * i),
                Size = new Float2(80.0f, 30.0f),
            };

            root.AddChild(radios[i]);
            radios[i].Group = group;
        }

        // WHERE THE BEEF READ group.RefCount == 4 HERE, the test's hold and each radio's, the port
        // has no reference count: the group simply lists its members.
        Assert.Equal(3, group.Buttons.Count);
        ButtonBase? changedTo = null;
        group.SetOnChanged(b => changedTo = b);
        EventDispatcher d = root.EventDispatcher;
        SceneFixtures.Click(d, new Float2(10.0f, 50.0f));
        Assert.True(radios[1].Checked);
        Assert.Same(radios[1], changedTo);

        // A checked radio is its group's current member.
        Assert.True(radios[1].IsCurrentInGroup);
        Assert.False(radios[0].IsCurrentInGroup);

        radios[1].RequestFocus();
        _ = d.InjectKeyDown((uint)KeyCode.Down);
        Assert.True(radios[2].IsFocused);
        Assert.True(radios[2].Checked);
        Assert.False(radios[1].Checked);
        Assert.Same(radios[2], changedTo);

        // Round to the first.
        _ = d.InjectKeyDown((uint)KeyCode.Down);
        Assert.True(radios[0].Checked);
        _ = d.InjectKeyDown((uint)KeyCode.Up);
        Assert.True(radios[2].Checked);
        Assert.Same(radios[2], group.Checked);

        // Code: exclusive, but not the user's change.
        radios[0].Checked = true;
        Assert.False(radios[2].Checked);
        Assert.Same(radios[2], changedTo);

        // Out of the group: alone again.
        radios[0].Group = null;
        Assert.Equal(2, group.Buttons.Count);
    }

    /// The leftmost x the vertices of `colour` reach when `node` draws.
    private static float LeftmostOf(Node node, Color colour)
    {
        VGContext canvas = new VGContext();
        DrawContext dc = new DrawContext(canvas);
        node.Draw(dc);
        float left = float.MaxValue;
        foreach (VGVertex v in canvas.GetBatch().Vertices)
        {
            if ((CoreMath.Abs(v.Color.R - colour.R) < 0.01f)
                && (CoreMath.Abs(v.Color.G - colour.G) < 0.01f)
                && (CoreMath.Abs(v.Color.B - colour.B) < 0.01f))
            {
                left = CoreMath.Min(left, v.Position.X);
            }
        }

        return left;
    }

    [Fact]
    public void ASwitchsKnobGoesToTheEndOfItsTrackWhenItIsOn()
    {
        SceneRoot root = NewRoot();
        ToggleSwitch toggle = new ToggleSwitch();
        Color knob = new Color(1.0f, 0.0f, 1.0f, 1.0f);
        toggle.SetKnobColor(knob);
        root.AddChild(toggle);
        _ = root.UpdateLayout();
        float off = LeftmostOf(toggle, knob);

        // At the track's start: its radius in, less the knob's.
        Assert.True(off < 10.0f);
        SceneFixtures.Click(root.EventDispatcher, new Float2(10.0f, 10.0f));
        Assert.True(toggle.Checked);
        float on = LeftmostOf(toggle, knob);

        // The knob's centre moves from one end's radius to the other's: 36 less 2 times 10.
        Assert.True(CoreMath.Abs(on - off - 16.0f) < 0.01f, $"moved {on - off}");
    }

    [Fact]
    public void AnExpandersHeaderOpensAndClosesItByItsKeysReportingEachChange()
    {
        SceneRoot root = NewRoot();
        Expander e = new Expander
        {
            Title = "&More",
        };

        root.AddChild(e);
        _ = root.UpdateLayout();

        // The header's text, its access key taken out.
        Assert.Equal("More", e.Title);
        List<bool> told = [];
        e.SetOnToggled(open => told.Add(open));
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(styles, "expander:checked { opacity: 0.5; }");
        styles.ApplyTree(root);
        Assert.True(Near(e.Alpha, 1.0f));

        EventDispatcher d = root.EventDispatcher;

        // Closed: its content is out of the layout.
        Assert.False(e.Content.IsTreeVisible);
        e.Header.RequestFocus();
        _ = d.InjectKeyDown((uint)KeyCode.Space);
        Assert.True(e.Open);
        Assert.True(e.Content.IsTreeVisible);
        styles.ApplyTree(root);

        // `expander:checked` styles an open one.
        Assert.True(Near(e.Alpha, 0.5f));
        _ = d.InjectKeyDown((uint)KeyCode.Return);
        Assert.False(e.Open);
        d.InjectPadButton(PadButton.South);
        Assert.True(e.Open);

        // Code's change reports too.
        e.Toggle();
        Assert.False(e.Open);
        Assert.Equal(4, told.Count);
        Assert.True(told[0] && !told[1] && told[2] && !told[3]);

        // The header is no toggle: the expander holds the state.
        Assert.False(e.Header.Checked);
    }

    /// A click on a mixed check box checks it, whatever it held before it was made mixed.
    [Fact]
    public void AClickOnAMixedCheckBoxChecksItEvenOneCheckedBeforeItWasMixed()
    {
        SceneRoot root = SceneFixtures.NewScene();
        CheckBox check = new CheckBox
        {
            Size = new Float2(20.0f, 20.0f),
        };

        root.AddChild(check);
        check.Checked = true;
        check.Indeterminate = true;
        Assert.True(check.HandleActivate());
        Assert.True(check.Checked);
        Assert.False(check.Indeterminate);
    }
}
