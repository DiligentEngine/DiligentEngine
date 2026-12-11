using System;
using System.Text;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// Colour widgets. They edit the values an authored Color holds, which are sRGB (the engine's rule:
// what a picker and a hex code show; the renderer decodes to linear), so HSV here is over sRGB
// values and linear is never stored.
//   - ColorSwatch: a colour over a checkerboard (its alpha seen), or hatched when mixed (several
//     objects' colours differing); a click, Return or Space reports it.
//   - ColorPicker: a saturation and value plane, a hue strip, an alpha strip, a hex field (any CSS
//     colour typed) and, on the row below it, a 0 to 255 field for each channel; given the colour
//     it opened with, that beside the new one over the plane, a click on it putting it back. A drag
//     reports each step (`input`) and its end (`change`); a field reports its commit. The hue is
//     kept where a grey or black has none, so dragging back out of the corner keeps it.
//
// TOHSV, FROMHSV AND FORMATHEXCOLOR ARE ColorHsvs's, where the Beef had them as free functions in a
// `static { }` block. C# has no free functions; they are the conversions of a ColorHsv, so they sit
// on a static class beside the struct, as DialogRoles does for DialogRole.

/// A colour as hue (0 to 360), saturation, value and alpha, each of 0 to 1 but the hue.
public partial struct ColorHsv
{
    public float H = 0.0f;
    public float S = 0.0f;
    public float V = 0.0f;
    public float A = 1.0f;

    public ColorHsv()
    {
    }

    public ColorHsv(float h, float s, float v, float a)
    {
        H = h;
        S = s;
        V = v;
        A = a;
    }
}

/// ColorHsv's conversions, which the Beef wrote as free functions.
public static class ColorHsvs
{
    /// `color` as HSV of its (sRGB) values; `hue` is kept where it has none (a grey).
    public static ColorHsv ToHsv(Color color, float hue = 0.0f)
    {
        float r = Diligent.Core.Math.Clamp(color.R, 0.0f, 1.0f);
        float g = Diligent.Core.Math.Clamp(color.G, 0.0f, 1.0f);
        float b = Diligent.Core.Math.Clamp(color.B, 0.0f, 1.0f);
        float high = Diligent.Core.Math.Max(r, Diligent.Core.Math.Max(g, b));
        float low = Diligent.Core.Math.Min(r, Diligent.Core.Math.Min(g, b));
        float span = high - low;
        ColorHsv outHsv = new ColorHsv
        {
            V = high,
            S = (high > 0.0f) ? (span / high) : 0.0f,
            A = color.A,
        };

        if (span <= 0.0f)
        {
            outHsv.H = hue;
        }
        else if (high == r)
        {
            outHsv.H = (60.0f * ((g - b) / span)) + ((g < b) ? 360.0f : 0.0f);
        }
        else if (high == g)
        {
            outHsv.H = 60.0f * (((b - r) / span) + 2.0f);
        }
        else
        {
            outHsv.H = 60.0f * (((r - g) / span) + 4.0f);
        }

        return outHsv;
    }

    public static Color FromHsv(ColorHsv hsv)
    {
        float h = hsv.H - (360.0f * Diligent.Core.Math.Floor(hsv.H / 360.0f));
        float c = hsv.V * hsv.S;
        float sector = h / 60.0f;
        float x = c * (1.0f - MathF.Abs(sector - (2.0f * Diligent.Core.Math.Floor(sector / 2.0f))
            - 1.0f));

        float m = hsv.V - c;
        float r = 0.0f;
        float g = 0.0f;
        float b = 0.0f;
        switch ((int)sector % 6)
        {
            case 0:
                r = c;
                g = x;
                break;

            case 1:
                r = x;
                g = c;
                break;

            case 2:
                g = c;
                b = x;
                break;

            case 3:
                g = x;
                b = c;
                break;

            case 4:
                r = x;
                b = c;
                break;

            default:
                r = c;
                b = x;
                break;
        }

        return new Color(r + m, g + m, b + m, hsv.A);
    }

