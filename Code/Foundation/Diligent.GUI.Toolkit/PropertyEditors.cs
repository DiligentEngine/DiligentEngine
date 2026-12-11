using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// The property grid's first editors, each the core's control as a row's value, mixed when the
// objects differ:
//   - bool: a check box, mixed its indeterminate state;
//   - integer and float: a number field, scrubbed (the scrub previewed, committed on release,
//     cancelled by Escape), its range and step the property's (unbounded when it has no range; a
//     float's step 0.01 when it has none), and the wheel left to the grid;
//   - a number on a slider (hint "slider"): a slider over its range beside its number field, each
//     the same gesture (a drag previewed, committed on release, Escape putting it back);
//   - string: a one-line field, committed on Return or on leaving it; Escape puts back what it
//     had;
//   - enum: a combo box of its choices;
//   - flags: a button naming the flags set, opening a list of check boxes, a flag that differs
//     between the objects indeterminate; each one set or cleared alone;
//   - Float2, Float3 and Float4: a group hinted with Core's type name, a number field per child on
//     its one row, each labelled with its child's name and editing its child's path;
//   - colours: a swatch and a hex field; the swatch opens the core's picker as a popup, a drag
//     previewing on every object and the picker's closing committing once, Escape cancelling;
//   - an intensity in exposure stops (hint "stops"): a number field of log2 of the value;
//   - an HDR colour (hint "ColorHdr"): its `color` part's editor and its `intensity` part's stops
//     on one row, each its own gesture;
//   - lists: the count (mixed when the objects' differ) and an Add button, a menu of the types
//     when the list takes several; an element added at the end.
// Mixed, a field shows the placeholder "Mixed" and a button says so.

public static partial class Toolkit
{
    /// What a field or a button shows for values that differ.
    public static string MixedValueText() => "Mixed";
}

// An editor of one control filling it.
[GuiReflect]
public abstract partial class SingleControlEditor : PropertyEditor
{
    // A child it holds.
    private Node? m_control;

    public override void OnLayout() => m_control?.Arrange(ContentBounds);

    protected void Hold(Node control)
    {
        m_control = control;
        AddChild(control);
    }

    protected override void OnTextStyleChange()
    {
        if (m_control is UINode control)
        {
            ShareTextStyle(control);
        }
    }
}

[GuiReflect]
public partial class BoolPropertyEditor : SingleControlEditor
{
    private readonly CheckBox m_box;

    public BoolPropertyEditor()
    {
        AddClass("bool");
        m_box = new CheckBox();
        m_box.SetOnToggled(
            on => ApplyEdit(new PropertyWrite(new Variant(on))));
        Hold(m_box);
    }

    public CheckBox CheckBox => m_box;

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
        m_box.Checked = value.Value.AsBool;
        m_box.Indeterminate = value.Mixed;
        m_box.Enabled = !IsReadOnly;
    }
}

[GuiReflect]
public partial class NumberPropertyEditor : SingleControlEditor
{
    private readonly NumberField m_field;

    private bool m_integer;

    // A gesture under way (a scrub's previews).
    private bool m_begun;

    public NumberPropertyEditor()
    {
        AddClass("number");
        m_field = new NumberField
        {
            // The wheel scrolls the grid.
            StepsOnWheel = false,
            Placeholder = Toolkit.MixedValueText(),
        };

        m_field.SetOnValueChanging(value =>
        {
            Begin();
            PreviewEdit(new PropertyWrite(ValueOf(value)));
        });

        m_field.SetOnValueChanged(value =>
        {
            Begin();
            m_begun = false;
            CommitEdit(new PropertyWrite(ValueOf(value)));
        });

        m_field.SetOnValueCancelled(() =>
        {
            if (!m_begun)
            {
                return;
            }

            m_begun = false;
            CancelEdit();
        });

        Hold(m_field);
    }

    public override bool IsTyping => m_field.IsEditing;

    public NumberField Field => m_field;

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
        m_begun = false;
        m_integer = info.Kind == PropertyKind.Integer;
        m_field.IsInteger = m_integer;

