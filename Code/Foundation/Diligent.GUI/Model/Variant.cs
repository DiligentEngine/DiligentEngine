using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Core;

namespace Diligent.GUI;

// Variant + ColorGradient: a small tagged value a Model hands to a view for a cell, the currency
// of the MVC layer. The common subset of what a cell can be: empty, bool, int, float, string,
// colour, and Core's curve keys and colour gradient, which is what a property grid's curve and
// gradient rows carry, one value each, as a colour is. Stored as a plain struct with a field per
// kind rather than a union, for simplicity and safety; ToString renders it for display (a colour
// as #RRGGBBAA, a curve as its count of keys) and Compare orders it for sorting (a colour channel
// by channel, a curve and a gradient field by field, so differing values never compare equal).
//
// WHAT THE COLLECTOR TOOK OUT OF IT. Half of the Beef's Variant was memory management. Its text,
// its curve keys and its gradient were either BORROWED from the caller or OWNED by the Variant;
// it carried an `Object mOwned` to record which; Dispose freed what it owned; and View() handed
// out a copy that owned nothing, because a plain assignment of an owning Variant would otherwise
// make two owners of one string. None of that can go wrong here. A string is immutable, and the
// keys and the gradient are references that are collected when nothing holds them, so IsOwner,
// View and Dispose are gone and Variant is a plain value.
//
// Copy() STAYS, because it was never only about ownership. It is a snapshot: an independent copy
// of the keys and of the gradient, for a caller that wants to keep a value past the next change
// of whatever model handed it over. A Variant built from an array or a gradient still aliases
// that array or that gradient, exactly as the Beef's borrowed one did, and a model still hands
// out values that are good until it changes.

/// What a Variant holds.
///
/// The Beef nested this in the struct, as `Variant.Type`. CA1034 does not allow a visible nested
/// type, and `Variant.Type` would in any case shadow System.Type inside the struct, so it stands
/// on its own; `Kind` still reads it, under the Beef's name for that property.
public enum VariantType
{
    Empty,
    Bool,
    Int,
    Float,
    String,
    Color,

    /// Core's curve keys, sorted by time.
    Curve,

    /// A ColorGradient.
    Gradient,
}

/// A colour gradient as one value: Core's colour stops and alpha stops, sorted by time, and the
/// space they blend in. Core's gradient, with no model of the GUI's own. A class, so that a
/// Variant can borrow one; Set copies another into it.
public sealed class ColorGradient : IEquatable<ColorGradient>
{
    public List<GradientColorStop> Colors { get; } = new List<GradientColorStop>();

    public List<GradientAlphaStop> Alphas { get; } = new List<GradientAlphaStop>();

    public GradientInterpolation Interpolation = GradientInterpolation.Srgb;

    public Color Evaluate(float time) => Diligent.Core.Math.EvaluateGradient(
        CollectionsMarshal.AsSpan(Colors), CollectionsMarshal.AsSpan(Alphas), Interpolation, time);

    /// Makes this a copy of `other`: its stops and its interpolation.
    public void Set(ColorGradient other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Colors.Clear();
        Colors.AddRange(other.Colors);
        Alphas.Clear();
        Alphas.AddRange(other.Alphas);
        Interpolation = other.Interpolation;
    }

    /// Whether the two hold the same stops in the same order, blended the same way.
    public bool Equals(ColorGradient? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(other, this))
        {
            return true;
        }

        if ((Interpolation != other.Interpolation) || (Colors.Count != other.Colors.Count)
            || (Alphas.Count != other.Alphas.Count))
        {
            return false;
        }

        for (int i = 0; i < Colors.Count; i++)
        {
            if ((Colors[i].Time != other.Colors[i].Time)
                || (Colors[i].Color != other.Colors[i].Color))
            {
                return false;
            }
        }

        for (int i = 0; i < Alphas.Count; i++)
        {
            if ((Alphas[i].Time != other.Alphas[i].Time)
                || (Alphas[i].Alpha != other.Alphas[i].Alpha))
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj) => Equals(obj as ColorGradient);