    /// "#RRGGBB", with "AA" after when `alpha` and it is not opaque, appended to `outText`.
    public static void FormatHexColor(Color color, bool alpha, StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        uint packed = color.ToRgba8();
        int digits = (alpha && ((packed & 0xFF) != 0xFF)) ? 8 : 6;
        uint value = (digits == 8) ? packed : (packed >> 8);
        _ = outText.Append('#');
        for (int i = 0; i < digits; i++)
        {
            int shift = (digits - 1 - i) * 4;
            uint nibble = (value >> shift) & 0xF;
            _ = outText.Append((nibble < 10)
                ? (char)('0' + nibble)
                : (char)(('A' + nibble) - 10));
        }
    }
}

/// What ColorPicker.cs keeps out of the public surface.
internal static partial class ColorPickerDetail
{
    /// A checkerboard behind a colour with alpha.
    public static void DrawChecker(DrawContext ctx, Rect box, float cell = 6.0f)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        ctx.VG.FillRect(box.ToRectangle(), new Color(0.85f, 0.85f, 0.85f, 1.0f));
        Color dark = new Color(0.6f, 0.6f, 0.6f, 1.0f);
        for (float y = 0.0f; y < box.Height; y += cell)
        {
            for (float x = ((((int)(y / cell)) % 2) == 0) ? 0.0f : cell;
                x < box.Width;
                x += cell * 2.0f)
            {
                ctx.VG.FillRect(
                    new Rectangle(box.X + x, box.Y + y,
                        Diligent.Core.Math.Min(cell, box.Width - x),
                        Diligent.Core.Math.Min(cell, box.Height - y)),
                    dark);
            }
        }
    }

    /// `box` as a path.
    public static Path RectPath(Rect box)
    {
        PathBuilder pb = new PathBuilder();
        pb.MoveTo(box.X, box.Y);
        pb.LineTo(box.Right, box.Y);
        pb.LineTo(box.Right, box.Bottom);
        pb.LineTo(box.X, box.Bottom);
        pb.Close();
        return pb.ToPath();
    }
}

/// A colour shown: over a checkerboard, or hatched when mixed. Clicked, it says so.
[GuiReflect(true)]
public partial class ColorSwatch : UIWidget
{
    private Color m_color = new Color(1.0f, 1.0f, 1.0f, 1.0f);
    private bool m_mixed;
    private bool m_showsAlpha = true;
    private System.Action? m_onClick;

    public ColorSwatch()
    {
        Tag = "colorswatch";

        // A screen reader may press it.
        AccessRoleName = "button";

        TabFocusable = true;
    }

    /// A screen reader may press it.
    public override bool AccessActivates => true;

    /// Its colour (markup's and a sheet's `color-value`: `color` is its text's).
    [GuiProperty("color-value")]
    public Color ColorValue
    {
        get => m_color;
        set
        {
            m_color = value;
            Invalidate();
        }
    }

    /// Several colours stand behind it that differ: hatched, no colour shown.
    public bool IsMixed
    {
        get => m_mixed;
        set
        {
            m_mixed = value;
            Invalidate();
        }
    }

    /// Whether its alpha shows (else drawn opaque).
    public bool ShowsAlpha
    {
        get => m_showsAlpha;
        set
        {
            m_showsAlpha = value;
            Invalidate();
        }
    }

    public void SetOnClick(System.Action? callback) => m_onClick = callback;

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);
        Rect box = ContentBounds;
        if (m_mixed)
        {
            ctx.VG.FillRect(box.ToRectangle(), new Color(0.3f, 0.32f, 0.36f, 1.0f));
            ctx.PushClip(box);
            PathBuilder lines = new PathBuilder();
            for (float x = -box.Height; x < box.Width; x += 6.0f)
            {
                lines.MoveTo(box.X + x, box.Bottom);
                lines.LineTo(box.X + x + box.Height, box.Y);
            }

            ctx.VG.StrokePath(lines.ToPath(), TextColor, new StrokeStyle(1.0f));
            ctx.PopClip();
            return;
        }

        Color color = m_color;
        if (m_showsAlpha && (color.A < 1.0f))
        {
            ColorPickerDetail.DrawChecker(ctx, box);
        }
        else
        {
            color.A = 1.0f;
        }

        ctx.VG.FillRect(box.ToRectangle(), color);
    }

    protected override void OnMouseClick(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        e.Handled = true;
        Click();
    }

    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        KeyCode key = (KeyCode)e.KeyCode;
        if (ReferenceEquals(e.Target, this) && (e.Modifiers == 0)
            && ((key == KeyCode.Return) || (key == KeyCode.Space)))
        {
            e.Handled = true;
            Click();
        }
    }

    private void Click()
    {
        if ((m_onClick != null) && IsTreeEnabled)
        {
            m_onClick();
        }
    }
}