        // Unbounded, it snaps to its step from zero and goes past the field's own range.
        m_field.Min = info.HasRange ? info.Min : 0.0;
        m_field.Max = info.HasRange ? info.Max : 100.0;
        m_field.AllowLesser = !info.HasRange;
        m_field.AllowGreater = !info.HasRange;
        m_field.Step = (info.Step > 0.0) ? info.Step : (m_integer ? 1.0 : 0.01);
        m_field.Value = value.Value.AsFloat;
        m_field.IsMixed = value.Mixed;
        m_field.Enabled = !IsReadOnly;
    }

    private Variant ValueOf(double value) =>
        m_integer
            ? new Variant((long)((value < 0.0) ? (value - 0.5) : (value + 0.5)))
            : new Variant(value);

    private void Begin()
    {
        if (m_begun)
        {
            return;
        }

        m_begun = true;
        BeginEdit();
    }
}

/// A number over its range: a slider beside its field. Either is one gesture: previewed as it
/// goes, committed on release (the field: on Return or leaving it), Escape putting it back.
[GuiReflect]
public partial class SliderPropertyEditor : PropertyEditor
{
    private readonly Slider m_slider;
    private readonly NumberField m_field;

    private bool m_integer;

    // A gesture under way (a drag's or a scrub's previews).
    private bool m_begun;

    public SliderPropertyEditor()
    {
        AddClass("slider-field");
        EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Row;
            s.AlignItems = Align.Center;
            s.ColumnGap = 8.0f;
        });

        m_slider = new Slider
        {
            // The wheel scrolls the grid.
            StepsOnWheel = false,
        };

        m_field = new NumberField
        {
            StepsOnWheel = false,
            Placeholder = Toolkit.MixedValueText(),
        };

        m_field.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(64.0f);
            s.Shrink = 0.0f;
        });

        m_slider.EditLayoutStyle(s =>
        {
            s.Grow = 1.0f;
            s.Basis = LayoutLength.Px(0.0f);
            s.MinWidth = LayoutLength.Px(0.0f);
        });

        m_slider.SetOnValueChanging(value =>
        {
            Begin();
            m_field.Value = value;
            PreviewEdit(new PropertyWrite(ValueOf(value)));
        });

        m_slider.SetOnValueChanged(Commit);
        m_slider.SetOnValueCancelled(() =>
        {
            // Back with it.
            m_field.Value = m_slider.Range.Value;
            Cancel();
        });

        AddChild(m_slider);
        m_field.SetOnValueChanging(value =>
        {
            Begin();
            m_slider.Value = value;
            PreviewEdit(new PropertyWrite(ValueOf(value)));
        });

        m_field.SetOnValueChanged(Commit);
        m_field.SetOnValueCancelled(() =>
        {
            // Back with it.
            m_slider.Value = m_field.Range.Value;
            Cancel();
        });

        AddChild(m_field);
    }

    public override bool IsTyping => m_field.IsEditing;

    public Slider Slider => m_slider;

    public NumberField Field => m_field;

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
        m_begun = false;
        m_integer = info.Kind == PropertyKind.Integer;

        // A slider needs both ends: without a range it runs 0 to 1.
        double lo = info.HasRange ? info.Min : 0.0;
        double hi = info.HasRange ? info.Max : 1.0;
        double step = (info.Step > 0.0) ? info.Step : (m_integer ? 1.0 : 0.01);
        m_slider.Min = lo;
        m_slider.Max = hi;
        m_slider.Step = step;
        m_field.IsInteger = m_integer;
        m_field.Min = lo;
        m_field.Max = hi;
        m_field.AllowLesser = false;
        m_field.AllowGreater = false;
        m_field.Step = step;
        m_slider.Value = value.Value.AsFloat;
        m_field.Value = value.Value.AsFloat;
        m_field.IsMixed = value.Mixed;
        m_slider.Enabled = !IsReadOnly;
        m_field.Enabled = !IsReadOnly;
    }

    protected override void OnTextStyleChange() => ShareTextStyle(m_field);

    private Variant ValueOf(double value) =>
        m_integer
            ? new Variant((long)((value < 0.0) ? (value - 0.5) : (value + 0.5)))
            : new Variant(value);

    private void Begin()
    {
        if (m_begun)
        {
            return;
        }

        m_begun = true;
        BeginEdit();
    }

    private void Commit(double value)
    {
        Begin();
        m_begun = false;
        m_slider.Value = value;
        m_field.Value = value;
        CommitEdit(new PropertyWrite(ValueOf(value)));
    }

    private void Cancel()
    {
        if (!m_begun)
        {
            return;
        }

        m_begun = false;
        CancelEdit();
    }
}

