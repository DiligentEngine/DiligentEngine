using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// The text widgets beyond the ported tests: each built by its tag through its GUI table, with its
/// role, and its reflected properties set by a sheet's CSS names; a run of typing undone as one step
/// and redone; a copy and a paste from the context menu, its items lit where they would do
/// something; a password's mask under the caret and kept from the IME; a triple click and a
/// password's double click selecting all; a value cut short scrolling back; a text area's measured
/// lines and its wheel; a number field clamped at its minimum, let past its maximum and written with
/// its step's decimals; an editable label turned multiline; a colour through HSV and its hex code
/// and back.
///
/// ALL TWELVE CASES OF THE BEEF SUITE. The mock font measures a CHARACTER at 6px where the Beef's
/// measured a UTF-8 BYTE, which is this port's UTF-16 rule; where a case presses at a pixel inside
/// multi-byte text or a mask, the number is recomputed in code units and the comment says what the
/// Beef read, the behaviour under test being unchanged.
public class TextWidgetsTests
{
    private static bool Near(float a, float b) => TextFixtures.Near(a, b);

    private static bool Near(double a, double b) =>
        System.Math.Abs(a - b) < 1.2e-5 * (1.0 + System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)));

    private static uint Key(KeyCode k) => (uint)k;

    private static Float2 Centre(Node node)
    {
        Rect r = node.ScreenBounds;
        return new Float2(r.X + (r.Width * 0.5f), r.Y + (r.Height * 0.5f));
    }

    [Fact]
    public void EachTextWidgetTypeIsMadeByItsCreatorUnderItsTypesNameWithItsTagAndRole()
    {
        GuiTypeInfo[] elements =
        [
            TextField.StaticGuiType, TextArea.StaticGuiType, NumberField.StaticGuiType,
            EditableLabel.StaticGuiType, ColorSwatch.StaticGuiType, ColorPicker.StaticGuiType,
        ];

        string[] tags =
        [
            "TextField", "TextArea", "NumberField", "EditableLabel", "ColorSwatch", "ColorPicker",
        ];

        string[] cssTags =
        [
            "textfield", "textarea", "numberfield", "editablelabel", "colorswatch", "colorpicker",
        ];

        string[] roles = ["textbox", "textarea", "spinbutton", "label", "button", "group"];
        for (int i = 0; i < elements.Length; i++)
        {
            GuiTypeInfo info = elements[i];
            Assert.True(info.Tag == tags[i], $"{tags[i]}: tagged {info.Tag}");
            Assert.True(info.CanCreate);
            Node? made = info.Create() as Node;
            Assert.NotNull(made);
            Assert.Equal(info.Type, made.GetType());

            // An instance answers for its own type.
            Assert.Same(info, made.GuiType);
            UIWidget widget = (UIWidget)made;

            // What a sheet selects it by.
            Assert.Equal(cssTags[i], widget.Tag);
            Assert.True(
                widget.AccessRoleName == roles[i],
                $"{tags[i]}: role {widget.AccessRoleName}");
        }

        // Reflected, but no element: markup builds neither by a tag.
        Assert.False(TextEditBase.StaticGuiType.CanCreate);
        Assert.False(SpinButton.StaticGuiType.CanCreate);
        Assert.True(NumberField.StaticGuiType.Is(TextField.StaticGuiType));
        Assert.True(TextArea.StaticGuiType.Is(TextEditBase.StaticGuiType));
        Assert.True(EditableLabel.StaticGuiType.Is(Label.StaticGuiType));
        Assert.True(SpinButton.StaticGuiType.Is(ButtonBase.StaticGuiType));
    }

    [Fact]
    public void TheReflectedPropertiesCarryTheirCssNamesFlagsAndAccessNames()
    {
        GuiPropertyInfo? placeholder = TextField.StaticGuiType.FindCss("placeholder");
        Assert.NotNull(placeholder);
        Assert.True(placeholder.IsTranslatable);
        Assert.Equal("description", placeholder.Access);
        GuiPropertyInfo? text = TextField.StaticGuiType.FindCss("text");
        Assert.NotNull(text);
        Assert.True(text.IsTwoWay);
        Assert.Equal("value", text.Access);
        Assert.Equal("secret", TextField.StaticGuiType.FindCss("password")!.Access);
        Assert.NotNull(TextField.StaticGuiType.FindCss("max-length"));
        Assert.NotNull(TextField.StaticGuiType.FindCss("read-only"));
        Assert.NotNull(TextField.StaticGuiType.FindCss("input-filter"));
        Assert.NotNull(TextArea.StaticGuiType.FindCss("rows"));

        // A field's, not an area's.
        Assert.Null(TextArea.StaticGuiType.FindCss("password"));
        GuiPropertyInfo? value = NumberField.StaticGuiType.FindCss("value");
        Assert.NotNull(value);
        Assert.True(value.IsTwoWay);
        Assert.Equal("value", value.Access);
        Assert.Equal("min", NumberField.StaticGuiType.FindCss("min")!.Access);
        Assert.Equal("max", NumberField.StaticGuiType.FindCss("max")!.Access);
        Assert.Equal("step", NumberField.StaticGuiType.FindCss("step")!.Access);
        string[] numberCss = ["page", "integer", "prefix", "suffix", "allow-greater", "allow-lesser"];
        foreach (string css in numberCss)
        {
            Assert.True(NumberField.StaticGuiType.FindCss(css) != null, css);
        }

        Assert.True(ColorPicker.StaticGuiType.FindCss("color-value")!.IsTwoWay);
        Assert.NotNull(ColorPicker.StaticGuiType.FindCss("shows-alpha"));
        Assert.False(ColorSwatch.StaticGuiType.FindCss("color-value")!.IsTwoWay);
    }

    [Fact]
    public void ASheetSetsEachTextWidgetsReflectedPropertiesByTheirCssNames()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 600.0f);
        TextField field = new TextField();
        TextArea area = new TextArea();
        NumberField number = new NumberField();
        ColorSwatch swatch = new ColorSwatch();
        ColorPicker picker = new ColorPicker();
        UIWidget[] widgets = [field, area, number, swatch, picker];
        foreach (UIWidget w in widgets)
        {
            root.AddChild(w);
        }

        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(
            styles,
            """
            textfield { max-length: 3; read-only: true; input-filter: digits; password: true; placeholder: Name; }
            textarea { rows: 5; }
            numberfield { min: -10; max: 10; step: 0.1; page: 2; allow-greater: true; }
            colorswatch { color-value: #ff0000; }
            colorpicker { shows-alpha: false; color-value: #3366cc; }
            """);

        styles.ApplyTree(root);
        Assert.Equal(3, field.MaxLength);
        Assert.True(field.IsReadOnly);
        Assert.Equal("digits", field.InputFilterName);
        Assert.True(field.IsPassword);
        Assert.True(field.IsTextInputSecret);
        Assert.Equal("Name", field.Placeholder);
        Assert.Equal(5, area.Rows);
        Assert.True(Near(number.Min, -10.0));
        Assert.True(Near(number.Max, 10.0));
        Assert.True(Near(number.Step, 0.1));
        Assert.True(Near(number.Page, 2.0));
        Assert.True(number.AllowGreater);
        Assert.True(Near(swatch.ColorValue.R, 1.0f));
        Assert.True(Near(swatch.ColorValue.G, 0.0f));
        Assert.False(picker.ShowsAlpha);
        Assert.False(picker.AlphaStrip.Displayed);
        Assert.Equal("#3366CC", picker.HexField.Text);
    }

    [Fact]
    public void ARunOfTypingIsUndoneAsOneStepAMoveEndsTheRunRedoBringsItBack()
    {
        FieldBed fx = new FieldBed();
        _ = fx.D.InjectText("a");
        _ = fx.D.InjectText("b");

        // One run: no time passed between them.
        _ = fx.D.InjectText("c");
        _ = fx.D.InjectKeyDown(Key(KeyCode.Z), Events.KeyModCtrl);
        Assert.Equal(0, fx.Field.Text.Length);
        _ = fx.D.InjectKeyDown(Key(KeyCode.Z), Events.KeyModCtrl | Events.KeyModShift);
        Assert.Equal("abc", fx.Field.Text);

        // A move ends the run.
        _ = fx.D.InjectKeyDown(Key(KeyCode.Left));
        _ = fx.D.InjectText("d");
        Assert.Equal("abdc", fx.Field.Text);
        _ = fx.D.InjectKeyDown(Key(KeyCode.Z), Events.KeyModCtrl);
        Assert.Equal("abc", fx.Field.Text);
        _ = fx.D.InjectKeyDown(Key(KeyCode.Z), Events.KeyModCtrl);
        Assert.Equal(0, fx.Field.Text.Length);
        _ = fx.D.InjectKeyDown(Key(KeyCode.Y), Events.KeyModCtrl);
        Assert.Equal("abc", fx.Field.Text);
    }

    [Fact]
    public void ACopyAndAPasteFromTheContextMenuGoThroughTheClipboardEachItemLitWhereItWouldDoSomething()
    {
        TestClipboard clip = new TestClipboard();
        FieldBed fx = new FieldBed("hello");
        fx.D.Clipboard = clip;
        fx.Field.Caret = 0;
        _ = fx.D.InjectKeyDown(Key(KeyCode.Right), Events.KeyModShift);

        // "he" selected.
        _ = fx.D.InjectKeyDown(Key(KeyCode.Right), Events.KeyModShift);
        _ = fx.D.InjectContextMenu();
        Menu? menu = fx.Field.ContextMenu;
        Assert.NotNull(menu);
        Assert.True(menu.IsOpen);
        MenuItem? cut = menu.GetChildAt(0) as MenuItem;
        MenuItem? copy = menu.GetChildAt(1) as MenuItem;
        MenuItem? paste = menu.GetChildAt(2) as MenuItem;
        MenuItem? all = menu.GetChildAt(4) as MenuItem;
        Assert.NotNull(cut);
        Assert.NotNull(copy);
        Assert.NotNull(paste);
        Assert.NotNull(all);
        Assert.True(cut.Enabled);
        Assert.True(copy.Enabled);

        // The clipboard is empty.
        Assert.False(paste.Enabled);
        Assert.True(all.Enabled);
        Assert.Equal("Ctrl+C", copy.Shortcut);
        _ = copy.HandleActivate();
        Assert.Equal("he", clip.Text);
        Assert.False(menu.IsOpen);

        _ = fx.D.InjectKeyDown(Key(KeyCode.End));
        _ = fx.D.InjectContextMenu();

        // Nothing selected.
        Assert.False(cut.Enabled);
        Assert.False(copy.Enabled);
        Assert.True(paste.Enabled);
        _ = paste.HandleActivate();
        Assert.Equal("hellohe", fx.Field.Text);

        // Read only: what would edit is off, what would copy on.
        fx.Field.IsReadOnly = true;
        fx.Field.SelectAll();
        _ = fx.D.InjectContextMenu();
        Assert.False(cut.Enabled);
        Assert.True(copy.Enabled);
        Assert.False(paste.Enabled);
        Assert.True(all.Enabled);
    }

    [Fact]
    public void APasswordsMaskStandsUnderTheCaretAndKeepsTheIMEOutUnmaskedItIsTheTextAgain()
    {
        FieldBed fx = new FieldBed();
        fx.Field.IsPassword = true;
        _ = fx.D.InjectText("sécret");
        Assert.True(fx.D.IsTextInputSecret);
        Assert.False(fx.Field.Model.CopyAllowed);

        // Each mark one code unit (6px; the Beef's mask was three bytes, 18px, and it pressed at
        // 19): a press at 7 is after the first.
        _ = fx.D.InjectMouseDown(new Float2(7.0f, 12.0f), MouseButton.Left);
        _ = fx.D.InjectMouseUp(new Float2(7.0f, 12.0f), MouseButton.Left);
        Assert.Equal(1, fx.Field.Caret);

        // No IME in a password.
        Assert.False(fx.D.InjectComposition("xyz", 1));
        Assert.Equal("sécret", fx.Field.Text);

        fx.Field.IsPassword = false;
        Assert.False(fx.D.IsTextInputSecret);
        Assert.True(fx.Field.Model.CopyAllowed);

        // Unmasked, 13 is just past the e acute (s 0 to 6, e acute 6 to 12; the Beef, counting its
        // two bytes, had it 6 to 18 and pressed at 19). A press elsewhere first, so the next is no
        // double click.
        _ = fx.D.InjectMouseDown(new Float2(150.0f, 12.0f), MouseButton.Left);
        _ = fx.D.InjectMouseUp(new Float2(150.0f, 12.0f), MouseButton.Left);
        _ = fx.D.InjectMouseDown(new Float2(13.0f, 12.0f), MouseButton.Left);
        _ = fx.D.InjectMouseUp(new Float2(13.0f, 12.0f), MouseButton.Left);
        Assert.Equal(2, fx.Field.Caret);

        // Nor does a read-only field compose.
        fx.Field.IsReadOnly = true;
        Assert.False(fx.D.InjectComposition("xyz", 1));
    }

    [Fact]
    public void ATripleClickSelectsEverythingAPasswordsDoubleClickSelectsAllOfIt()
    {
        {
            FieldBed fx = new FieldBed("foo bar baz");
            Float2 pos = new Float2((5.0f * 6.0f) + 3.0f, 12.0f);
            for (int i = 0; i < 3; i++)
            {
                _ = fx.D.InjectMouseDown(pos, MouseButton.Left);
                _ = fx.D.InjectMouseUp(pos, MouseButton.Left);
            }

            Assert.Equal("foo bar baz", fx.Field.SelectedText);
        }

        {
            FieldBed fx = new FieldBed("ab cd");
            fx.Field.IsPassword = true;

            // On the second mark (the Beef's marks were 18px, so it pressed at 21).
            Float2 pos = new Float2(6.0f + 3.0f, 12.0f);
            _ = fx.D.InjectMouseDown(pos, MouseButton.Left);
            _ = fx.D.InjectMouseUp(pos, MouseButton.Left);
            _ = fx.D.InjectMouseDown(pos, MouseButton.Left);

            // A password is one word.
            Assert.Equal("ab cd", fx.Field.SelectedText);
        }
    }

    [Fact]
    public void AValueCutShortScrollsBackByTheLeastThatShowsTheCaret()
    {
        // 200 wide, 6px a character; the view is 198.5.
        FieldBed fx = new FieldBed();

        // 240px.
        _ = fx.D.InjectText("0123456789012345678901234567890123456789");
        Assert.True(Near(fx.Field.ScrollX, 240.0f - 198.5f));

        // 234px: no further than the text needs.
        _ = fx.D.InjectKeyDown(Key(KeyCode.Backspace));
        Assert.True(Near(fx.Field.ScrollX, 234.0f - 198.5f));
        for (int i = 0; i < 9; i++)
        {
            // 180px: it fits.
            _ = fx.D.InjectKeyDown(Key(KeyCode.Backspace));
        }

        Assert.True(Near(fx.Field.ScrollX, 0.0f));
    }

    [Fact]
    public void ATextAreaMeasuresItsWrappedLinesAndItsWheelScrollsItWithinItsText()
    {
        {
            // "alpha beta gamma" at 54 wide: three lines of 12.
            AreaBed bed = new AreaBed("alpha beta gamma");
            Float2 size = bed.Area.MeasureText(54.0f);
            Assert.True(Near(size.Y, 36.0f));
            Assert.True(size.X <= 54.0f);
            bed.Area.Text = "";
            Float2 empty = bed.Area.MeasureText(54.0f);
            Assert.True(Near(empty.X, 0.0f));

            // A line tall.
            Assert.True(Near(empty.Y, 12.0f));
        }

        {
            // 96 tall in 36.
            AreaBed bed = new AreaBed("1\n2\n3\n4\n5\n6\n7\n8");
            _ = bed.D.InjectKeyDown(Key(KeyCode.Home), Events.KeyModCtrl);
            Assert.True(Near(bed.Area.ScrollY, 0.0f));

            // Three lines a notch.
            _ = bed.D.InjectMouseWheel(new Float2(10.0f, 10.0f), new Float2(0.0f, -1.0f));
            Assert.True(Near(bed.Area.ScrollY, 36.0f));
            _ = bed.D.InjectMouseWheel(new Float2(10.0f, 10.0f), new Float2(0.0f, -1.0f));

            // No further than its text.
            Assert.True(Near(bed.Area.ScrollY, 60.0f));

            // At its end it stays.
            _ = bed.D.InjectMouseWheel(new Float2(10.0f, 10.0f), new Float2(0.0f, -1.0f));
            Assert.True(Near(bed.Area.ScrollY, 60.0f));
        }
    }

    [Fact]
    public void ANumberFieldIsClampedAtItsMinimumLetPastItsMaximumAndWrittenWithItsStepsDecimals()
    {
        {
            NumberBed b = new NumberBed();
            _ = b.D.InjectMouseMove(Centre(b.Field.DownButton));
            _ = b.D.InjectMouseDown(Centre(b.Field.DownButton), MouseButton.Left);
            _ = b.D.InjectMouseUp(Centre(b.Field.DownButton), MouseButton.Left);

            // At its minimum already.
            Assert.True(Near(b.Field.Value, 0.0));
            Assert.Equal(0, b.Changes);
            Assert.Equal(0, b.Inputs);

            b.Field.AllowGreater = true;
            b.ClickToEdit();
            _ = b.D.InjectText("150");
            _ = b.D.InjectKeyDown(Key(KeyCode.Return));
            Assert.True(Near(b.Field.Value, 150.0));
            Assert.Equal("150", b.Field.Text);
            Assert.Equal(1, b.Changes);
        }

        {
            NumberBed b = new NumberBed();
            b.Field.Min = -10.0;
            b.Field.Max = 10.0;
            b.Field.Step = 0.1;
            b.Field.Value = 2.25;
            b.Field.Suffix = " m";

            // To the step.
            Assert.True(Near(b.Field.Value, 2.3));
            Assert.Equal("2.3 m", b.Field.Text);
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            b.Field.FormatValue(-1.25, text);

            // Halves away from zero.
            Assert.Equal("-1.3 m", text.ToString());
        }
    }

    [Fact]
    public void AnEditableLabelTurnedMultilineEditsInATextAreaFromThenOnAndNotWhileEditing()
    {
        EditableBed b = new EditableBed();
        b.Editable.BeginEdit();
        Assert.IsType<TextField>(b.Editable.Editor);
        _ = b.Editable.EndEdit(false);
        b.Editable.IsMultiline = true;

        // The field it had goes.
        Assert.Null(b.Editable.Editor);
        b.Editable.BeginEdit();
        Assert.IsType<TextArea>(b.Editable.Editor);

        // Not while editing.
        b.Editable.IsMultiline = false;
        Assert.True(b.Editable.IsMultiline);
        Assert.True(b.Editable.EndEdit(true));

        // The same text: nothing to commit.
        Assert.Equal(0, b.Commits);
        Assert.Equal("layer 1", b.Editable.Text);
    }

    [Fact]
    public void AColourGoesThroughHsvAndItsHexCodeAndBackUnchanged()
    {
        string[] codes = ["#3366CC", "#FF8000", "#12AB9F", "#808080"];
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        foreach (string code in codes)
        {
            Color? parsed = CSSValues.ParseColor(code);
            Assert.True(parsed.HasValue, code);
            _ = text.Clear();
            ColorHsvs.FormatHexColor(
                ColorHsvs.FromHsv(ColorHsvs.ToHsv(parsed.Value)), false, text);

            Assert.True(text.ToString() == code, $"{code}: {text}");
        }

        Color? translucent = CSSValues.ParseColor("#3366CC80");
        Assert.True(translucent.HasValue);
        _ = text.Clear();
        ColorHsvs.FormatHexColor(
            ColorHsvs.FromHsv(ColorHsvs.ToHsv(translucent.Value)), true, text);

        Assert.Equal("#3366CC80", text.ToString());
        _ = text.Clear();
        ColorHsvs.FormatHexColor(translucent.Value, false, text);
        Assert.Equal("#3366CC", text.ToString());

        // A picker set to a colour shows its code, and gives the colour back.
        PickerBed bed = new PickerBed();
        bed.Picker.ColorValue = CSSValues.ParseColor("#12AB9F")!.Value;
        Assert.Equal("#12AB9F", bed.Picker.HexField.Text);
        _ = text.Clear();
        ColorHsvs.FormatHexColor(bed.Picker.ColorValue, true, text);
        Assert.Equal("#12AB9F", text.ToString());

        // Code reports nothing.
        Assert.Equal(0, bed.Steps);
        Assert.Equal(0, bed.Changes);
    }
}
