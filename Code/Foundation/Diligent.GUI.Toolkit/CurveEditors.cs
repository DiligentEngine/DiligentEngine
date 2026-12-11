using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.VG;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// The property grid's curve and gradient editors, and the default editors registered with a grid
// (they are the last of them, so the registration lives here). A curve or a gradient is one value
// (PropertyKind.Curve, .Gradient; a Variant of Core's keys or a ColorGradient), mixed when the
// objects' differ:
//   - a row shows a preview (the curve drawn, the gradient's bar), hatched when mixed;
//   - a click on it opens the full view as a popup (a ruler and a curve view, or a gradient view),
//     every edit in it previewed on each object; closing it commits once (one undo entry, as a
//     colour's picker does), Escape gives the whole of it up.
// Which runtime types are curves or gradients is the source's to say; these editors know only the
// values.

/// A popup's panel holding an editor's full view.
[GuiReflect]
public partial class PropertyViewPopup : UIWidget
{
    public PropertyViewPopup()
    {
        Tag = "propertyviewpopup";
        Padding = new Thickness(8.0f, 8.0f, 8.0f, 8.0f);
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

/// What CurveEditors keeps out of the public surface.
internal static class CurveEditorsDetail
{
    // Diagonal lines over `box`: a row's mixed state, as a mixed swatch shows it.
    public static void DrawHatched(DrawContext ctx, Rect box, Color line)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        ctx.VG.FillRect(box.ToRectangle(), new Color(0.3f, 0.32f, 0.36f, 1.0f));
        ctx.PushClip(box);
        PathBuilder lines = new PathBuilder();
        for (float x = -box.Height; x < box.Width; x += 6.0f)
        {
            lines.MoveTo(box.X + x, box.Bottom);
            lines.LineTo(box.X + x + box.Height, box.Y);
        }

        ctx.VG.StrokePath(lines.ToPath(), line, new StrokeStyle(1.0f));
        ctx.PopClip();
    }
}

/// A row's picture of a curve or a gradient; a click on it reports.
[GuiReflect]
public partial class PropertyValuePreview : UIWidget
{
    // Its own copy.
    private Variant m_value;
    private bool m_mixed;
    private float m_low;
    private float m_high;
    private System.Action? m_onClick;

    public PropertyValuePreview()
    {
        Tag = "propertypreview";
        TabFocusable = true;
    }

    /// What it shows (its own copy).
    public Variant Value => m_value;

    public bool IsMixed => m_mixed;

    /// The parts it draws: a sheet reaches only the parts named here.
    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("curve");
    }

    /// Shows `value` (it keeps its own copy: the caller keeps its).
    public void SetValue(Variant value, bool mixed)
    {
        m_value = value.Copy();
        m_mixed = mixed;
        Invalidate();
    }

    /// A curve's values from the bottom to the top (low == high: its keys' own).
    public void SetValueRange(float low, float high)
    {
        m_low = low;
        m_high = high;
        Invalidate();
    }

