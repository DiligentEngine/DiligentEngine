using System;
using Diligent.Core;

namespace Diligent.VG;

/// The four corner radii of a rounded rectangle.
[NoAlloc]
public struct CornerRadii : IEquatable<CornerRadii>
{
    public float TopLeft;
    public float TopRight;
    public float BottomRight;
    public float BottomLeft;

    /// Every corner the same.
    public CornerRadii(float uniform)
    {
        TopLeft = uniform;
        TopRight = uniform;
        BottomRight = uniform;
        BottomLeft = uniform;
    }

    /// Clockwise from the top left, which is the order everything else states them in.
    public CornerRadii(float topLeft, float topRight, float bottomRight, float bottomLeft)
    {
        TopLeft = topLeft;
        TopRight = topRight;
        BottomRight = bottomRight;
        BottomLeft = bottomLeft;
    }

    public readonly bool IsUniform =>
        (TopLeft == TopRight) && (TopRight == BottomRight) && (BottomRight == BottomLeft);

    public readonly bool IsZero =>
        (TopLeft == 0.0f) && (TopRight == 0.0f) && (BottomRight == 0.0f) && (BottomLeft == 0.0f);

    /// So it can be a UI property, which compares a new value with the old.
    public static bool operator ==(CornerRadii a, CornerRadii b) => a.Equals(b);

    public static bool operator !=(CornerRadii a, CornerRadii b) => !a.Equals(b);

    public readonly bool Equals(CornerRadii other) =>
        (TopLeft == other.TopLeft) && (TopRight == other.TopRight)
        && (BottomRight == other.BottomRight) && (BottomLeft == other.BottomLeft);

    public override readonly bool Equals(object? obj) => obj is CornerRadii other && Equals(other);

    public override readonly int GetHashCode() =>
        HashCode.Combine(TopLeft, TopRight, BottomRight, BottomLeft);
}