/// A picker's draggable area: the saturation and value plane, or a hue or alpha strip.
public partial class ColorPickerArea : UIWidget
{
    public enum Kind : byte
    {
        Plane,
        Hue,
        Alpha,
    }

    // Its picker, which holds it.
    private readonly ColorPicker m_picker;
    private readonly Kind m_kind;

    private bool m_dragging;

    public ColorPickerArea(ColorPicker picker, Kind kind)
    {
        ArgumentNullException.ThrowIfNull(picker);

        m_picker = picker;
        m_kind = kind;
        Tag = (kind == Kind.Plane) ? "colorplane" : ((kind == Kind.Hue) ? "huestrip" : "alphastrip");
    }

    /// Which area it is.
    public Kind AreaKind => m_kind;

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);
        Rect box = ContentBounds;
        ColorHsv hsv = m_picker.Hsv;
        bool rtl = IsRightToLeft && (m_kind != Kind.Plane);
        Color marker = new Color(1.0f, 1.0f, 1.0f, 1.0f);
        Color edge = new Color(0.0f, 0.0f, 0.0f, 0.6f);
        if (m_kind == Kind.Plane)
        {
            // The hue at full, white across from the left, black up from the bottom.
            ctx.VG.FillRect(box.ToRectangle(),
                ColorHsvs.FromHsv(new ColorHsv(hsv.H, 1.0f, 1.0f, 1.0f)));

            Path planePath = ColorPickerDetail.RectPath(box);
            VGLinearGradientFill white = new VGLinearGradientFill(
                new Float2(box.X, box.Y), new Float2(box.Right, box.Y));

            white.AddStop(0.0f, new Color(1.0f, 1.0f, 1.0f, 1.0f));
            white.AddStop(1.0f, new Color(1.0f, 1.0f, 1.0f, 0.0f));
            ctx.VG.FillPath(planePath, white);

            VGLinearGradientFill black = new VGLinearGradientFill(
                new Float2(box.X, box.Y), new Float2(box.X, box.Bottom));

            black.AddStop(0.0f, new Color(0.0f, 0.0f, 0.0f, 0.0f));
            black.AddStop(1.0f, new Color(0.0f, 0.0f, 0.0f, 1.0f));
            ctx.VG.FillPath(planePath, black);

            Float2 spot = new Float2(box.X + (hsv.S * box.Width),
                box.Y + ((1.0f - hsv.V) * box.Height));

            PathBuilder ring = new PathBuilder();
            ShapeBuilder.BuildCircle(spot, 5.0f, ring);
            Path ringPath = ring.ToPath();
            ctx.VG.StrokePath(ringPath, edge, new StrokeStyle(3.0f));
            ctx.VG.StrokePath(ringPath, marker, new StrokeStyle(1.5f));
            return;
        }

        Float2 from = new Float2(rtl ? box.Right : box.X, box.Y);
        Float2 to = new Float2(rtl ? box.X : box.Right, box.Y);
        float at = 0.0f;
        Path rect = ColorPickerDetail.RectPath(box);
        if (m_kind == Kind.Hue)
        {
            VGLinearGradientFill hues = new VGLinearGradientFill(from, to);
            for (int i = 0; i <= 6; i++)
            {
                hues.AddStop(i / 6.0f,
                    ColorHsvs.FromHsv(new ColorHsv(i * 60.0f, 1.0f, 1.0f, 1.0f)));
            }

            ctx.VG.FillPath(rect, hues);
            at = hsv.H / 360.0f;
        }
        else
        {
            ColorPickerDetail.DrawChecker(ctx, box, 7.0f);
            Color opaque = ColorHsvs.FromHsv(hsv);
            opaque.A = 1.0f;
            Color clear = opaque;
            clear.A = 0.0f;
            VGLinearGradientFill alpha = new VGLinearGradientFill(from, to);
            alpha.AddStop(0.0f, clear);
            alpha.AddStop(1.0f, opaque);
            ctx.VG.FillPath(rect, alpha);
            at = hsv.A;
        }

        float x = rtl ? (box.Right - (at * box.Width)) : (box.X + (at * box.Width));
        Rect handle = new Rect(x - 2.0f, box.Y - 1.0f, 4.0f, box.Height + 2.0f);
        ctx.VG.FillRect(
            new Rectangle(handle.X - 1.0f, handle.Y - 1.0f, handle.Width + 2.0f,
                handle.Height + 2.0f),
            edge);

        ctx.VG.FillRect(handle.ToRectangle(), marker);
    }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        e.Handled = true;
        m_dragging = true;
        At(e.Position);
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (m_dragging)
        {
            At(e.Position);
        }
    }

    protected override void OnMouseUp(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!m_dragging)
        {
            return;
        }

        m_dragging = false;

        // Events come in screen space.
        Float2 local = ConvertToNodeSpace(e.Position);
        Rect box = ContentBounds;
        float x = (box.Width > 0.0f) ? ((local.X - box.X) / box.Width) : 0.0f;
        if ((m_kind != Kind.Plane) && IsRightToLeft)
        {
            // A strip runs from the inline start.
            x = 1.0f - x;
        }

        m_picker.DraggedInternal(m_kind, x,
            (box.Height > 0.0f) ? ((local.Y - box.Y) / box.Height) : 0.0f, true);
    }

    protected override void OnPointerCancel(MouseEvent e) => m_dragging = false;

    private void At(Float2 screen)
    {
        Float2 local = ConvertToNodeSpace(screen);
        Rect box = ContentBounds;
        float x = (box.Width > 0.0f) ? ((local.X - box.X) / box.Width) : 0.0f;
        if ((m_kind != Kind.Plane) && IsRightToLeft)
        {
            x = 1.0f - x;
        }

        m_picker.DraggedInternal(m_kind, x,
            (box.Height > 0.0f) ? ((local.Y - box.Y) / box.Height) : 0.0f, false);
    }
}