[GuiReflect]
public partial class StringPropertyEditor : SingleControlEditor
{
    private readonly TextField m_field;

    private string m_shown = string.Empty;

    public StringPropertyEditor()
    {
        AddClass("string");
        m_field = new TextField
        {
            Placeholder = Toolkit.MixedValueText(),
        };

        m_field.SetOnTextChanged(
            text => ApplyEdit(new PropertyWrite(new Variant(new string(text)))));
        Hold(m_field);
    }

    public override bool IsTyping => m_field.IsFocused;

    public TextField Field => m_field;

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
        m_shown = value.Mixed ? string.Empty : value.Value.AsString;
        m_field.Placeholder = value.Mixed ? Toolkit.MixedValueText() : string.Empty;
        m_field.Text = m_shown;
        m_field.IsReadOnly = IsReadOnly;
    }

    // Escape puts back what it had (the field then has nothing new to commit).
    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (((KeyCode)e.KeyCode == KeyCode.Escape) && (e.Modifiers == 0)
            && !string.Equals(m_field.Text, m_shown, StringComparison.Ordinal))
        {
            m_field.Text = m_shown;
            e.Handled = true;
        }
    }
}

[GuiReflect]
public partial class EnumPropertyEditor : SingleControlEditor
{
    private readonly ComboBox m_combo;
    private readonly List<PropertyChoice> m_choices = [];

    // Showing a value, not the user picking one.
    private bool m_binding;

    public EnumPropertyEditor()
    {
        AddClass("enum");
        m_combo = new ComboBox
        {
            Placeholder = Toolkit.MixedValueText(),
        };

        m_combo.SetOnSelectionChanged(index =>
        {
            if (m_binding || (index < 0) || (index >= m_choices.Count))
            {
                return;
            }

            ApplyEdit(new PropertyWrite(new Variant(m_choices[index].Value)));
        });

        Hold(m_combo);
    }

    public ComboBox ComboBox => m_combo;

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
        m_binding = true;
        if (!SameChoices(info.Choices))
        {
            m_choices.Clear();
            foreach (PropertyChoice choice in info.Choices)
            {
                PropertyChoice copy = new PropertyChoice();
                copy.Set(choice);
                m_choices.Add(copy);
            }

            m_combo.ItemsText = string.Empty;
            foreach (PropertyChoice choice in m_choices)
            {
                m_combo.AddItem(choice.Name);
            }
        }

        int selected = -1;
        if (!value.Mixed)
        {
            for (int i = 0; i < m_choices.Count; i++)
            {
                if (m_choices[i].Value == value.Value.AsInt)
                {
                    selected = i;
                }
            }
        }

