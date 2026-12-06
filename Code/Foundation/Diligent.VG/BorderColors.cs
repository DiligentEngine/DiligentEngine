using System;
using Diligent.Core;

namespace Diligent.VG;

/// A box's border colour on each side (VGContext.DrawBox); where two sides meet, the corner splits
/// along the line from the outer corner to the inner one, as CSS draws it.
[NoAlloc]
public struct BorderColors : IEquatable<BorderColors>
{
    public Color Top;
    public Color Right;
    public Color Bottom;
    public Color Left;

    /// Every side the same colour.
    public BorderColors(Color uniform)
    {
        Top = uniform;
        Right = uniform;
        Bottom = uniform;
        Left = uniform;
    }

    /// Clockwise from the top, as CSS states them.
    public BorderColors(Color top, Color right, Color bottom, Color left)
    {
        Top = top;
        Right = right;
        Bottom = bottom;
        Left = left;
    }

    public readonly bool IsUniform => (Top == Right) && (Top == Bottom) && (Top == Left);

    public readonly bool IsTransparent =>
        (Top.A <= 0.0f) && (Right.A <= 0.0f) && (Bottom.A <= 0.0f) && (Left.A <= 0.0f);

    public static bool operator ==(BorderColors a, BorderColors b) => a.Equals(b);

    public static bool operator !=(BorderColors a, BorderColors b) => !a.Equals(b);

    public readonly bool Equals(BorderColors other) =>
        (Top == other.Top) && (Right == other.Right) && (Bottom == other.Bottom)
        && (Left == other.Left);

    public override readonly bool Equals(object? obj) =>
        obj is BorderColors other && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(Top, Right, Bottom, Left);
}
