namespace Diligent.GUI;

using System;
using System.Text;
using Diligent.Core;
using Diligent.VG;

// A picture in its content box, placed as CSS places a replaced element's: `object-fit` sizes it,
// `object-position` places it, and cover clips what overflows. Its picture is a Drawable from code
// or `src` from markup or a sheet, loaded through the GUI's resource provider when first needed.
// A source may name a part of its image (`atlas.png#xywh=0,0,16,16`), a sheet's sprite
// (`src: url(star)` in a sheet with an @spritesheet naming it), or a sprite atlas resource's frame
// or clip (`{atlas}#walk`); a clip plays on the GUI's clock.
//
// SIZED BY ONE AXIS ALONE, IT KEEPS ITS ASPECT RATIO on the other, as an `<img>` does. That is the
// one behaviour here that is not just arithmetic: MeasureContent checks which axes the STYLE
// fixed, not which are bounded, because a bounded axis may simply be the parent's offer.
//
// LOADING IS LAZY AND RETRIED, from both layout and draw. A picture is asked for when it is first
// needed, and a widget not yet in a GUI with a resource provider, or whose texture is still
// loading, keeps its source unloaded so the next layout or draw asks again. The host lays out
// again when a picture arrives, so this settles without anyone polling.
//
// IT CLIPS ONLY WHEN THE PICTURE ACTUALLY LEAVES THE BOX, which cover and none can do, and rounds
// that clip with the box's own radii so a thumbnail on a rounded card is rounded too. A clip
// pushed unconditionally would cost a path on every image.
//
// WHITE IS NOT A TINT. The draw compares against white and takes the untinted path, since
// multiplying by white is a no-op that would still cost the tinted draw.

/// How a picture fills its box (CSS's object-fit).
public enum ObjectFit : byte
{
    /// Stretched to the box, its aspect ignored.
    Fill,
    /// The largest that fits, aspect kept.
    Contain,
    /// The smallest that covers, aspect kept, clipped.
    Cover,
    /// Its natural size.
    None,
    /// None or contain, whichever is smaller.
    ScaleDown,
}

/// Where a picture sits in its box on one axis (CSS's object-position): a share of the room left
/// over, plus pixels.
public partial struct ObjectPositionAxis : IEquatable<ObjectPositionAxis>
{
    public ObjectPositionAxis()
    {
    }

    public ObjectPositionAxis(float share, float pixels)
    {
        Share = share;
        Pixels = pixels;
    }

    public float Share { get; set; } = 0.5f;

    public float Pixels { get; set; }

    public static bool operator ==(ObjectPositionAxis a, ObjectPositionAxis b) =>
        (a.Share == b.Share) && (a.Pixels == b.Pixels);

    public static bool operator !=(ObjectPositionAxis a, ObjectPositionAxis b) => !(a == b);

    public bool Equals(ObjectPositionAxis other) => this == other;

    public override bool Equals(object? obj) =>
        (obj is ObjectPositionAxis other) && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Share, Pixels);
}

[GuiReflect(true)]
public partial class Image : UIWidget
{
    private Drawable? m_drawable;
    private string m_source = string.Empty;
    private bool m_sourceLoaded = true;

    /// The picture a TickAction advances.
    private Drawable? m_playing;
    private ObjectFit m_fit = ObjectFit.Fill;
    private ObjectPositionAxis m_positionX = new ObjectPositionAxis();
    private ObjectPositionAxis m_positionY = new ObjectPositionAxis();
    private Color m_imageColor = Color.White;

    public Image()
    {
        Tag = "image";

        // What a screen reader takes it for.
        AccessRoleName = "image";
    }

    /// Its picture from code, ending one from `src`.
    public void SetDrawable(Drawable? drawable)
    {
        m_source = string.Empty;
        m_sourceLoaded = true;
        m_drawable = drawable;

        // Its size follows its picture's.
        RequestLayout();
        Invalidate();
        Play();
    }

    public Drawable? Drawable => m_drawable;

    /// Its picture by path, loaded through the GUI's resource provider when first needed. A style
    /// sheet writes it as `url(path)`, which is read as the path.
    [GuiProperty("src")]
    public string Source
    {
        get => m_source;
        set
        {
            value = ImageDetail.UnwrapUrl(value ?? string.Empty);
            if (value == m_source)
            {
                return;
            }

            m_source = value;
            m_sourceLoaded = false;
            m_drawable = null;
            RequestLayout();
            Invalidate();
        }
    }

    public ObjectFit Fit
    {
        get => m_fit;
        set
        {
            m_fit = value;
            Invalidate();
        }
    }

    /// CSS's keywords, as markup and a sheet write `object-fit`; one it does not know is fill.
    [GuiProperty("object-fit")]
    public string FitName
    {
        get => ImageDetail.FitNames[(int)m_fit];
        set
        {
            ObjectFit fit = ObjectFit.Fill;
            ReadOnlySpan<char> name = ParseUtil.Trim(value);
            for (int i = 0; i < ImageDetail.FitNames.Length; i++)
            {
                if (name.Equals(ImageDetail.FitNames[i], StringComparison.Ordinal))
                {
                    fit = (ObjectFit)i;
                }
            }

            Fit = fit;
        }
    }

