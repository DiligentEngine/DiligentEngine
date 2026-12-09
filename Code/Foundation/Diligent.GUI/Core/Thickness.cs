using System;

namespace Diligent.GUI;

/// Four edge insets (padding, margin, border, layer inset). Adapts eepp, which overloads Rectf's
/// Left/Top/Right/Bottom for this; a dedicated type is clearer.
public struct Thickness : IEquatable<Thickness>
{
    public float Left = 0.0f;
    public float Top = 0.0f;
    public float Right = 0.0f;
    public float Bottom = 0.0f;

    public Thickness()
    {
    }

    public Thickness(float all)
    {
        Left = all;
        Top = all;
        Right = all;
        Bottom = all;
    }

    public Thickness(float horizontal, float vertical)
    {
        Left = horizontal;
        Top = vertical;
        Right = horizontal;
        Bottom = vertical;
    }

    public Thickness(float left, float top, float right, float bottom)
    {
        Left = left;
        Top = top;
        Right = right;
        Bottom = bottom;
    }

    public readonly float TotalHorizontal => Left + Right;

    public readonly float TotalVertical => Top + Bottom;

    public readonly bool IsZero =>
        (Left == 0.0f) && (Top == 0.0f) && (Right == 0.0f) && (Bottom == 0.0f);

    public static bool operator ==(Thickness a, Thickness b) =>
        (a.Left == b.Left) && (a.Top == b.Top) && (a.Right == b.Right) && (a.Bottom == b.Bottom);

    /// The Beef declared only `==` and marked it `[Commutable]`; C# requires the pair, and
    /// Equals and GetHashCode with them, which CS0660 and CA1815 both insist on.
    public static bool operator !=(Thickness a, Thickness b) => !(a == b);

    public readonly bool Equals(Thickness other) => this == other;

    public override readonly bool Equals(object? obj) =>
        (obj is Thickness other) && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(Left, Top, Right, Bottom);
}