        m_combo.SelectedIndex = selected;
        m_combo.Enabled = !IsReadOnly;
        m_binding = false;
    }

    private bool SameChoices(List<PropertyChoice> choices)
    {
        if (choices.Count != m_choices.Count)
        {
            return false;
        }

        for (int i = 0; i < choices.Count; i++)
        {
            if ((choices[i].Value != m_choices[i].Value)
                || !string.Equals(choices[i].Name, m_choices[i].Name, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}

/// The list a flags editor opens: a check box per flag.
[GuiReflect]
public partial class PropertyFlagsList : UIWidget
{
    public PropertyFlagsList()
    {
        Tag = "propertyflagslist";
        Padding = new Thickness(6.0f, 4.0f, 6.0f, 4.0f);
        EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Column;
            s.RowGap = 2.0f;
        });
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if (!BoxFills)
        {
            ctx.VG.FillRect(
                localBounds.ToRectangle(), new Color(0.18f, 0.20f, 0.25f, 1.0f));
        }

        base.OnDraw(ctx, localBounds);
    }
}

[GuiReflect]
public partial class FlagsPropertyEditor : SingleControlEditor
{
    private readonly Button m_button;
    private readonly PropertyFlagsList m_list;
    private readonly List<CheckBox> m_boxes = [];
    private readonly List<PropertyChoice> m_choices = [];

    private ulong m_bits;
    private ulong m_mixedBits;

    public FlagsPropertyEditor()
    {
        AddClass("flags");

        // The sheet's `propertyeditor.flags button` draws it as a field.
        m_button = new Button();
        m_button.SetOnClick(OpenList);
        Hold(m_button);
        m_list = new PropertyFlagsList();
    }

    public Button Button => m_button;

    /// The list, while it is open.
    public PropertyFlagsList? List
    {
        get
        {
            EventDispatcher? dispatcher = m_list.EventDispatcher;
            return ((dispatcher != null) && dispatcher.IsPopupOpen(m_list)) ? m_list : null;
        }
    }

    /// The list's check box for choice `index`, while it is open.
    public CheckBox? GetFlagBox(int index) =>
        ((List != null) && (index >= 0) && (index < m_boxes.Count)) ? m_boxes[index] : null;

    public void OpenList()
    {
        EventDispatcher? dispatcher = EventDispatcher;
        if ((dispatcher == null) || (m_choices.Count == 0) || IsReadOnly)
        {
            return;
        }

        ShareTextStyle(m_list, false);
        ShowBoxes();
        PopupOptions options = new PopupOptions
        {
            Anchor = m_button,
            TakesFocus = true,
            FitContent = true,
        };

        PopupPlacement placement = options.Placement;
        placement.Side = PopupSide.Below;
        placement.Align = PopupAlign.Start;
        placement.Gap = 0.0f;
        placement.Shrink = true;
        options.Placement = placement;
        dispatcher.OpenPopup(this, m_list, options);
    }

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
        m_choices.Clear();
        foreach (PropertyChoice choice in info.Choices)
        {
            PropertyChoice copy = new PropertyChoice();
            copy.Set(choice);
            m_choices.Add(copy);
        }

        m_bits = (ulong)value.Value.AsInt;
        m_mixedBits = value.MixedBits;
        m_button.Text = Summary();
        m_button.Enabled = !IsReadOnly;
        if (List != null)
        {
            ShowBoxes();
        }
    }

    // The flags set (those that differ said to), "None" when none is.
    private string Summary()
    {
        if (m_mixedBits != 0)
        {
            return Toolkit.MixedValueText();
        }

        StringBuilder text = new StringBuilder();
        foreach (PropertyChoice choice in m_choices)
        {
            if ((choice.Value != 0)
                && ((m_bits & (ulong)choice.Value) == (ulong)choice.Value))
            {
                if (text.Length != 0)
                {
                    _ = text.Append(", ");
                }

                _ = text.Append(choice.Name);
            }
        }

        return (text.Length == 0) ? "None" : text.ToString();
    }

    // A check box per flag, made as the choices need them, each showing its bit.
    private void ShowBoxes()
    {
        while (m_boxes.Count < m_choices.Count)
        {
            CheckBox box = new CheckBox();
            int index = m_boxes.Count;
            box.SetOnToggled(on => SetFlag(index, on));
            m_list.AddChild(box);
            m_boxes.Add(box);
        }

        for (int i = 0; i < m_boxes.Count; i++)
        {
            CheckBox box = m_boxes[i];
            box.Displayed = i < m_choices.Count;
            if (i >= m_choices.Count)
            {
                continue;
            }

            ulong bit = (ulong)m_choices[i].Value;
            box.Text = m_choices[i].Name;
            box.Checked = ((m_bits & bit) == bit) && (bit != 0);
            box.Indeterminate = (m_mixedBits & bit) != 0;
        }
    }

    private void SetFlag(int index, bool set)
    {
        if (index >= m_choices.Count)
        {
            return;
        }

        ulong bit = (ulong)m_choices[index].Value;
        ApplyEdit(new PropertyWrite(new Variant((long)(set ? bit : 0)), bit));
    }
}

