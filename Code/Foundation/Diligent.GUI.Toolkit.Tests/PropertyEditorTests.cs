using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Xunit;
using static Diligent.GUI.ToolkitTests.ToolkitFixtures;

namespace Diligent.GUI.ToolkitTests;

/// Records each call as text: "begin p", "preview p=v", "commit p=v", "commit p=v&amp;mask",
/// "cancel p".
public sealed class RecordingEditHost : IPropertyEditHost
{
    public List<string> Calls { get; } = [];

    public string Last => (Calls.Count == 0) ? string.Empty : Calls[^1];

    public void BeginPropertyEdit(ReadOnlySpan<char> path) =>
        Calls.Add(string.Create(CultureInfo.InvariantCulture, $"begin {path}"));

    public void PreviewPropertyEdit(ReadOnlySpan<char> path, PropertyWrite write) =>
        Calls.Add(
            string.Create(
                CultureInfo.InvariantCulture, $"preview {path}={write.Value}"));

    public void CommitPropertyEdit(ReadOnlySpan<char> path, PropertyWrite write) =>
        Calls.Add(
            (write.Mask == ulong.MaxValue)
                ? string.Create(
                    CultureInfo.InvariantCulture, $"commit {path}={write.Value}")
                : string.Create(
                    CultureInfo.InvariantCulture,
                    $"commit {path}={write.Value}&{write.Mask}"));

    public void CancelPropertyEdit(ReadOnlySpan<char> path) =>
        Calls.Add(string.Create(CultureInfo.InvariantCulture, $"cancel {path}"));

    public bool EditPropertyList(ReadOnlySpan<char> path, ListEdit edit)
    {
        ArgumentNullException.ThrowIfNull(edit);

        Calls.Add(
            string.Create(
                CultureInfo.InvariantCulture,
                $"list {path} {(int)edit.Kind} {edit.Index}"));
        return true;
    }

    public void GetChildProperties(ReadOnlySpan<char> path, List<PropertyInfo> outInfos)
    {
    }

    public PropertyValue ReadPropertyValue(ReadOnlySpan<char> path, PropertyKind kind) =>
        default;

    public void Clear() => Calls.Clear();
}

/// A root 400 by 300 whose editors the bed holds, a host recording their calls.
public sealed class EditorBed
{
    public EditorBed()
    {
        Root = NewRoot(400.0f, 300.0f);
        Root.EditLayoutStyle(s => s.AlignItems = Align.Start);
    }

    public SceneRoot Root { get; }

    public RecordingEditHost Host { get; } = new RecordingEditHost();

    public EventDispatcher D => Root.EventDispatcher!;

    public static uint K(KeyCode k) => (uint)k;

    public static PropertyValue Value(Variant value, bool mixed = false) =>
        new PropertyValue
        {
            Value = value,
            Mixed = mixed,
        };

    public static Float2 Centre(Node node)
    {
        ArgumentNullException.ThrowIfNull(node);

        Rect r = node.ScreenBounds;
        return new Float2(r.X + (r.Width * 0.5f), r.Y + (r.Height * 0.5f));
    }

    public T Editor<T>(PropertyInfo info, PropertyValue value, string path = "p")
        where T : PropertyEditor, new()
    {
        T editor = new T();
        editor.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(160.0f);
            s.Height = LayoutLength.Px(24.0f);
        });

        Root.AddChild(editor);
        editor.Bind(Host, path, info, value);
        Root.UpdateLayout();
        return editor;
    }

    /// An info of `kind` named "p".
    public static PropertyInfo Info(PropertyKind kind) =>
        new PropertyInfo
        {
            Name = "p",
            Kind = kind,
        };

    public void Click(Float2 at)
    {
        _ = D.InjectMouseMove(at);
        _ = D.InjectMouseDown(at, MouseButton.Left);
        _ = D.InjectMouseUp(at, MouseButton.Left);
        Root.UpdateLayout();
    }
}