    public void SetObjectPosition(ObjectPositionAxis x, ObjectPositionAxis y)
    {
        m_positionX = x;
        m_positionY = y;
        Invalidate();
    }

    public ObjectPositionAxis ObjectPositionX => m_positionX;

    public ObjectPositionAxis ObjectPositionY => m_positionY;

    /// CSS's object-position: one or two of left, center, right, top, bottom, a percentage or
    /// pixels, where "right 8px" reads as right then pixels from the left. Read back, shares come
    /// as percentages and pixels added.
    [GuiProperty("object-position")]
    public string ObjectPositionName
    {
        get
        {
            StringBuilder text = new StringBuilder();
            ImageDetail.AppendAxis(m_positionX, text);
            text.Append(' ');
            ImageDetail.AppendAxis(m_positionY, text);
            return text.ToString();
        }

        set
        {
            ObjectPositionAxis x = new ObjectPositionAxis();
            ObjectPositionAxis y = new ObjectPositionAxis();
            bool haveX = false;
            bool haveY = false;

            ReadOnlySpan<char> rest = ParseUtil.Trim(value);
            while (rest.Length != 0)
            {
                int end = 0;
                while ((end < rest.Length) && (rest[end] != ' '))
                {
                    end++;
                }

                ReadOnlySpan<char> word = rest[..end];
                rest = ParseUtil.Trim(rest[end..]);

                ObjectPositionAxis a = new ObjectPositionAxis();
                bool vertical = false;
                bool either = false;

                if (word.Equals("left", StringComparison.Ordinal))
                {
                    a.Share = 0.0f;
                }
                else if (word.Equals("right", StringComparison.Ordinal))
                {
                    a.Share = 1.0f;
                }
                else if (word.Equals("top", StringComparison.Ordinal))
                {
                    a.Share = 0.0f;
                    vertical = true;
                }
                else if (word.Equals("bottom", StringComparison.Ordinal))
                {
                    a.Share = 1.0f;
                    vertical = true;
                }
                else if (word.Equals("center", StringComparison.Ordinal))
                {
                    either = true;
                }
                else if ((word.Length > 1) && (word[^1] == '%'))
                {
                    a.Share = ImageDetail.ParseNumber(word[..^1]) / 100.0f;
                    either = true;
                }
                else
                {
                    ReadOnlySpan<char> digits =
                        ((word.Length > 2) && word[^2..].Equals("px", StringComparison.Ordinal))
                            ? word[..^2]
                            : word;
                    a.Share = 0.0f;
                    a.Pixels = ImageDetail.ParseNumber(digits);
                    either = true;
                }

                // The first word goes along whichever axis it names, the second the other.
                if (vertical || (either && haveX && !haveY))
                {
                    y = a;
                    haveY = true;
                }
                else
                {
                    x = a;
                    haveX = true;
                }
            }

            SetObjectPosition(x, y);
        }
    }

    /// The picture multiplied by this; white leaves it as it is.
    [GuiProperty("image-color")]
    public Color ImageColor
    {
        get => m_imageColor;
        set
        {
            m_imageColor = value;
            Invalidate();
        }
    }

    /// Its picture's natural size, once loaded; null with none.
    public Float2? IntrinsicSize
    {
        get
        {
            LoadSource();
            return m_drawable?.IntrinsicSize;
        }
    }

    /// Its picture's size, or with one axis given by its style, that axis and the other by the
    /// picture's aspect ratio. See the file comment.
    public override Float2 MeasureContent(Float2 available)
    {
        Float2? natural = IntrinsicSize;
        if (!natural.HasValue || (natural.Value.X <= 0.0f) || (natural.Value.Y <= 0.0f))
        {
            return new Float2(0.0f, 0.0f);
        }

        Float2 n = natural.Value;
        LayoutStyle s = LayoutStyle;
        bool fixedW = !s.Width.IsAuto && !LayoutConstraints.IsUnbounded(available.X);
        bool fixedH = !s.Height.IsAuto && !LayoutConstraints.IsUnbounded(available.Y);
        if (fixedW && !fixedH)
        {
            return new Float2(available.X, available.X * n.Y / n.X);
        }

        if (fixedH && !fixedW)
        {
            return new Float2(available.Y * n.X / n.Y, available.Y);
        }

        return n;
    }

