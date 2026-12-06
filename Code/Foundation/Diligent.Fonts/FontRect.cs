using Diligent.Core;

namespace Diligent.Fonts;

/// A rectangle in glyph and text layout space.
///
/// Distinct from Core's Rectangle for one load bearing reason: Contains here is HALF OPEN on the
/// right and bottom edges, where Core's includes them. Text hit testing runs over adjacent glyph
/// boxes, and an inclusive test makes a point on a shared edge fall inside both of them, so a
/// click between two characters picks whichever was asked first.
[NoAlloc]
public struct FontRect
{
    public float X;
    public float Y;
    public float Width;
    public float Height;

    public FontRect(float x, float y, float width, float height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    public readonly float Left => X;

    public readonly float Top => Y;

    public readonly float Right => X + Width;

    public readonly float Bottom => Y + Height;

    public readonly bool IsEmpty => (Width <= 0) || (Height <= 0);

    public static FontRect FromBounds(float left, float top, float right, float bottom) =>
        new FontRect(left, top, right - left, bottom - top);

    /// Half open: the right and bottom edges belong to the NEXT box along.
    public readonly bool Contains(float x, float y) =>
        (x >= X) && (x < X + Width) && (y >= Y) && (y < Y + Height);
}