/// A group's number children side by side on its row (Float2, Float3, Float4): each a number
/// editor of its own path after its name.
[GuiReflect]
public partial class FloatsPropertyEditor : PropertyEditor
{
    private readonly List<Label> m_labels = [];
    private readonly List<NumberPropertyEditor> m_fields = [];

    private int m_shown;

    public FloatsPropertyEditor()
    {
        AddClass("floats");
        EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Row;
            s.AlignItems = Align.Stretch;
            s.ColumnGap = 6.0f;
        });
    }

    public override bool IsTyping
    {
        get
        {
            for (int i = 0; (i < m_shown) && (i < m_fields.Count); i++)
            {
                if (m_fields[i].IsTyping)
                {
                    return true;
                }
            }

            return false;
        }
    }

    public int PartCount => m_shown;

    public NumberPropertyEditor? GetPart(int index) =>
        ((index >= 0) && (index < m_shown)) ? m_fields[index] : null;

    public Label? GetPartLabel(int index) =>
        ((index >= 0) && (index < m_shown)) ? m_labels[index] : null;

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
        IPropertyEditHost? host = Host;
        m_shown = 0;
        List<PropertyInfo> parts = [];
        host?.GetChildProperties(Path, parts);
        foreach (PropertyInfo part in parts)
        {
            if (!part.Visible
                || ((part.Kind != PropertyKind.Float) && (part.Kind != PropertyKind.Integer)))
            {
                continue;
            }

            if (m_shown == m_fields.Count)
            {
                AddPart();
            }

            string path = Toolkit.JoinPropertyPath(Path, part.Name);
            part.ReadOnly = part.ReadOnly || IsReadOnly;
            m_labels[m_shown].Text = part.ShownName;
            m_fields[m_shown].Bind(host!, path, part, host!.ReadPropertyValue(path, part.Kind));
            m_shown++;
        }

        for (int i = 0; i < m_fields.Count; i++)
        {
            m_labels[i].Displayed = i < m_shown;
            m_fields[i].Displayed = i < m_shown;
        }
    }

    protected override void OnTextStyleChange()
    {
        for (int i = 0; i < m_fields.Count; i++)
        {
            ShareTextStyle(m_labels[i]);
            ShareTextStyle(m_fields[i]);
        }
    }

    private void AddPart()
    {
        Label label = new Label();
        label.AddClass("component");
        label.SetTextAlignment(TextHAlign.Start, TextVAlign.Middle);
        label.HitTestVisible = false;
        label.EditLayoutStyle(s => s.Shrink = 0.0f);
        NumberPropertyEditor field = new NumberPropertyEditor();
        field.EditLayoutStyle(s =>
        {
            s.Grow = 1.0f;
            s.Shrink = 1.0f;
            s.Basis = LayoutLength.Px(0.0f);
            s.MinWidth = LayoutLength.Px(0.0f);
        });

        ShareTextStyle(label);
        ShareTextStyle(field);
        AddChild(label);
        AddChild(field);
        m_labels.Add(label);
        m_fields.Add(field);
    }
}

/// The popup a colour editor opens: the core's picker on a panel.
[GuiReflect]
public partial class PropertyColorPopup : UIWidget
{
    private readonly ColorPicker m_picker;

    public PropertyColorPopup()
    {
        Tag = "propertycolorpopup";
        Padding = new Thickness(8.0f, 8.0f, 8.0f, 8.0f);
        EditLayoutStyle(s => s.Width = LayoutLength.Px(300.0f));
        m_picker = new ColorPicker();
        AddChild(m_picker);
    }

    public ColorPicker Picker => m_picker;

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if (!BoxFills)
        {
            ctx.VG.FillRect(
                localBounds.ToRectangle(), new Color(0.18f, 0.20f, 0.25f, 1.0f));
        }