    /// Where the picture is drawn in its content box; it may pass the box's edges, as cover and
    /// none do.
    public Rect DrawnBounds
    {
        get
        {
            Rect area = ContentBounds;
            Float2? intrinsic = IntrinsicSize;
            if ((m_fit == ObjectFit.Fill) || !intrinsic.HasValue
                || (intrinsic.Value.X <= 0.0f) || (intrinsic.Value.Y <= 0.0f))
            {
                return area;
            }

            Float2 nat = intrinsic.Value;
            float sx = area.Width / nat.X;
            float sy = area.Height / nat.Y;
            float scale = m_fit switch
            {
                ObjectFit.Contain => Diligent.Core.Math.Min(sx, sy),
                ObjectFit.Cover => Diligent.Core.Math.Max(sx, sy),
                ObjectFit.ScaleDown => Diligent.Core.Math.Min(1.0f, Diligent.Core.Math.Min(sx, sy)),
                _ => 1.0f,
            };

            Float2 size = new Float2(nat.X * scale, nat.Y * scale);
            return new Rect(
                area.X + ((area.Width - size.X) * m_positionX.Share) + m_positionX.Pixels,
                area.Y + ((area.Height - size.Y) * m_positionY.Share) + m_positionY.Pixels,
                size.X, size.Y);
        }
    }

    /// Laid out, it asks for its picture if it has none yet. See the file comment on loading.
    public override void OnLayout()
    {
        LoadSource();
        Play(); // a picture set before the widget was in a GUI starts once it is
        base.OnLayout();
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        LoadSource();
        if (m_drawable == null)
        {
            return;
        }

        Rect at = DrawnBounds;
        Rect area = ContentBounds;

        // See the file comment: clipped only where the picture leaves the box.
        bool clip = (at.X < area.X) || (at.Y < area.Y)
            || (at.X + at.Width > area.X + area.Width)
            || (at.Y + at.Height > area.Y + area.Height);
        bool rounded = !Box.Radii.IsZero;

        if (rounded)
        {
            PathBuilder shape = new PathBuilder();
            ShapeBuilder.BuildRoundedRect(LocalBounds.ToRectangle(), Box.Radii, shape);

            // Flattened as it is pushed.
            ctx.VG.PushClipPath(shape.ToPath());
        }

        if (clip)
        {
            ctx.PushClip(area);
        }

        if (m_imageColor == Color.White)
        {
            m_drawable.Draw(ctx, at);
        }
        else
        {
            m_drawable.DrawTinted(ctx, at, m_imageColor);
        }

        if (clip)
        {
            ctx.PopClip();
        }

        if (rounded)
        {
            ctx.VG.PopClipPath();
        }
    }

    private void LoadSource()
    {
        if (m_sourceLoaded || (m_source.Length == 0))
        {
            return;
        }

        ResourceProvider? resources = ResourceProvider;
        if (resources == null)
        {
            // Not in a GUI with one yet: tried again when drawn or measured.
            return;
        }

        // An SVG is drawn as paths.
        m_drawable = Pictures.PictureDrawable(resources, m_source);

        // A picture the resources do not have yet, such as a texture still loading, is asked for
        // again when laid out or drawn next.
        m_sourceLoaded = m_drawable != null;
        if (m_sourceLoaded)
        {
            // Its size may follow the picture's, and a box sized by its style is drawn again,
            // picture and all.
            RequestLayout();
            Invalidate();
            Play();
        }
    }

    /// Advances an animated picture on the GUI's clock until it stops or is replaced.
    private void Play()
    {
        Drawable? drawable = m_drawable;
        if ((drawable == null) || ReferenceEquals(drawable, m_playing) || !drawable.IsAnimated
            || (ActionManager == null))
        {
            return;
        }

        // An older picture's clock sees it is not this one and stops.
        m_playing = drawable;
        RunAction(new TickAction(elapsed =>
        {
            if (!ReferenceEquals(m_playing, drawable))
            {
                return false; // replaced
            }

            if (drawable.Advance(elapsed))
            {
                Invalidate();
            }

            if (drawable.IsAnimated)
            {
                return true;
            }

            m_playing = null; // a clip played once has ended
            return false;
        }));
    }
}

/// What Image keeps out of the public surface.
internal static partial class ImageDetail
{
    /// By ObjectFit.
    public static readonly string[] FitNames = ["fill", "contain", "cover", "none", "scale-down"];

    /// `url(path)`, quoted or not, as its path; any other text as it is.
    public static string UnwrapUrl(string text)
    {
        ReadOnlySpan<char> view = ParseUtil.Trim(text);
        if ((view.Length > 5) && view.StartsWith("url(", StringComparison.Ordinal) && (view[^1] == ')'))
        {
            view = ParseUtil.Trim(view[4..^1]);
            if ((view.Length >= 2) && ((view[0] == '"') || (view[0] == '\'')) && (view[^1] == view[0]))
            {
                view = view[1..^1];
            }

            return new string(view);
        }

        return (view.Length == text.Length) ? text : new string(view);
    }

    public static float ParseNumber(ReadOnlySpan<char> text) =>
        (float)(TextRunsDetail.ParseFloat(text) ?? 0.0);

    /// An axis as text: its pixels when it has some, else its share as a percentage.
    public static void AppendAxis(ObjectPositionAxis a, StringBuilder outText)
    {
        if (a.Pixels != 0.0f)
        {
            outText.Append(a.Pixels);
            outText.Append("px");
        }
        else
        {
            outText.Append(a.Share * 100.0f);
            outText.Append('%');
        }
    }
}