/// The property grid's editors: chosen by hint, then kind, else a row saying none fits; each shows
/// a value or the mixed state, and edits as a gesture (a scrub previewed and committed on release
/// or cancelled by Escape; a click, a pick or a typed value committed at once; a flag written
/// alone, through its mask).
public class PropertyEditorTests
{
    [Fact]
    public void ChosenByHintThenKindElseARowThatSaysNoneFits()
    {
        PropertyEditorRegistry registry = new PropertyEditorRegistry();
        Toolkit.RegisterDefaultPropertyEditors(registry);
        EditorBed bed = new EditorBed();
        PropertyInfo info = EditorBed.Info(PropertyKind.Float);
        uint number = registry.Choose(info);
        Assert.NotEqual(PropertyEditorRegistry.NoEditor, number);
        Assert.IsType<NumberPropertyEditor>(registry.Create(number));

        // A number over its range.
        info.Hint = "slider";
        Assert.IsType<SliderPropertyEditor>(registry.Create(registry.Choose(info)));

        // No editor takes the hint: the kind's does.
        info.Hint = "dial";
        Assert.Equal(number, registry.Choose(info));
        uint before = registry.Generation;
        registry.RegisterHint("dial", () => new BoolPropertyEditor());
        Assert.NotEqual(before, registry.Generation);
        uint dial = registry.Choose(info);
        Assert.NotEqual(number, dial);
        Assert.IsType<BoolPropertyEditor>(registry.Create(dial));

        info.Kind = PropertyKind.Group;
        info.Hint = "curve";
        Assert.Equal(PropertyEditorRegistry.NoEditor, registry.Choose(info));
        UnknownPropertyEditor unknown = bed.Editor<UnknownPropertyEditor>(info, default);
        Assert.Equal("No editor for curve", unknown.Message);
        info.Hint = string.Empty;
        unknown.Bind(bed.Host, "p", info, default);
        Assert.Equal("No editor for group", unknown.Message);
    }

    [Fact]
    public void ABoolShowsMixedAsIndeterminateAndAClickCommitsAtOnce()
    {
        EditorBed bed = new EditorBed();
        BoolPropertyEditor editor = bed.Editor<BoolPropertyEditor>(
            EditorBed.Info(PropertyKind.Bool),
            EditorBed.Value(new Variant(false), true),
            "visible");
        Assert.True(editor.CheckBox.Indeterminate);
        bed.Click(EditorBed.Centre(editor.CheckBox));
        Assert.Equal(2, bed.Host.Calls.Count);
        Assert.Equal("begin visible", bed.Host.Calls[0]);
        Assert.Equal("commit visible=true", bed.Host.Calls[1]);

        PropertyInfo locked = EditorBed.Info(PropertyKind.Bool);
        locked.ReadOnly = true;
        editor.Bind(bed.Host, "visible", locked, EditorBed.Value(new Variant(true)));
        bed.Click(EditorBed.Centre(editor.CheckBox));

        // Read only: nothing.
        Assert.Equal(2, bed.Host.Calls.Count);
    }