    public void SetOnClick(System.Action? callback) => m_onClick = callback;

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);
        Rect box = ContentBounds;
        if ((box.Width <= 0.0f) || (box.Height <= 0.0f))
        {
            return;
        }

        if (m_mixed)
        {
            CurveEditorsDetail.DrawHatched(ctx, box, TextColor);
            return;
        }

        if (m_value.Kind == VariantType.Gradient)
        {
            ColorGradient gradient = m_value.AsGradient;
            ColorPickerDetail.DrawChecker(ctx, box);
            for (float x = 0.0f; x < box.Width; x += 2.0f)
            {
                ctx.VG.FillRect(
                    new Rectangle(
                        box.X + x,
                        box.Y,
                        CoreMath.Min(2.0f, box.Width - x),
                        box.Height),
                    gradient.Evaluate((x + 1.0f) / box.Width));
            }

            return;
        }

        ReadOnlySpan<CurveKey> keys = m_value.AsCurve;
        if (keys.IsEmpty)
        {
            return;
        }

        // Across the keys' times (from 0), up the range or the values the curve reaches, found at
        // the points it is drawn through (a steep tangent's overshoot included); held in its box.
        float end = CoreMath.Max(keys[^1].Time, 1e-3f);
        float low = m_low;
        float high = m_high;
        if (high <= low)
        {
            low = keys[0].Value;
            high = keys[0].Value;
            for (float x = 0.0f; x <= box.Width; x += 2.0f)
            {
                float v = CoreMath.EvaluateCurve(keys, end * x / box.Width);
                low = CoreMath.Min(low, v);
                high = CoreMath.Max(high, v);
            }

            if ((high - low) < 1e-4f)
            {
                low -= 0.5f;
                high += 0.5f;
            }
        }

        ctx.PushClip(box);
        const float inset = 2.0f;
        PathBuilder line = new PathBuilder();
        for (float x = 0.0f; x <= box.Width; x += 2.0f)
        {
            float v = CoreMath.EvaluateCurve(keys, end * x / box.Width);
            float y = box.Bottom - inset
                - ((v - low) / (high - low) * (box.Height - (2.0f * inset)));
            if (x == 0.0f)
            {
                line.MoveTo(box.X + x, y);
            }
            else
            {
                line.LineTo(box.X + x, y);
            }
        }

        PartStyle part = GetPartStyle("curve");
        Color stroke = part.HasBackground
            ? part.Box.BackgroundColor
            : new Color(0.31f, 0.61f, 1.0f, 1.0f);
        stroke.A *= part.Opacity;
        ctx.VG.StrokePath(line.ToPath(), stroke, new StrokeStyle(1.5f));
        ctx.PopClip();
    }

    protected override void OnMouseClick(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        e.Handled = true;
        if ((m_onClick != null) && IsTreeEnabled)
        {
            m_onClick();
        }
    }

    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        KeyCode key = (KeyCode)e.KeyCode;
        if ((e.Target == this) && (e.Modifiers == 0)
            && ((key == KeyCode.Return) || (key == KeyCode.Space)) && (m_onClick != null)
            && IsTreeEnabled)
        {
            e.Handled = true;
            m_onClick();
        }
    }
}

/// A curve's editor: its preview on the row, a ruler and a curve view in a popup.
[GuiReflect]
public partial class CurvePropertyEditor : PropertyEditor, ICurveSourceClient
{
    public const float ViewWidth = 420.0f;
    public const float ViewHeight = 220.0f;

    private readonly PropertyValuePreview m_preview;
    private readonly PropertyViewPopup m_popup;
    private readonly TimeAxis m_axis;
    private readonly TimeRuler m_ruler;
    private readonly CurveView m_view;

    // The popup's own: the curve as it is edited.
    private readonly CurveSet m_curves = new();
    private readonly PropertyInfo m_info = new();

    // The value bound.
    private readonly List<CurveKey> m_keys = [];

    // What the edit last previewed.
    private readonly List<CurveKey> m_previewed = [];

    private bool m_loading;

    // The edit begun, its popup open.
    private bool m_editing;