    /// The counts and the interpolation, and deliberately not the stops: they are a mutable list,
    /// so a hash over their values would change under a gradient that had been used as a key.
    /// Equals is the exact comparison; this only has to agree with it, which it does.
    public override int GetHashCode() =>
        HashCode.Combine(Interpolation, Colors.Count, Alphas.Count);
}

/// A cell's value.
public struct Variant
{
    /// What AsGradient answers for a Variant that is not a gradient. Shared, and not to be
    /// changed.
    private static readonly ColorGradient s_emptyGradient = new ColorGradient();

    private VariantType m_type;
    private readonly bool m_bool;
    private readonly long m_int;
    private readonly double m_float;
    private Color m_color;

    /// The text, which is the caller's; a string cannot be changed underneath this.
    private readonly string? m_text;

    /// The curve's keys: the caller's array, or the copy Copy made.
    private CurveKey[]? m_keys;

    /// The gradient: the caller's, or the copy Copy made.
    private ColorGradient? m_gradient;

    public Variant(bool value)
        : this()
    {
        m_type = VariantType.Bool;
        m_bool = value;
    }

    /// The Beef had this twice, for int32 and for int64. Both widen to int64 there as they do
    /// here, so the second was already redundant and there is one.
    public Variant(long value)
        : this()
    {
        m_type = VariantType.Int;
        m_int = value;
    }

    public Variant(double value)
        : this()
    {
        m_type = VariantType.Float;
        m_float = value;
    }

    public Variant(string value)
        : this()
    {
        ArgumentNullException.ThrowIfNull(value);

        m_type = VariantType.String;
        m_text = value;
    }

    public Variant(Color value)
        : this()
    {
        m_type = VariantType.Color;
        m_color = value;
    }

    /// A view of `value`: the gradient itself, which the caller may still change.
    public Variant(ColorGradient value)
        : this()
    {
        ArgumentNullException.ThrowIfNull(value);

        m_type = VariantType.Gradient;
        m_gradient = value;
    }

    /// A curve's keys, a view of them. A factory of its own, as in the Beef, because a sequence
    /// of keys is no other value; it takes the ARRAY rather than the Beef's span, because a span
    /// cannot be a field of a struct that lives in a model's list, and holding the caller's array
    /// is the same borrowing the Beef's span view did.
    public static Variant FromCurve(CurveKey[] keys)
    {
        ArgumentNullException.ThrowIfNull(keys);

        Variant result = default;
        result.m_type = VariantType.Curve;
        result.m_keys = keys;
        return result;
    }

    public readonly VariantType Kind => m_type;

    public readonly bool IsEmpty => m_type == VariantType.Empty;

    public readonly bool AsBool => (m_type == VariantType.Bool)
        ? m_bool
        : ((m_type == VariantType.Int) && (m_int != 0));

    public readonly long AsInt => (m_type == VariantType.Int)
        ? m_int
        : ((m_type == VariantType.Float) ? (long)m_float : 0L);

    public readonly double AsFloat => (m_type == VariantType.Float)
        ? m_float
        : ((m_type == VariantType.Int) ? m_int : 0.0);

    /// Its text; empty for another type.
    public readonly string AsString =>
        ((m_type == VariantType.String) && (m_text != null)) ? m_text : string.Empty;

    public readonly Color AsColor => m_color;

    /// A curve's keys; none for another type.
    public readonly ReadOnlySpan<CurveKey> AsCurve =>
        (m_type == VariantType.Curve) ? new ReadOnlySpan<CurveKey>(m_keys) : default;

    /// A gradient; an empty one for another type, shared and not to be changed.
    public readonly ColorGradient AsGradient =>
        ((m_type == VariantType.Gradient) && (m_gradient != null)) ? m_gradient : s_emptyGradient;