    [Fact]
    public void ANumbersScrubPreviewsCommitsOnReleaseOrCancelsOnEscape()
    {
        EditorBed bed = new EditorBed();
        PropertyInfo info = EditorBed.Info(PropertyKind.Float);
        info.HasRange = true;
        info.Min = 0.0;
        info.Max = 1000.0;
        info.Step = 1.0;
        NumberPropertyEditor editor = bed.Editor<NumberPropertyEditor>(
            info, EditorBed.Value(new Variant(10.0)), "speed");
        NumberField field = editor.Field;
        CheckNear(field.Value, 10.0);

        // The grid scrolls.
        Assert.False(field.StepsOnWheel);

        Float2 centre = EditorBed.Centre(field);
        Float2 at = new Float2(centre.X - 40.0f, centre.Y);
        _ = bed.D.InjectMouseDown(at, MouseButton.Left);

        // Five steps.
        _ = bed.D.InjectMouseMove(new Float2(at.X + 20.0f, at.Y));

        // Ten.
        _ = bed.D.InjectMouseMove(new Float2(at.X + 40.0f, at.Y));
        _ = bed.D.InjectMouseUp(new Float2(at.X + 40.0f, at.Y), MouseButton.Left);
        Assert.Equal(4, bed.Host.Calls.Count);
        Assert.Equal("begin speed", bed.Host.Calls[0]);
        Assert.Equal("preview speed=15", bed.Host.Calls[1]);
        Assert.Equal("preview speed=20", bed.Host.Calls[2]);
        Assert.Equal("commit speed=20", bed.Host.Calls[3]);

        bed.Host.Clear();
        _ = bed.D.InjectMouseDown(at, MouseButton.Left);
        _ = bed.D.InjectMouseMove(new Float2(at.X + 20.0f, at.Y));
        _ = bed.D.InjectKeyDown(EditorBed.K(KeyCode.Escape));
        _ = bed.D.InjectMouseUp(new Float2(at.X + 20.0f, at.Y), MouseButton.Left);
        Assert.Equal(3, bed.Host.Calls.Count);
        Assert.Equal("cancel speed", bed.Host.Last);
        CheckNear(field.Value, 20.0);
    }

    [Fact]
    public void ASlidersDragPreviewsAndCommitsOnReleaseTheFieldFollowingEscapePutsItBack()
    {
        EditorBed bed = new EditorBed();
        PropertyInfo info = EditorBed.Info(PropertyKind.Float);
        info.Hint = "slider";
        info.HasRange = true;
        info.Min = 0.0;
        info.Max = 1.0;
        info.Step = 0.01;
        SliderPropertyEditor editor = bed.Editor<SliderPropertyEditor>(
            info, EditorBed.Value(new Variant(0.25)), "rough");
        Slider slider = editor.Slider;
        NumberField field = editor.Field;
        CheckNear(slider.Value, 0.25);
        CheckNear(field.Value, 0.25);

        // The grid scrolls.
        Assert.False(slider.StepsOnWheel);
        Assert.False(field.StepsOnWheel);
        Rect track = slider.ScreenBounds;

        // The slider takes the room.
        Assert.True(track.Width > 40.0f);

        // Its value after it.
        Assert.True(field.ScreenBounds.X >= (track.X + track.Width - 0.5f));

        float y = track.Y + (track.Height * 0.5f);
        Float2 start = new Float2(track.X + (track.Width * 0.5f), y);

        // Past its end: the top.
        Float2 end = new Float2(track.X + track.Width + 50.0f, y);
        slider.RequestFocus();
        _ = bed.D.InjectMouseDown(start, MouseButton.Left);
        _ = bed.D.InjectMouseMove(end);

        // The field follows the drag.
        CheckNear(field.Value, 1.0);
        _ = bed.D.InjectMouseUp(end, MouseButton.Left);
        Assert.Equal(4, bed.Host.Calls.Count);
        Assert.Equal("begin rough", bed.Host.Calls[0]);
        Assert.Equal("preview rough=0.5", bed.Host.Calls[1]);
        Assert.Equal("preview rough=1", bed.Host.Calls[2]);
        Assert.Equal("commit rough=1", bed.Host.Calls[3]);

        bed.Host.Clear();
        _ = bed.D.InjectMouseDown(start, MouseButton.Left);
        _ = bed.D.InjectKeyDown(EditorBed.K(KeyCode.Escape));
        _ = bed.D.InjectMouseUp(start, MouseButton.Left);
        Assert.Equal(3, bed.Host.Calls.Count);
        Assert.Equal("cancel rough", bed.Host.Last);

        // Back, both.
        CheckNear(slider.Value, 1.0);
        CheckNear(field.Value, 1.0);
    }