[GuiReflect(true)]
public partial class ColorPicker : UIWidget
{
    /// The colour it opened with beside the new one (shown once an owner gives it).
    private readonly UIWidget m_compare;

    private readonly ColorSwatch m_was;
    private readonly ColorSwatch m_now;
    private readonly ColorPickerArea m_plane;
    private readonly ColorPickerArea m_hueStrip;
    private readonly ColorPickerArea m_alphaStrip;
    private readonly UIWidget m_fields;
    private readonly TextField m_hex;
    private readonly NumberField[] m_channels = new NumberField[4];
    private readonly Label[] m_channelLabels = new Label[4];

    private ColorHsv m_hsv = new ColorHsv(0.0f, 0.0f, 1.0f, 1.0f);
    private bool m_showsAlpha = true;

    // The fields are being set from the colour.
    private bool m_showing;

    private Color m_original = new Color(0.0f, 0.0f, 0.0f, 1.0f);
    private System.Action<Color>? m_onChanging;
    private System.Action<Color>? m_onChanged;

    public ColorPicker()
    {
        Tag = "colorpicker";

        // What a screen reader takes it for.
        AccessRoleName = "group";

        EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Column;
            s.RowGap = 8.0f;
        });

        m_compare = new UIWidget();
        m_compare.AddClass("compare");
        m_compare.EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Row;
            s.Height = LayoutLength.Px(20.0f);
        });

        m_was = new ColorSwatch();
        m_was.AddClass("was");
        m_was.Tooltip = "The colour it had: click to put it back";
        m_was.SetOnClick(Revert);
        m_now = new ColorSwatch();
        m_now.AddClass("now");
        m_now.HitTestVisible = false;
        foreach (ColorSwatch half in new[] { m_was, m_now })
        {
            half.EditLayoutStyle(s =>
            {
                s.Grow = 1.0f;
                s.Basis = LayoutLength.Px(0.0f);
            });

            m_compare.AddChild(half);
        }

        m_compare.Displayed = false;
        AddChild(m_compare);
        m_plane = new ColorPickerArea(this, ColorPickerArea.Kind.Plane);
        m_plane.EditLayoutStyle(s => s.Height = LayoutLength.Px(140.0f));
        AddChild(m_plane);
        m_hueStrip = new ColorPickerArea(this, ColorPickerArea.Kind.Hue);
        m_hueStrip.EditLayoutStyle(s => s.Height = LayoutLength.Px(14.0f));
        AddChild(m_hueStrip);
        m_alphaStrip = new ColorPickerArea(this, ColorPickerArea.Kind.Alpha);
        m_alphaStrip.EditLayoutStyle(s => s.Height = LayoutLength.Px(14.0f));
        AddChild(m_alphaStrip);

        // The hex code on a row of its own, the channels on the next: each field wide enough to
        // show its number beside its arrows.
        m_hex = new TextField();
        m_hex.AddClass("hex");
        m_hex.SetOnTextChanged(TypedHex);
        AddChild(m_hex);
        m_fields = new UIWidget();
        m_fields.EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Row;
            s.ColumnGap = 4.0f;
            s.AlignItems = Align.Center;
        });

        AddChild(m_fields);
        string[] names = ["R", "G", "B", "A"];
        for (int i = 0; i < 4; i++)
        {
            Label label = new Label
            {
                Text = names[i],
                HitTestVisible = false,
            };

            m_fields.AddChild(label);
            m_channelLabels[i] = label;
            NumberField field = new NumberField
            {
                IsInteger = true,
                Min = 0.0,
                Max = 255.0,
                Step = 1.0,
            };

            field.EditLayoutStyle(s =>
            {
                s.Grow = 1.0f;
                s.Basis = LayoutLength.Px(0.0f);
                s.MinWidth = LayoutLength.Px(0.0f);
            });

            int channel = i;
            field.SetOnValueChanging(value => TypedChannel(channel, value, false));
            field.SetOnValueChanged(value => TypedChannel(channel, value, true));
            m_fields.AddChild(field);
            m_channels[i] = field;
        }

        ShowFields();
    }

    /// The colour. Set from code: shown, nothing reported (markup's and a sheet's `color-value`:
    /// `color` is its text's).
    [GuiProperty("color-value", GuiPropertyFlags.TwoWay)]
    public Color ColorValue
    {
        get => ColorHsvs.FromHsv(m_hsv);
        set
        {
            m_hsv = ColorHsvs.ToHsv(value, m_hsv.H);
            ShowFields();
            Invalidate();
        }
    }

    public ColorHsv Hsv => m_hsv;

    /// The swatch of the colour it opened with; null when none was given.
    public ColorSwatch? OriginalSwatch => m_compare.Displayed ? m_was : null;

    /// Whether it edits alpha (its strip and field show).
    [GuiProperty("shows-alpha")]
    public bool ShowsAlpha
    {
        get => m_showsAlpha;
        set
        {
            m_showsAlpha = value;
            m_was.ShowsAlpha = value;
            m_now.ShowsAlpha = value;
            m_alphaStrip.Displayed = value;
            m_channels[3].Displayed = value;
            m_channelLabels[3].Displayed = value;
            if (!value)
            {
                m_hsv.A = 1.0f;
            }

            ShowFields();
        }
    }

    public ColorPickerArea Plane => m_plane;

    public ColorPickerArea HueStrip => m_hueStrip;

    public ColorPickerArea AlphaStrip => m_alphaStrip;

    public TextField HexField => m_hex;

    /// The colour it opened with, shown beside the new one (a click on it puts it back).
    public void SetOriginal(Color color)
    {
        m_original = color;
        m_was.ColorValue = color;
        m_compare.Displayed = true;
    }

    /// Back to the colour it opened with, reported as a change.
    public void Revert()
    {
        if (!m_compare.Displayed)
        {
            return;
        }

        m_hsv = ColorHsvs.ToHsv(m_original, m_hsv.H);
        ShowFields();
        Invalidate();
        Report(true);
    }

    /// Each step of a drag (or a field's scrub), as it goes.
    public void SetOnColorChanging(System.Action<Color>? callback) => m_onChanging = callback;

    /// A change made: a drag let go, a field committed.
    public void SetOnColorChanged(System.Action<Color>? callback) => m_onChanged = callback;

    public NumberField? GetChannelField(int channel) =>
        ((channel >= 0) && (channel < 4)) ? m_channels[channel] : null;

    // A drag's step in an area: `x` and `y` across it, 0 to 1. Internal because the Beef reached
    // across with `[Friend]`.
    internal void DraggedInternal(ColorPickerArea.Kind kind, float x, float y, bool done)
    {
        float cx = Diligent.Core.Math.Clamp(x, 0.0f, 1.0f);
        float cy = Diligent.Core.Math.Clamp(y, 0.0f, 1.0f);
        if (kind == ColorPickerArea.Kind.Plane)
        {
            m_hsv.S = cx;
            m_hsv.V = 1.0f - cy;
        }
        else if (kind == ColorPickerArea.Kind.Hue)
        {
            m_hsv.H = cx * 360.0f;
        }
        else
        {
            m_hsv.A = cx;
        }

        ShowFields();
        Invalidate();
        Report(done);
    }

    private void TypedHex(ReadOnlySpan<char> text)
    {
        Color? parsed = CSSValues.ParseColor(ParseUtil.Trim(text));
        if (!parsed.HasValue)
        {
            // Not a colour: what it was.
            ShowFields();
            return;
        }

        Color color = parsed.Value;
        if (!m_showsAlpha)
        {
            color.A = 1.0f;
        }

        m_hsv = ColorHsvs.ToHsv(color, m_hsv.H);
        ShowFields();
        Invalidate();
        Report(true);
    }

    private void TypedChannel(int channel, double value, bool done)
    {
        if (m_showing)
        {
            return;
        }

        Color color = ColorHsvs.FromHsv(m_hsv);
        float typed = (float)(value / 255.0);
        switch (channel)
        {
            case 0:
                color.R = typed;
                break;

            case 1:
                color.G = typed;
                break;

            case 2:
                color.B = typed;
                break;

            default:
                color.A = typed;
                break;
        }

        m_hsv = ColorHsvs.ToHsv(color, m_hsv.H);
        ShowFields(channel);
        Invalidate();
        Report(done);
    }

    private void Report(bool done)
    {
        Color color = ColorHsvs.FromHsv(m_hsv);
        if (done)
        {
            m_onChanged?.Invoke(color);
            SendEvent(new Event(EventType.Changed, this));
        }
        else
        {
            m_onChanging?.Invoke(color);
            SendEvent(new Event(EventType.Input, this));
        }
    }

    // The fields show the colour (all but `except`, being typed into).
    private void ShowFields(int except = -1)
    {
        m_showing = true;
        Color color = ColorHsvs.FromHsv(m_hsv);
        StringBuilder hex = new StringBuilder();
        ColorHsvs.FormatHexColor(color, m_showsAlpha, hex);
        m_hex.Text = hex.ToString();
        float[] channels = [color.R, color.G, color.B, color.A];
        for (int i = 0; i < 4; i++)
        {
            if (i != except)
            {
                m_channels[i].Value =
                    (Diligent.Core.Math.Clamp(channels[i], 0.0f, 1.0f) * 255.0f) + 0.5f;
            }
        }

        m_showing = false;
        m_now.ColorValue = color;
        m_plane.Invalidate();
        m_hueStrip.Invalidate();
        m_alphaStrip.Invalidate();
    }
}
