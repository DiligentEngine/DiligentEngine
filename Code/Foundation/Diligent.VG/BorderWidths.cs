using System;
using Diligent.Core;

namespace Diligent.VG;

/// A box's border width on each side (VGContext.DrawBox).
[NoAlloc]
public struct BorderWidths : IEquatable<BorderWidths>
{
    public float Top;
    public float Right;
    public float Bottom;
    public float Left;

    /// Every side the same width.
    public BorderWidths(float uniform)
    {
        Top = uniform;
        Right = uniform;
        Bottom = uniform;
        Left = uniform;
    }

    /// Clockwise from the top, as CSS states them.
    public BorderWidths(float top, float right, float bottom, float left)
    {
        Top = top;
        Right = right;
        Bottom = bottom;
        Left = left;
    }

    public readonly bool IsZero =>
        (Top == 0.0f) && (Right == 0.0f) && (Bottom == 0.0f) && (Left == 0.0f);

    public static bool operator ==(BorderWidths a, BorderWidths b) => a.Equals(b);

    public static bool operator !=(BorderWidths a, BorderWidths b) => !a.Equals(b);

    public readonly bool Equals(BorderWidths other) =>
        (Top == other.Top) && (Right == other.Right) && (Bottom == other.Bottom)
        && (Left == other.Left);

    public override readonly bool Equals(object? obj) =>
        obj is BorderWidths other && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(Top, Right, Bottom, Left);
}