    /// A copy with its own keys and its own gradient, for a caller that keeps the value longer
    /// than whatever gave it will hold still. Text needs no copy, being immutable.
    public readonly Variant Copy()
    {
        Variant result = this;
        switch (m_type)
        {
            case VariantType.Curve:
                result.m_keys = (m_keys == null) ? null : (CurveKey[])m_keys.Clone();
                break;

            case VariantType.Gradient:
                ColorGradient gradient = new ColorGradient();
                if (m_gradient != null)
                {
                    gradient.Set(m_gradient);
                }

                result.m_gradient = gradient;
                break;

            default:
                break;
        }

        return result;
    }

    public override readonly string ToString()
    {
        StringBuilder text = new StringBuilder();
        AppendTo(text);
        return text.ToString();
    }

    /// Appends a display string for any type: numbers rendered simply, text as it is. The Beef's
    /// ToString took the buffer, as every Beef ToString does, and this keeps that shape beside the
    /// one C# asks for, so a caller building a row of cells still appends into one buffer.
    public readonly void AppendTo(StringBuilder text)
    {
        ArgumentNullException.ThrowIfNull(text);

        switch (m_type)
        {
            case VariantType.Empty:
                return;

            case VariantType.Bool:
                text.Append(m_bool ? "true" : "false");
                break;

            case VariantType.Int:
                text.Append(m_int);
                break;

            case VariantType.Float:
                AppendFloat(m_float, text);
                break;

            case VariantType.String:
                text.Append(m_text);
                break;

            case VariantType.Color:
                AppendColor(m_color, text);
                break;

            case VariantType.Curve:
                text.Append(m_keys?.Length ?? 0).Append(" keys");
                break;

            default:
                ColorGradient gradient = AsGradient;
                text.Append(gradient.Colors.Count).Append(" colours, ")
                    .Append(gradient.Alphas.Count).Append(" alphas");
                break;
        }
    }

    /// Orders two variants: numbers by value, an int against a float too so that a column mixing
    /// them sorts as numbers; strings lexicographically; bools false before true. Other mixed
    /// types, and two empties, compare by the Kind's ordinal, which is a stable if arbitrary total
    /// order.
    public readonly int Compare(Variant other)
    {
        bool numbers = ((m_type == VariantType.Int) || (m_type == VariantType.Float))
            && ((other.m_type == VariantType.Int) || (other.m_type == VariantType.Float));
        if (numbers && (m_type != other.m_type))
        {
            double a = (m_type == VariantType.Int) ? m_int : m_float;
            double b = (other.m_type == VariantType.Int) ? other.m_int : other.m_float;
            return (a == b) ? 0 : ((a < b) ? -1 : 1);
        }

        if (m_type != other.m_type)
        {
            return ((int)m_type < (int)other.m_type) ? -1 : 1;
        }

        switch (m_type)
        {
            case VariantType.Empty:
                return 0;

            case VariantType.Bool:
                return (m_bool == other.m_bool) ? 0 : (!m_bool ? -1 : 1);

            case VariantType.Int:
                return (m_int == other.m_int) ? 0 : ((m_int < other.m_int) ? -1 : 1);

            case VariantType.Float:
                return (m_float == other.m_float) ? 0 : ((m_float < other.m_float) ? -1 : 1);

            case VariantType.String:
                // The Beef compared the bytes of two UTF-8 views; this compares the code units of
                // two UTF-16 strings, which is the same ordering for every character below the
                // surrogate range and differs above it only in where the supplementary planes
                // fall. A sorted column is a sorted column either way.
                return System.Math.Sign(string.CompareOrdinal(AsString, other.AsString));

            case VariantType.Color:
                // Channel by channel, so that two colours are equal only when they are the same.
                return CompareFloats(
                    [m_color.R, m_color.G, m_color.B, m_color.A],
                    [other.m_color.R, other.m_color.G, other.m_color.B, other.m_color.A]);

            case VariantType.Curve:
                return CompareCurves(AsCurve, other.AsCurve);

            default:
                return CompareGradients(AsGradient, other.AsGradient);
        }
    }