        base.OnDraw(ctx, localBounds);
    }
}

[GuiReflect]
public partial class ColorPropertyEditor : PropertyEditor
{
    private readonly ColorSwatch m_swatch;
    private readonly TextField m_hex;
    private readonly PropertyColorPopup m_popup;

    private Color m_color;
    private Color m_picked;
    private bool m_showsAlpha = true;

    // A gesture under way in the open picker.
    private bool m_picking;

    public ColorPropertyEditor()
    {
        AddClass("color");
        EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Row;
            s.AlignItems = Align.Stretch;
            s.ColumnGap = 6.0f;
        });

        m_swatch = new ColorSwatch();
        m_swatch.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(40.0f);
            s.Shrink = 0.0f;
        });

        m_swatch.SetOnClick(OpenPicker);
        AddChild(m_swatch);
        m_hex = new TextField();
        m_hex.EditLayoutStyle(s =>
        {
            s.Grow = 1.0f;
            s.Basis = LayoutLength.Px(0.0f);
            s.MinWidth = LayoutLength.Px(0.0f);
        });

        m_hex.SetOnTextChanged(TypedHex);
        AddChild(m_hex);
        m_popup = new PropertyColorPopup();
        m_popup.Picker.SetOnColorChanging(Picked);
        m_popup.Picker.SetOnColorChanged(Picked);
    }

    public override bool IsTyping => m_hex.IsFocused;

    public ColorSwatch Swatch => m_swatch;

    public TextField HexField => m_hex;

    /// The picker, while it is open.
    public ColorPicker? Picker
    {
        get
        {
            EventDispatcher? dispatcher = m_popup.EventDispatcher;
            return ((dispatcher != null) && dispatcher.IsPopupOpen(m_popup))
                ? m_popup.Picker
                : null;
        }
    }

    /// Opens the picker on the colour shown; its drags preview, its closing commits.
    public void OpenPicker()
    {
        EventDispatcher? dispatcher = EventDispatcher;
        if ((dispatcher == null) || IsReadOnly || (Picker != null))
        {
            return;
        }

        ShareTextStyle(m_popup, false);
        m_popup.Picker.ShowsAlpha = m_showsAlpha;
        m_popup.Picker.ColorValue = m_color;

        // Beside the new one, a click putting it back.
        m_popup.Picker.SetOriginal(m_color);
        m_picking = false;
        m_picked = m_color;
        PopupOptions options = new PopupOptions
        {
            Anchor = m_swatch,
            TakesFocus = true,
            FitContent = true,
            OnClosed = reason => Closed(reason == PopupCloseReason.Escape),
        };

        PopupPlacement placement = options.Placement;
        placement.Side = PopupSide.Below;
        placement.Align = PopupAlign.Start;
        placement.Gap = 2.0f;
        placement.Shrink = true;
        options.Placement = placement;
        dispatcher.OpenPopup(this, m_popup, options);
    }

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
        m_showsAlpha = info.ShowsAlpha;
        m_color = (value.Value.Kind == VariantType.Color) ? value.Value.AsColor : new Color();
        if (!m_showsAlpha)
        {
            m_color.A = 1.0f;
        }

        m_swatch.ColorValue = m_color;
        m_swatch.IsMixed = value.Mixed;
        m_swatch.ShowsAlpha = m_showsAlpha;
        m_swatch.Enabled = !IsReadOnly;
        m_hex.Placeholder = value.Mixed ? Toolkit.MixedValueText() : string.Empty;
        m_hex.Text = value.Mixed ? string.Empty : HexOf(m_color);
        m_hex.IsReadOnly = IsReadOnly;
    }

    protected override void OnTextStyleChange()
    {
        ShareTextStyle(m_swatch);
        ShareTextStyle(m_hex);
    }

    private string HexOf(Color color)
    {
        StringBuilder text = new StringBuilder();
        ColorHsvs.FormatHexColor(color, m_showsAlpha, text);
        return text.ToString();
    }

    // A step of the picker: the gesture begun on the first, each previewed.
    private void Picked(Color picked)
    {
        Color color = picked;
        if (!m_showsAlpha)
        {
            color.A = 1.0f;
        }

        if (!m_picking)
        {
            m_picking = true;
            BeginEdit();
        }

        m_picked = color;
        m_swatch.ColorValue = color;
        m_swatch.IsMixed = false;
        m_hex.Placeholder = string.Empty;

        // The row shows the pick as it goes.
        m_hex.Text = HexOf(color);
        PreviewEdit(new PropertyWrite(new Variant(color)));
    }

    // The picker closed: what it picked committed once, or given up with Escape.
    private void Closed(bool escaped)
    {
        if (!m_picking)
        {
            return;
        }

        m_picking = false;
        if (escaped)
        {
            CancelEdit();
        }
        else
        {
            CommitEdit(new PropertyWrite(new Variant(m_picked)));
        }
    }

    private void TypedHex(ReadOnlySpan<char> text)
    {
        Color? parsed = CSSValues.ParseColor(ParseUtil.Trim(text));
        if (!parsed.HasValue)
        {
            // Not a colour: what it was.
            m_hex.Text = HexOf(m_color);
            return;
        }

        Color color = parsed.Value;
        if (!m_showsAlpha)
        {
            color.A = 1.0f;
        }

        ApplyEdit(new PropertyWrite(new Variant(color)));
    }
}

