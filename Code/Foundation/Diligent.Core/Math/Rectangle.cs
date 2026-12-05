using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.Core;

/// A 2D rectangle whose X and Y are the min corner.
[StructLayout(LayoutKind.Sequential)]
public struct Rectangle
{
    public float X;
    public float Y;
    public float Width;
    public float Height;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Rectangle(float x, float y, float width, float height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    public readonly Float2 Min() => new Float2(X, Y);

    public readonly Float2 Max() => new Float2(X + Width, Y + Height);

    public readonly Float2 Center() => new Float2(X + (Width * 0.5f), Y + (Height * 0.5f));

    public readonly bool Contains(Float2 p) =>
        (p.X >= X) && (p.X <= X + Width) && (p.Y >= Y) && (p.Y <= Y + Height);

    public readonly bool Intersects(Rectangle other) =>
        (X <= other.X + other.Width) && (X + Width >= other.X) &&
        (Y <= other.Y + other.Height) && (Y + Height >= other.Y);

    /// The overlapping rectangle of two rects, empty with zero size when they are disjoint.
    ///
    /// Written with ternaries rather than Math.Min and Math.Max because the Min() and Max()
    /// member accessors shadow them inside the struct, as they did in the Beef.
    public static Rectangle Intersect(Rectangle a, Rectangle b)
    {
        float ax1 = a.X + a.Width;
        float bx1 = b.X + b.Width;
        float ay1 = a.Y + a.Height;
        float by1 = b.Y + b.Height;
        float x0 = a.X > b.X ? a.X : b.X;
        float y0 = a.Y > b.Y ? a.Y : b.Y;
        float x1 = ax1 < bx1 ? ax1 : bx1;
        float y1 = ay1 < by1 ? ay1 : by1;
        float w = (x1 - x0) > 0.0f ? (x1 - x0) : 0.0f;
        float h = (y1 - y0) > 0.0f ? (y1 - y0) : 0.0f;
        return new Rectangle(x0, y0, w, h);
    }
}