    [Fact]
    public void AnIntegerWritesWholeNumbersMixedShowsThePlaceholder()
    {
        EditorBed bed = new EditorBed();
        NumberPropertyEditor editor = bed.Editor<NumberPropertyEditor>(
            EditorBed.Info(PropertyKind.Integer),
            EditorBed.Value(new Variant(3L), true),
            "count");
        NumberField field = editor.Field;
        Assert.True(field.IsMixed);
        Assert.Empty(field.Text);
        Assert.Equal(Toolkit.MixedValueText(), field.Placeholder);
        field.RequestFocus();

        // A step from mixed sets them all.
        _ = bed.D.InjectKeyDown(EditorBed.K(KeyCode.Up));
        Assert.Equal(3, bed.Host.Calls.Count);
        Assert.Equal("preview count=4", bed.Host.Calls[1]);
        Assert.Equal("commit count=4", bed.Host.Calls[2]);
    }

    [Fact]
    public void TextCommitsOnReturnAndEscapePutsBackWhatItHad()
    {
        EditorBed bed = new EditorBed();
        StringPropertyEditor editor = bed.Editor<StringPropertyEditor>(
            EditorBed.Info(PropertyKind.String),
            EditorBed.Value(new Variant("Lamp")),
            "name");
        TextField field = editor.Field;
        Assert.Equal("Lamp", field.Text);
        field.RequestFocus();
        field.SelectAll();
        _ = bed.D.InjectText("Torch");
        _ = bed.D.InjectKeyDown(EditorBed.K(KeyCode.Escape));
        Assert.Equal("Lamp", field.Text);
        Assert.Empty(bed.Host.Calls);
        field.SelectAll();
        _ = bed.D.InjectText("Torch");
        _ = bed.D.InjectKeyDown(EditorBed.K(KeyCode.Return));
        Assert.Equal(2, bed.Host.Calls.Count);
        Assert.Equal("commit name=Torch", bed.Host.Calls[1]);

        editor.Bind(
            bed.Host,
            "name",
            EditorBed.Info(PropertyKind.String),
            EditorBed.Value(new Variant("Lamp"), true));
        Assert.Empty(field.Text);
        Assert.Equal(Toolkit.MixedValueText(), field.Placeholder);
    }

    [Fact]
    public void AnEnumPicksAmongItsChoicesMixedSelectsNone()
    {
        EditorBed bed = new EditorBed();
        PropertyInfo info = EditorBed.Info(PropertyKind.Enum);
        info.AddChoice("Point", 0);
        info.AddChoice("Spot", 2);
        info.AddChoice("Area", 5);
        EnumPropertyEditor editor = bed.Editor<EnumPropertyEditor>(
            info, EditorBed.Value(new Variant(2L)), "type");
        ComboBox combo = editor.ComboBox;
        Assert.Equal(3, combo.ItemCount);
        Assert.Equal(1, combo.SelectedIndex);

        // Showing is not editing.
        Assert.Empty(bed.Host.Calls);

        combo.SelectByUser(2);
        Assert.Equal(2, bed.Host.Calls.Count);
        Assert.Equal("commit type=5", bed.Host.Calls[1]);

        editor.Bind(bed.Host, "type", info, EditorBed.Value(new Variant(2L), true));
        Assert.Equal(-1, combo.SelectedIndex);
        Assert.Equal(Toolkit.MixedValueText(), combo.Placeholder);
        Assert.Equal(2, bed.Host.Calls.Count);
    }