/// An intensity shown in exposure stops: log2 of its value (0 stops: x1), 2^stops written.
[GuiReflect]
public partial class StopsPropertyEditor : SingleControlEditor
{
    private readonly NumberField m_field;

    private bool m_begun;

    public StopsPropertyEditor()
    {
        AddClass("stops");
        m_field = new NumberField
        {
            StepsOnWheel = false,
            Placeholder = Toolkit.MixedValueText(),
            Suffix = " EV",
            Min = -16.0,
            Max = 16.0,
            Step = 0.1,
        };

        m_field.SetOnValueChanging(stops =>
        {
            Begin();
            PreviewEdit(new PropertyWrite(new Variant(LinearOf(stops))));
        });

        m_field.SetOnValueChanged(stops =>
        {
            Begin();
            m_begun = false;
            CommitEdit(new PropertyWrite(new Variant(LinearOf(stops))));
        });

        m_field.SetOnValueCancelled(() =>
        {
            if (!m_begun)
            {
                return;
            }

            m_begun = false;
            CancelEdit();
        });

        Hold(m_field);
    }

    public override bool IsTyping => m_field.IsEditing;

    public NumberField Field => m_field;

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
        m_begun = false;
        double linear = value.Value.AsFloat;
        m_field.Value = (linear > 0.0)
            ? (double)(CoreMath.Log((float)linear) / CoreMath.Log(2.0f))
            : -16.0;
        m_field.IsMixed = value.Mixed;
        m_field.Enabled = !IsReadOnly;
    }

    private static double LinearOf(double stops) => (double)CoreMath.Pow(2.0f, (float)stops);

    private void Begin()
    {
        if (m_begun)
        {
            return;
        }

        m_begun = true;
        BeginEdit();
    }
}

/// An HDR colour on one row: its `color` part's swatch and hex, its `intensity` part's stops.
[GuiReflect]
public partial class HdrColorPropertyEditor : PropertyEditor
{
    private readonly ColorPropertyEditor m_color;
    private readonly StopsPropertyEditor m_stops;