    public CurvePropertyEditor()
    {
        AddClass("curve");
        m_preview = new PropertyValuePreview();
        m_preview.EditLayoutStyle(s => s.Grow = 1.0f);
        m_preview.SetOnClick(OpenView);
        AddChild(m_preview);

        m_axis = new TimeAxis();
        m_popup = new PropertyViewPopup();
        m_ruler = new TimeRuler();
        m_ruler.EditLayoutStyle(s => s.Width = LayoutLength.Px(ViewWidth));
        m_ruler.TimeAxis = m_axis;
        m_popup.AddChild(m_ruler);
        m_view = new CurveView();
        m_view.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(ViewWidth);
            s.Height = LayoutLength.Px(ViewHeight);
        });

        m_view.TimeAxis = m_axis;
        _ = m_curves.AddCurve(new CurveInfo());
        m_view.Source = m_curves;
        m_curves.AddClient(this);
        m_popup.AddChild(m_view);
    }

    public PropertyValuePreview Preview => m_preview;

    public CurveView View => m_view;

    public TimeAxis TimeAxis => m_axis;

    /// Whether the popup is open.
    public bool IsViewOpen
    {
        get
        {
            EventDispatcher? dispatcher = m_popup.EventDispatcher;
            return (dispatcher != null) && dispatcher.IsPopupOpen(m_popup);
        }
    }

    /// Opens the view on the curve shown; its edits preview, its closing commits.
    public void OpenView()
    {
        EventDispatcher? dispatcher = EventDispatcher;
        if ((dispatcher == null) || IsReadOnly || IsViewOpen)
        {
            return;
        }

        ShareTextStyle(m_popup, false);
        m_loading = true;
        m_curves.SetKeys(0, CollectionsMarshal.AsSpan(m_keys));
        m_loading = false;
        m_editing = false;
        m_view.SetSelection(default);

        // Its time across the view (at least a second, a particle curve's 0 to 1), its values up
        // the range or what the curve reaches.
        float end = (m_keys.Count == 0)
            ? 1.0f
            : CoreMath.Max(1.0f, m_keys[^1].Time);
        m_axis.Duration = end;
        m_axis.Scroll = 0.0f;
        m_axis.PixelsPerSecond = ViewWidth / end;
        float low = m_info.HasRange ? (float)m_info.Min : 0.0f;
        float high = m_info.HasRange ? (float)m_info.Max : 1.0f;
        foreach (CurveKey key in m_keys)
        {
            low = CoreMath.Min(low, key.Value);
            high = CoreMath.Max(high, key.Value);
        }

        float margin = ((high - low) * 0.1f) + 1e-3f;
        m_view.SetValueRange(low - margin, high + margin);
        PopupOptions options = new PopupOptions
        {
            Anchor = m_preview,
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

    // The view's edits (each a gesture of the popup's own set): previewed on the objects, the edit
    // begun at the first.
    public void OnCurvesChanged()
    {
        if (m_loading)
        {
            return;
        }

        ReadOnlySpan<CurveKey> keys = m_curves.GetKeys(0);
        if (!m_editing)
        {
            if (CurveSet.Same(keys, CollectionsMarshal.AsSpan(m_keys)))
            {
                return;
            }

            m_editing = true;
            BeginEdit();
        }
        else if (CurveSet.Same(keys, CollectionsMarshal.AsSpan(m_previewed)))
        {
            // Told again (a commit after its preview): nothing new.
            return;
        }

        m_previewed.Clear();
        foreach (CurveKey key in keys)
        {
            m_previewed.Add(key);
        }

        m_preview.SetValue(Variant.FromCurve(keys.ToArray()), false);
        PreviewEdit(new PropertyWrite(Variant.FromCurve(keys.ToArray())));
    }

    protected override void OnBind(PropertyInfo info, PropertyValue value)
    {
        ArgumentNullException.ThrowIfNull(info);

        m_info.Set(info);
        m_keys.Clear();
        foreach (CurveKey key in value.Value.AsCurve)
        {
            m_keys.Add(key);
        }

        m_preview.SetValue(value.Value, value.Mixed);
        m_preview.SetValueRange(
            info.HasRange ? (float)info.Min : 0.0f,
            info.HasRange ? (float)info.Max : 0.0f);
        m_preview.Enabled = !IsReadOnly;
        CurveInfo curve = new CurveInfo
        {
            Name = info.Name,
            HasRange = info.HasRange,
            Min = (float)info.Min,
            Max = (float)info.Max,
            MaxKeys = info.MaxCount,
            StrokeColor = new Color(0.31f, 0.61f, 1.0f, 1.0f),
        };

        m_curves.Info(0).Set(curve);

        // Telling the view is not an edit.
        m_loading = true;
        m_curves.InfoChanged();
        m_loading = false;
    }

    protected override void OnTextStyleChange() => ShareTextStyle(m_preview);

    private void Closed(bool escaped)
    {
        if (!m_editing)
        {
            return;
        }

        m_editing = false;
        if (escaped)
        {
            CancelEdit();
        }
        else
        {
            CommitEdit(
                new PropertyWrite(Variant.FromCurve(m_curves.GetKeys(0).ToArray())));
        }
    }
}

/// A gradient's editor: its bar on the row, a gradient view in a popup.
[GuiReflect]
public partial class GradientPropertyEditor : PropertyEditor
{
    private readonly PropertyValuePreview m_preview;
    private readonly PropertyViewPopup m_popup;
    private readonly GradientView m_view;

    // The value bound.
    private readonly ColorGradient m_gradient = new();

    private bool m_editing;

    public GradientPropertyEditor()
    {
        AddClass("gradient");
        m_preview = new PropertyValuePreview();
        m_preview.EditLayoutStyle(s => s.Grow = 1.0f);
        m_preview.SetOnClick(OpenView);
        AddChild(m_preview);
        m_popup = new PropertyViewPopup();
        m_view = new GradientView();
        m_view.EditLayoutStyle(s => s.Width = LayoutLength.Px(360.0f));
        m_view.SetOnGradientChanging(Edited);
        m_view.SetOnGradientChanged(Edited);
        m_view.SetOnGradientCancelled(() => Edited(m_view.Value));
        m_popup.AddChild(m_view);
    }

    public PropertyValuePreview Preview => m_preview;

    public GradientView View => m_view;

    public bool IsViewOpen
    {
        get
        {
            EventDispatcher? dispatcher = m_popup.EventDispatcher;
            return (dispatcher != null) && dispatcher.IsPopupOpen(m_popup);
        }
    }

    public void OpenView()
    {
        EventDispatcher? dispatcher = EventDispatcher;
        if ((dispatcher == null) || IsReadOnly || IsViewOpen)
        {
            return;
        }

        ShareTextStyle(m_popup, false);
        m_view.Value = m_gradient;
        m_view.Select(GradientStopRef.None);
        m_editing = false;
        PopupOptions options = new PopupOptions
        {
            Anchor = m_preview,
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
        ArgumentNullException.ThrowIfNull(info);

        m_gradient.Set(value.Value.AsGradient);
        m_preview.SetValue(value.Value, value.Mixed);
        m_preview.Enabled = !IsReadOnly;
        m_view.MaxStops = info.MaxCount;
    }

    protected override void OnTextStyleChange() => ShareTextStyle(m_preview);

    private void Edited(ColorGradient value)
    {
        if (!m_editing)
        {
            if (value.Equals(m_gradient))
            {
                return;
            }

            m_editing = true;
            BeginEdit();
        }

        m_preview.SetValue(new Variant(value), false);
        PreviewEdit(new PropertyWrite(new Variant(value)));
    }

    private void Closed(bool escaped)
    {
        if (!m_editing)
        {
            return;
        }

        m_editing = false;
        if (escaped)
        {
            CancelEdit();
        }
        else
        {
            CommitEdit(new PropertyWrite(new Variant(m_view.Value)));
        }
    }
}

public static partial class Toolkit
{
    /// Registers the default editors with `registry`: bool, integer, float, string, enum and flags
    /// by kind, a number on a slider by hint; lists by kind, Float2, Float3 and Float4 by hint;
    /// colours by kind, stops and HDR colours by hint; curves and gradients by kind; a reference
    /// as its Guid's text.
    public static void RegisterDefaultPropertyEditors(PropertyEditorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        string[] floats = ["Float2", "Float3", "Float4"];
        foreach (string hint in floats)
        {
            registry.RegisterHint(hint, () => new FloatsPropertyEditor(), true);
        }

        registry.RegisterKind(PropertyKind.Bool, () => new BoolPropertyEditor());
        registry.RegisterKind(PropertyKind.Integer, () => new NumberPropertyEditor());
        registry.RegisterKind(PropertyKind.Float, () => new NumberPropertyEditor());
        registry.RegisterKind(PropertyKind.String, () => new StringPropertyEditor());
        registry.RegisterKind(PropertyKind.Enum, () => new EnumPropertyEditor());
        registry.RegisterKind(PropertyKind.Color, () => new ColorPropertyEditor());
        registry.RegisterHint("slider", () => new SliderPropertyEditor());
        registry.RegisterHint("stops", () => new StopsPropertyEditor());
        registry.RegisterHint("ColorHdr", () => new HdrColorPropertyEditor(), true);
        registry.RegisterKind(PropertyKind.List, () => new ListPropertyEditor());
        registry.RegisterKind(PropertyKind.Flags, () => new FlagsPropertyEditor());
        registry.RegisterKind(PropertyKind.Curve, () => new CurvePropertyEditor());
        registry.RegisterKind(PropertyKind.Gradient, () => new GradientPropertyEditor());

        // A reference as its Guid's text: an application registers its own (a slot that picks).
        registry.RegisterKind(PropertyKind.Reference, () => new StringPropertyEditor());
    }
}