    [Fact]
    public void FlagsNameWhatIsSetAndWriteOneFlagAloneADifferingFlagIsIndeterminate()
    {
        EditorBed bed = new EditorBed();
        PropertyInfo info = EditorBed.Info(PropertyKind.Flags);
        info.AddChoice("Cast", 1);
        info.AddChoice("Receive", 2);
        info.AddChoice("Static", 4);
        PropertyValue value = EditorBed.Value(new Variant(0b001L));
        FlagsPropertyEditor editor = bed.Editor<FlagsPropertyEditor>(info, value, "shadows");
        Assert.Equal("Cast", editor.Button.Text);
        value.MixedBits = 0b010;
        value.Mixed = true;
        editor.Bind(bed.Host, "shadows", info, value);
        Assert.Equal(Toolkit.MixedValueText(), editor.Button.Text);

        bed.Click(EditorBed.Centre(editor.Button));
        Assert.NotNull(editor.List);
        Assert.True(editor.GetFlagBox(0)!.Checked);
        Assert.True(editor.GetFlagBox(1)!.Indeterminate);
        Assert.False(editor.GetFlagBox(2)!.Checked);
        bed.Click(EditorBed.Centre(editor.GetFlagBox(2)!));
        Assert.Equal(2, bed.Host.Calls.Count);
        Assert.Equal("commit shadows=4&4", bed.Host.Calls[1]);

        // Open for the next.
        Assert.NotNull(editor.List);

        value.MixedBits = 0;
        value.Mixed = false;
        value.Value = new Variant(0L);
        editor.Bind(bed.Host, "shadows", info, value);
        Assert.Equal("None", editor.Button.Text);
    }

    [Fact]
    public void AColoursPickerPreviewsItsDragsAndCommitsOnceOnClosingOrCancelsOnEscape()
    {
        EditorBed bed = new EditorBed();
        PropertyInfo info = EditorBed.Info(PropertyKind.Color);
        ColorPropertyEditor editor = bed.Editor<ColorPropertyEditor>(
            info,
            EditorBed.Value(new Variant(new Color(1.0f, 0.0f, 0.0f, 1.0f))),
            "tint");
        Assert.Equal("#FF0000", editor.HexField.Text);
        Assert.Null(editor.Picker);
        bed.Click(EditorBed.Centre(editor.Swatch));
        ColorPicker? picker = editor.Picker;
        Assert.NotNull(picker);
        CheckNear(picker!.ColorValue.R, 1.0f);

        // Opening is not editing.
        Assert.Empty(bed.Host.Calls);

        // Two steps of the plane: begun, previewed twice; still open, nothing committed.
        ColorPickerArea plane = picker.Plane;
        Rect r = plane.ScreenBounds;
        _ = bed.D.InjectMouseDown(
            new Float2(r.X + (r.Width * 0.5f), r.Y + (r.Height * 0.5f)),
            MouseButton.Left);
        _ = bed.D.InjectMouseUp(
            new Float2(r.X + (r.Width * 0.5f), r.Y + (r.Height * 0.5f)),
            MouseButton.Left);
        Assert.Equal(3, bed.Host.Calls.Count);
        Assert.Equal("begin tint", bed.Host.Calls[0]);
        Assert.Equal("preview tint=", bed.Host.Calls[1][..13]);

        // Closed (a press elsewhere): committed once.
        _ = bed.D.ClosePopup(editor.Picker!.Parent!);
        Assert.Equal(4, bed.Host.Calls.Count);
        Assert.Equal("commit tint=", bed.Host.Last[..12]);

        // Escape gives the pick up.
        bed.Host.Clear();
        bed.Click(EditorBed.Centre(editor.Swatch));
        Assert.NotNull(editor.Picker);
        _ = bed.D.InjectMouseDown(new Float2(r.X + 5.0f, r.Y + 5.0f), MouseButton.Left);
        _ = bed.D.InjectMouseUp(new Float2(r.X + 5.0f, r.Y + 5.0f), MouseButton.Left);
        _ = bed.D.InjectKeyDown(EditorBed.K(KeyCode.Escape));
        Assert.Null(editor.Picker);
        Assert.Equal("cancel tint", bed.Host.Last);
    }