    /// Its count of keys, then key by key, field by field.
    private static int CompareCurves(ReadOnlySpan<CurveKey> mine, ReadOnlySpan<CurveKey> theirs)
    {
        if (mine.Length != theirs.Length)
        {
            return (mine.Length < theirs.Length) ? -1 : 1;
        }

        for (int k = 0; k < mine.Length; k++)
        {
            CurveKey p = mine[k];
            CurveKey q = theirs[k];
            int order = CompareFloats(
                [
                    p.Time, p.Value, p.TangentIn, p.TangentOut, (int)p.Interpolation,
                    (int)p.TangentMode,
                ],
                [
                    q.Time, q.Value, q.TangentIn, q.TangentOut, (int)q.Interpolation,
                    (int)q.TangentMode,
                ]);
            if (order != 0)
            {
                return order;
            }
        }

        return 0;
    }

    private static int CompareGradients(ColorGradient x, ColorGradient y)
    {
        if (x.Interpolation != y.Interpolation)
        {
            return ((int)x.Interpolation < (int)y.Interpolation) ? -1 : 1;
        }

        if (x.Colors.Count != y.Colors.Count)
        {
            return (x.Colors.Count < y.Colors.Count) ? -1 : 1;
        }

        if (x.Alphas.Count != y.Alphas.Count)
        {
            return (x.Alphas.Count < y.Alphas.Count) ? -1 : 1;
        }

        for (int i = 0; i < x.Colors.Count; i++)
        {
            GradientColorStop s = x.Colors[i];
            GradientColorStop t = y.Colors[i];
            int order = CompareFloats(
                [s.Time, s.Color.R, s.Color.G, s.Color.B, s.Color.A],
                [t.Time, t.Color.R, t.Color.G, t.Color.B, t.Color.A]);
            if (order != 0)
            {
                return order;
            }
        }

        for (int i = 0; i < x.Alphas.Count; i++)
        {
            int order = CompareFloats(
                [x.Alphas[i].Time, x.Alphas[i].Alpha],
                [y.Alphas[i].Time, y.Alphas[i].Alpha]);
            if (order != 0)
            {
                return order;
            }
        }

        return 0;
    }

    private static int CompareFloats(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] != b[i])
            {
                return (a[i] < b[i]) ? -1 : 1;
            }
        }

        return 0;
    }

    /// #RRGGBBAA, as a hex code writes it.
    private static void AppendColor(Color color, StringBuilder text)
    {
        const string Hex = "0123456789ABCDEF";

        uint packed = color.ToRgba8();
        text.Append('#');
        for (int i = 0; i < 8; i++)
        {
            text.Append(Hex[(int)((packed >> ((7 - i) * 4)) & 0xF)]);
        }
    }

    /// The Beef's compact float rendering: the integer part, then up to three decimal digits with
    /// the trailing zeros trimmed. It TRUNCATES, taking each digit as it comes, where a format
    /// string such as "0.###" would round, so this is the Beef's arithmetic rather than a
    /// framework call: 1.0005 reads as 1 here and would read as 1.001 there.
    private static void AppendFloat(double value, StringBuilder text)
    {
        bool negative = value < 0.0;
        double magnitude = negative ? -value : value;
        long whole = (long)magnitude;
        double frac = magnitude - whole;
        if (negative)
        {
            text.Append('-');
        }

        text.Append(whole);

        Span<char> digits = stackalloc char[3];
        int count = 0;
        for (int i = 0; i < 3; i++)
        {
            frac *= 10.0;
            int digit = (int)frac;
            digits[count++] = (char)('0' + digit);
            frac -= digit;
        }

        while ((count > 0) && (digits[count - 1] == '0'))
        {
            count--;
        }

        if (count > 0)
        {
            text.Append('.');
            text.Append(digits[..count]);
        }
    }
}