    public HdrColorPropertyEditor()
    {
        AddClass("colorhdr");
        EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Row;
            s.AlignItems = Align.Stretch;
            s.ColumnGap = 6.0f;
        });

        m_color = new ColorPropertyEditor();
        m_color.EditLayoutStyle(s =>
        {
            s.Grow = 3.0f;
            s.Basis = LayoutLength.Px(0.0f);
            s.MinWidth = LayoutLength.Px(0.0f);
        });

        AddChild(m_color);
        m_stops = new StopsPropertyEditor();
        m_stops.EditLayoutStyle(s =>
        {
            s.Grow = 2.0f;
            s.Basis = LayoutLength.Px(0.0f);
            s.MinWidth = LayoutLength.Px(0.0f);
        });

        AddChild(m_stops);
    }

    public override bool IsTyping => m_color.IsTyping || m_stops.IsTyping;

    public ColorPropertyEditor ColorPart => m_color;

    public StopsPropertyEditor IntensityPart => m_stops;

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
        IPropertyEditHost? host = Host;
        if (host == null)
        {
            return;
        }

        List<PropertyInfo> parts = [];
        host.GetChildProperties(Path, parts);
        foreach (PropertyInfo part in parts)
        {
            string path = Toolkit.JoinPropertyPath(Path, part.Name);
            part.ReadOnly = part.ReadOnly || IsReadOnly;
            if (part.Kind == PropertyKind.Color)
            {
                m_color.Bind(host, path, part, host.ReadPropertyValue(path, part.Kind));
            }
            else if (part.Kind == PropertyKind.Float)
            {
                m_stops.Bind(host, path, part, host.ReadPropertyValue(path, part.Kind));
            }
        }
    }

    protected override void OnTextStyleChange()
    {
        ShareTextStyle(m_color);
        ShareTextStyle(m_stops);
    }
}

/// A list's row: how many elements, and Add.
[GuiReflect]
public partial class ListPropertyEditor : PropertyEditor
{
    private readonly Label m_count;
    private readonly Button m_add;
    private readonly List<string> m_types = [];

    private Menu? m_menu;
    private int m_size;

    public ListPropertyEditor()
    {
        AddClass("list");
        EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Row;
            s.AlignItems = Align.Center;
            s.ColumnGap = 8.0f;
        });

        m_count = new Label();
        m_count.AddClass("count");
        m_count.HitTestVisible = false;
        m_count.EditLayoutStyle(s => s.Grow = 1.0f);
        AddChild(m_count);
        m_add = new Button();
        m_add.AddClass("add");
        m_add.Text = "Add";
        m_add.SetOnClick(Add);
        AddChild(m_add);
    }

    public Label CountLabel => m_count;

    public Button AddButton => m_add;

    /// The menu of the types an add chooses from, while it is open.
    public Menu? TypeMenu => ((m_menu != null) && m_menu.IsOpen) ? m_menu : null;

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
        m_size = (int)((value.Value.AsInt < 0) ? 0 : value.Value.AsInt);
        m_types.Clear();
        m_types.AddRange(info.ElementTypes);
        if (value.Mixed)
        {
            m_count.Text = Toolkit.MixedValueText();
        }
        else if (m_size == 1)
        {
            m_count.Text = "1 element";
        }
        else
        {
            m_count.Text = string.Create(CultureInfo.InvariantCulture, $"{m_size} elements");
        }

        bool full = (info.MaxCount != 0) && !value.Mixed && (m_size >= (int)info.MaxCount);
        m_add.Displayed = (info.ListOps & Toolkit.PropertyListAdd) != 0;
        m_add.Enabled = !IsReadOnly && !full;
    }

    protected override void OnTextStyleChange()
    {
        ShareTextStyle(m_count);
        ShareTextStyle(m_add);
    }

    // At the end; of a type picked from a menu when the list takes several.
    private void Add()
    {
        if (m_types.Count <= 1)
        {
            Insert((m_types.Count == 0) ? string.Empty : m_types[0]);
            return;
        }

        m_menu = new Menu();
        ShareTextStyle(m_menu, false);
        m_menu.SetAutoWidth(true);
        foreach (string type in m_types)
        {
            string picked = type;
            _ = m_menu.AddItem(type, () => Insert(picked));
        }

        Rect below = m_add.ScreenBounds;
        Node? top = RootNode;
        if (top != null)
        {
            m_menu.Open(
                this,
                top.ConvertToNodeSpace(new Float2(below.X, below.Y + below.Height)));
        }
    }

    private void Insert(string type)
    {
        ListEdit edit = new ListEdit
        {
            Kind = ListEdit.ListOp.Insert,
            Index = m_size,
            ElementType = type,
        };

        _ = EditList(edit);
    }
}