    [Fact]
    public void AColoursHexFieldCommitsWhatIsTypedMixedIsHatchedWithoutAlphaNoneShows()
    {
        EditorBed bed = new EditorBed();
        PropertyInfo info = EditorBed.Info(PropertyKind.Color);
        info.ShowsAlpha = false;
        ColorPropertyEditor editor = bed.Editor<ColorPropertyEditor>(
            info,
            EditorBed.Value(new Variant(new Color(0.0f, 0.0f, 1.0f, 0.5f))),
            "tint");

        // No alpha shown.
        Assert.Equal("#0000FF", editor.HexField.Text);
        TextField hex = editor.HexField;
        hex.RequestFocus();
        hex.SelectAll();
        _ = bed.D.InjectText("#00FF0080");
        _ = bed.D.InjectKeyDown(EditorBed.K(KeyCode.Return));
        Assert.Equal(2, bed.Host.Calls.Count);

        // Its alpha left out.
        Assert.Equal("commit tint=#00FF00FF", bed.Host.Calls[1]);

        editor.Bind(
            bed.Host, "tint", info, EditorBed.Value(new Variant(new Color()), true));
        Assert.True(editor.Swatch.IsMixed);
        Assert.Equal(Toolkit.MixedValueText(), editor.HexField.Placeholder);
    }

    [Fact]
    public void AColoursRowShowsThePickAsItGoesAndThePickersChannelFieldsHaveRoom()
    {
        EditorBed bed = new EditorBed();
        ColorPropertyEditor editor = bed.Editor<ColorPropertyEditor>(
            EditorBed.Info(PropertyKind.Color),
            EditorBed.Value(new Variant(new Color(1.0f, 0.0f, 0.0f, 1.0f))),
            "tint");
        bed.Click(EditorBed.Centre(editor.Swatch));
        ColorPicker? picker = editor.Picker;
        Assert.NotNull(picker);
        bed.Root.UpdateLayout();
        Rect r = picker!.Plane.ScreenBounds;

        // Near white.
        _ = bed.D.InjectMouseDown(new Float2(r.X + 2.0f, r.Y + 2.0f), MouseButton.Left);
        Assert.NotEqual("#FF0000", editor.HexField.Text);
        Assert.Equal(picker.HexField.Text, editor.HexField.Text);
        _ = bed.D.InjectMouseUp(new Float2(r.X + 2.0f, r.Y + 2.0f), MouseButton.Left);
        for (int i = 0; i < 4; i++)
        {
            // "255" beside its arrows.
            Assert.True(picker.GetChannelField(i)!.ScreenBounds.Width >= 44.0f);
        }
    }

    // Further cases: a list's row says its count and adds at its end; the kinds' names.
    [Fact]
    public void AListsRowSaysItsCountAndAddsAtItsEndAndTheKindsHaveNames()
    {
        EditorBed bed = new EditorBed();
        PropertyInfo info = EditorBed.Info(PropertyKind.List);
        info.ListOps = Toolkit.PropertyListAdd;
        info.MaxCount = 4;
        ListPropertyEditor editor = bed.Editor<ListPropertyEditor>(
            info, EditorBed.Value(new Variant(3L)), "tags");
        Assert.Equal("3 elements", editor.CountLabel.Text);
        Assert.True(editor.AddButton.Enabled);
        bed.Click(EditorBed.Centre(editor.AddButton));
        Assert.Equal("list tags 0 3", bed.Host.Last);
        editor.Bind(bed.Host, "tags", info, EditorBed.Value(new Variant(1L)));
        Assert.Equal("1 element", editor.CountLabel.Text);
        editor.Bind(bed.Host, "tags", info, EditorBed.Value(new Variant(4L)));

        // At its most.
        Assert.False(editor.AddButton.Enabled);
        Assert.Equal("colour", Toolkit.PropertyKindName(PropertyKind.Color));
        Assert.Equal("flags", Toolkit.PropertyKindName(PropertyKind.Flags));
    }
}
