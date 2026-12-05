using System;
using System.Runtime.CompilerServices;

namespace Diligent.Core;

/// How a content box is placed inside an outer Region, and the maps between Region space and
/// content space.
///
/// Pure geometry: the outer rect is in the caller's coordinate space and is not inherently a
/// window. The renderer places the image with DstRect and SrcRect; input remaps points with
/// ToContent and FromContent. Both read the same computation, so the two can never drift apart.
///
/// The content may be presented TURNED (Rotation, clockwise in quarters): a landscape game on a
/// portrait screen is shown turned a quarter. The fit is computed in the region turned back (a
/// quarter turn swaps its sides), so a 1080 x 1920 region fits 1920 x 1080 content exactly;
/// DstRect is the axis-aligned rectangle the turned content covers, and the point maps turn
/// through it. None is the unturned behaviour, unchanged.
public struct ContentFit
{
    /// The outer rect, in Region space.
    public Rectangle Region;

    /// The logical content resolution.
    public Float2 ContentSize;

    public FitMode Mode;

    public ContentRotation Rotation;

    /// An empty region, empty content, Stretch and no turn, which is what the Beef's field
    /// initialisers gave. Every one of those is the zero value, so `default(ContentFit)` is the
    /// same here, unlike the other types in this folder.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ContentFit()
    {
        Region = new Rectangle(0.0f, 0.0f, 0.0f, 0.0f);
        ContentSize = new Float2(0.0f, 0.0f);
        Mode = FitMode.Stretch;
        Rotation = ContentRotation.None;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ContentFit(
        Rectangle region,
        Float2 contentSize,
        FitMode mode = FitMode.Stretch,
        ContentRotation rotation = ContentRotation.None)
    {
        Region = region;
        ContentSize = contentSize;
        Mode = mode;
        Rotation = rotation;
    }

    /// The turn a game of `orientation` takes on a `width` x `height` window: none when it matches
    /// (or takes any shape), else three quarters, the game's top on the window's left (a phone
    /// held upright shows a landscape game as it shows on the phone turned counter-clockwise, the
    /// platform's primary landscape).
    public static ContentRotation TurnFor(ScreenOrientation orientation, float width, float height)
    {
        bool tall = height > width;
        bool wide = width > height;
        if (((orientation == ScreenOrientation.Landscape) && tall)
            || ((orientation == ScreenOrientation.Portrait) && wide))
        {
            return ContentRotation.ThreeQuarter;
        }

        return ContentRotation.None;
    }

    /// The turn of `first` followed by `second`, both clockwise.
    public static ContentRotation AddTurns(ContentRotation first, ContentRotation second) =>
        (ContentRotation)(((int)first + (int)second) % 4);

    /// The turn that undoes `turn`.
    public static ContentRotation InverseTurn(ContentRotation turn) =>
        (ContentRotation)((4 - (int)turn) % 4);

    /// Whether `turn` swaps a space's sides (a quarter either way).
    public static bool TurnSwapsSides(ContentRotation turn) =>
        (turn == ContentRotation.Quarter) || (turn == ContentRotation.ThreeQuarter);

    /// Where a point of a `size` space lands when the space is turned by `turn` (clockwise, as a
    /// picture is): the turned space is `size` with its sides swapped on a quarter turn, and a
    /// quarter takes the space's top-left corner to the turned space's top-right. How a window's
    /// point lands on a swapchain image drawn turned for the display (pre-rotation).
    public static Float2 TurnPoint(Float2 point, ContentRotation turn, Float2 size) => turn switch
    {
        ContentRotation.Quarter => new Float2(size.Y - point.Y, point.X),
        ContentRotation.Half => new Float2(size.X - point.X, size.Y - point.Y),
        ContentRotation.ThreeQuarter => new Float2(point.Y, size.X - point.X),
        _ => point,
    };

    /// Where a rectangle of a `size` space lands when the space is turned by `turn` (TurnPoint),
    /// as an axis-aligned rectangle of the turned space.
    public static Rectangle TurnRectangle(Rectangle rect, ContentRotation turn, Float2 size)
    {
        Float2 a = TurnPoint(new Float2(rect.X, rect.Y), turn, size);
        Float2 b = TurnPoint(
            new Float2(rect.X + rect.Width, rect.Y + rect.Height), turn, size);
        float x0 = Math.Min(a.X, b.X);
        float y0 = Math.Min(a.Y, b.Y);
        return new Rectangle(x0, y0, Math.Max(a.X, b.X) - x0, Math.Max(a.Y, b.Y) - y0);
    }

    /// Where the content is drawn within the Region, in Region space. For Letterbox and
    /// IntegerScale this is the centred, aspect-preserved sub-rect and the rest is bars; for
    /// Stretch and Crop it is the whole Region.
    public readonly Rectangle DstRect()
    {
        // The placement's rectangle in the turned-back frame, its corners turned onto the Region.
        Rectangle d = Compute().Dst;
        Float2 a = FromLocal(new Float2(d.X, d.Y));
        Float2 b = FromLocal(new Float2(d.X + d.Width, d.Y + d.Height));
        float x0 = Math.Min(a.X, b.X);
        float y0 = Math.Min(a.Y, b.Y);
        return new Rectangle(x0, y0, Math.Max(a.X, b.X) - x0, Math.Max(a.Y, b.Y) - y0);
    }

    /// Which content texels are sampled, within [0, ContentSize]. For Crop this is the centred,
    /// aspect-preserved slice; otherwise the whole content.
    public readonly Rectangle SrcRect() => Compute().Src;

    /// Region space to content space. Returns false when the point is outside the drawn content,
    /// such as on a letterbox bar, which is the no-hit contract for input.
    public readonly bool ToContent(Float2 pt, out Float2 result)
    {
        result = default;

        Placement p = Compute();
        if ((p.Dst.Width <= 0.0f) || (p.Dst.Height <= 0.0f))
        {
            return false;
        }

        Float2 local = ToLocal(pt);
        if (!p.Dst.Contains(local))
        {
            return false;
        }

        result = LocalToContent(p, local);
        return true;
    }

    /// Region space to content space with no bound: over a letterbox bar it maps outside the
    /// content rather than failing, for a pointer that keeps reporting wherever it is (a window's
    /// whole input). A degenerate fit returns the point.
    public readonly Float2 ToContentUnclamped(Float2 pt)
    {
        Placement p = Compute();
        if ((p.Dst.Width <= 0.0f) || (p.Dst.Height <= 0.0f))
        {
            return pt;
        }

        return LocalToContent(p, ToLocal(pt));
    }

    /// Content space to Region space, the inverse of ToContent. Used to place an IME caret rect in
    /// window space for a text field inside a fitted surface.
    public readonly Float2 FromContent(Float2 pt)
    {
        Placement p = Compute();
        float rx = (p.Src.Width != 0.0f) ? (pt.X - p.Src.X) / p.Src.Width : 0.0f;
        float ry = (p.Src.Height != 0.0f) ? (pt.Y - p.Src.Y) / p.Src.Height : 0.0f;
        return FromLocal(new Float2(
            p.Dst.X + (rx * p.Dst.Width), p.Dst.Y + (ry * p.Dst.Height)));
    }

    /// Content units per Region unit, per CONTENT axis, and equal on both for the
    /// aspect-preserving modes. For a relative movement (a mouse delta) use ToContentDelta, which
    /// turns it as well.
    public readonly Float2 Scale()
    {
        Placement p = Compute();
        return new Float2(
            (p.Dst.Width != 0.0f) ? p.Src.Width / p.Dst.Width : 0.0f,
            (p.Dst.Height != 0.0f) ? p.Src.Height / p.Dst.Height : 0.0f);
    }

    /// A Region space movement (a mouse delta) in the content's units and frame: turned back with
    /// the content, then scaled, so a look speed keeps its direction and does not depend on the
    /// Region's size.
    public readonly Float2 ToContentDelta(Float2 delta)
    {
        Float2 turned = TurnBack(delta);
        Float2 scale = Scale();
        return new Float2(turned.X * scale.X, turned.Y * scale.Y);
    }

    /// Whether the turn swaps the Region's sides (a quarter either way).
    private readonly bool SidesSwap =>
        (Rotation == ContentRotation.Quarter) || (Rotation == ContentRotation.ThreeQuarter);

    /// The Region turned back: the frame the content is fitted in, its origin at (0, 0).
    private readonly Float2 LocalSize => SidesSwap
        ? new Float2(Region.Height, Region.Width)
        : new Float2(Region.Width, Region.Height);

    /// A direction in the Region turned back into the local frame (no translation).
    private readonly Float2 TurnBack(Float2 d) => Rotation switch
    {
        ContentRotation.Quarter => new Float2(d.Y, -d.X),
        ContentRotation.Half => new Float2(-d.X, -d.Y),
        ContentRotation.ThreeQuarter => new Float2(-d.Y, d.X),
        _ => d,
    };

    /// A Region space point in the local frame (the Region turned back).
    private readonly Float2 ToLocal(Float2 pt)
    {
        float x = pt.X - Region.X;
        float y = pt.Y - Region.Y;
        Float2 size = LocalSize;
        return Rotation switch
        {
            ContentRotation.Quarter => new Float2(y, size.Y - x),
            ContentRotation.Half => new Float2(size.X - x, size.Y - y),
            ContentRotation.ThreeQuarter => new Float2(size.X - y, x),
            _ => new Float2(x, y),
        };
    }

    /// A local frame point in Region space, the inverse of ToLocal.
    private readonly Float2 FromLocal(Float2 pt)
    {
        Float2 size = LocalSize;
        return Rotation switch
        {
            ContentRotation.Quarter =>
                new Float2(Region.X + size.Y - pt.Y, Region.Y + pt.X),
            ContentRotation.Half =>
                new Float2(Region.X + size.X - pt.X, Region.Y + size.Y - pt.Y),
            ContentRotation.ThreeQuarter =>
                new Float2(Region.X + pt.Y, Region.Y + size.X - pt.X),
            _ => new Float2(Region.X + pt.X, Region.Y + pt.Y),
        };
    }

    /// A local frame point in content space, through a placement with a drawn area.
    private static Float2 LocalToContent(Placement p, Float2 local)
    {
        float rx = (local.X - p.Dst.X) / p.Dst.Width;
        float ry = (local.Y - p.Dst.Y) / p.Dst.Height;
        return new Float2(p.Src.X + (rx * p.Src.Width), p.Src.Y + (ry * p.Src.Height));
    }

    /// The placement in the local frame (the Region turned back, at the origin).
    private readonly Placement Compute()
    {
        Float2 size = LocalSize;
        Rectangle frame = new Rectangle(0.0f, 0.0f, size.X, size.Y);
        float cw = ContentSize.X;
        float ch = ContentSize.Y;
        Rectangle fullSrc = new Rectangle(0.0f, 0.0f, cw, ch);

        if ((cw <= 0.0f) || (ch <= 0.0f) || (frame.Width <= 0.0f) || (frame.Height <= 0.0f))
        {
            return new Placement(frame, fullSrc);
        }

        float sx = frame.Width / cw;
        float sy = frame.Height / ch;

        switch (Mode)
        {
            case FitMode.Letterbox:
            case FitMode.IntegerScale:
                {
                    float s = (sx < sy) ? sx : sy;   // fit inside
                    if (Mode == FitMode.IntegerScale)
                    {
                        s = (int)s;                  // floor, since s is positive here
                        if (s < 1.0f)
                        {
                            s = 1.0f;
                        }
                    }

                    float dw = cw * s;
                    float dh = ch * s;
                    float dx = (frame.Width - dw) * 0.5f;
                    float dy = (frame.Height - dh) * 0.5f;
                    return new Placement(new Rectangle(dx, dy, dw, dh), fullSrc);
                }

            case FitMode.Crop:
                {
                    float s = (sx > sy) ? sx : sy;    // fill, cropping the overflow
                    float vw = frame.Width / s;       // the visible content size
                    float vh = frame.Height / s;
                    float sxo = (cw - vw) * 0.5f;     // a centred slice
                    float syo = (ch - vh) * 0.5f;
                    return new Placement(frame, new Rectangle(sxo, syo, vw, vh));
                }

            default:
                return new Placement(frame, fullSrc);
        }
    }

    private readonly struct Placement
    {
        public readonly Rectangle Dst;
        public readonly Rectangle Src;

        public Placement(Rectangle dst, Rectangle src)
        {
            Dst = dst;
            Src = src;
        }
    }
}
