using System;
using Diligent.Core;

namespace Diligent.GUI;

/// A length layout reads, in one of the kinds LayoutLengthKind names.
public struct LayoutLength : IEquatable<LayoutLength>
{
    public LayoutLengthKind Kind = LayoutLengthKind.Auto;
    public float Value = 0.0f;

    /// A Calc's percentage part.
    public float PercentPart = 0.0f;

    public LayoutLength()
    {
    }

    public LayoutLength(LayoutLengthKind kind, float value, float percentPart = 0.0f)
    {
        Kind = kind;
        Value = value;
        PercentPart = percentPart;
    }

    public readonly bool IsAuto => Kind == LayoutLengthKind.Auto;

    public static LayoutLength Px(float v) => new LayoutLength(LayoutLengthKind.Px, v);

    public static LayoutLength Percent(float v) => new LayoutLength(LayoutLengthKind.Percent, v);

    public static LayoutLength None() => new LayoutLength(LayoutLengthKind.None, 0.0f);

    public static LayoutLength Calc(float px, float percent) =>
        new LayoutLength(LayoutLengthKind.Calc, px, percent);

    public static bool operator ==(LayoutLength a, LayoutLength b) =>
        (a.Kind == b.Kind) && (a.Value == b.Value) && (a.PercentPart == b.PercentPart);

    public static bool operator !=(LayoutLength a, LayoutLength b) => !(a == b);

    /// The length in pixels against `baseLength` (the container's content length, negative when
    /// it is not known yet); none for auto, a content size, or a percentage of an unknown base.
    public readonly float? Resolve(float baseLength)
    {
        switch (Kind)
        {
            case LayoutLengthKind.Px:
                return Value;

            case LayoutLengthKind.Percent:
                return (baseLength >= 0.0f) ? (Value * baseLength / 100.0f) : null;

            case LayoutLengthKind.Calc:
                return (baseLength >= 0.0f)
                    ? (Value + (PercentPart * baseLength / 100.0f))
                    : null;

            default:
                return null;
        }
    }

    public readonly bool Equals(LayoutLength other) => this == other;

    public override readonly bool Equals(object? obj) =>
        (obj is LayoutLength other) && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(Kind, Value, PercentPart);
}

/// A grid track's size: from `Min` to `Max`, or a share of the free space (`Fr` above 0, its
/// minimum `Min`). `120px` is Min = Max = 120; `1fr` is Fr 1; `auto` is Min = Max = auto (the
/// content's); `minmax(100px, 1fr)` is Min 100 and Fr 1.
public struct GridTrack : IEquatable<GridTrack>
{
    public LayoutLength Min = new LayoutLength();
    public LayoutLength Max = new LayoutLength();
    public float Fr = 0.0f;

    public GridTrack()
    {
    }

    public GridTrack(LayoutLength min, LayoutLength max, float fr)
    {
        Min = min;
        Max = max;
        Fr = fr;
    }

    public static GridTrack Fixed(float px) =>
        new GridTrack(LayoutLength.Px(px), LayoutLength.Px(px), 0.0f);

    public static GridTrack Flex(float fr) =>
        new GridTrack(new LayoutLength(), new LayoutLength(), fr);

    public static bool operator ==(GridTrack a, GridTrack b) =>
        (a.Min == b.Min) && (a.Max == b.Max) && (a.Fr == b.Fr);

    public static bool operator !=(GridTrack a, GridTrack b) => !(a == b);

    public readonly bool Equals(GridTrack other) => this == other;

    public override readonly bool Equals(object? obj) => (obj is GridTrack other) && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(Min, Max, Fr);
}

/// Where an item sits on one grid axis: a 1-based start line (0: placed automatically) and how
/// many tracks it spans.
public struct GridPlacement : IEquatable<GridPlacement>
{
    public int Start = 0;
    public int Span = 1;

    public GridPlacement()
    {
    }

    public GridPlacement(int start, int span)
    {
        Start = start;
        Span = span;
    }

    public static bool operator ==(GridPlacement a, GridPlacement b) =>
        (a.Start == b.Start) && (a.Span == b.Span);

    public static bool operator !=(GridPlacement a, GridPlacement b) => !(a == b);

    public readonly bool Equals(GridPlacement other) => this == other;

    public override readonly bool Equals(object? obj) =>
        (obj is GridPlacement other) && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(Start, Span);
}

/// What a container allows a child when it measures it: the border-box size from `Min` to `Max`
/// (Unbounded for none), and the lengths its percentages resolve against (negative when the
/// container's own size is not known yet). On an axis marked exact the container fixes the size
/// (Min, a flex item's resolved size, a stretch), which even a size the child's style gives
/// takes; on any other, that size overflows the room, as in CSS, even when the room is none
/// (min-content asks with none).
public struct LayoutConstraints : IEquatable<LayoutConstraints>
{
    /// A length layout leaves unbounded (an available width with no limit).
    ///
    /// On this type rather than at namespace scope, where the Beef kept it in a `static { }`
    /// block: it is the value Max takes when there is no limit, so this is where a reader looks.
    public const float Unbounded = 1.0e30f;

    public Float2 Min = new Float2(0.0f, 0.0f);
    public Float2 Max = new Float2(Unbounded, Unbounded);
    public Float2 PercentBase = new Float2(-1.0f, -1.0f);
    public bool ExactWidth = false;
    public bool ExactHeight = false;

    public LayoutConstraints()
    {
    }

    public LayoutConstraints(Float2 min, Float2 max, Float2 percentBase, bool exactWidth,
        bool exactHeight)
    {
        Min = min;
        Max = max;
        PercentBase = percentBase;
        ExactWidth = exactWidth;
        ExactHeight = exactHeight;
    }

    public static LayoutConstraints Tight(Float2 size, Float2 percentBase) =>
        new LayoutConstraints(size, size, percentBase, true, true);

    public static bool IsUnbounded(float length) => length >= 1.0e29f;

    public static bool operator ==(LayoutConstraints a, LayoutConstraints o) =>
        (a.Min.X == o.Min.X) && (a.Min.Y == o.Min.Y) && (a.Max.X == o.Max.X)
        && (a.Max.Y == o.Max.Y) && (a.PercentBase.X == o.PercentBase.X)
        && (a.PercentBase.Y == o.PercentBase.Y) && (a.ExactWidth == o.ExactWidth)
        && (a.ExactHeight == o.ExactHeight);

    public static bool operator !=(LayoutConstraints a, LayoutConstraints o) => !(a == o);

    public readonly bool Equals(LayoutConstraints other) => this == other;

    public override readonly bool Equals(object? obj) =>
        (obj is LayoutConstraints other) && Equals(other);

    public override readonly int GetHashCode() =>
        HashCode.Combine(Min, Max, PercentBase, ExactWidth, ExactHeight);
}
