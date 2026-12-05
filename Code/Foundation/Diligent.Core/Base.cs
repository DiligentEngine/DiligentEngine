using System;
using System.Numerics;

namespace Diligent.Core;

/// The small generic helpers everything else leans on.
///
/// No integer or float aliases (i32, f32, usize): they exist where a language spells its
/// fixed-width types awkwardly, and C#'s int, uint, long and float already say exactly what
/// they mean.
///
/// The framework has Math.Min, Math.Max and Math.Clamp for the primitives, and T.Min and T.Max
/// through INumber&lt;T&gt;. These stay because they are constrained on the comparison operators
/// rather than on a number: they work for any type that orders, which is what lets the math
/// types' component-wise overloads sit in the same overload set.
public static class Base
{
    public static T Min<T>(T a, T b)
        where T : IComparisonOperators<T, T, bool>
        => a < b ? a : b;

    public static T Max<T>(T a, T b)
        where T : IComparisonOperators<T, T, bool>
        => a > b ? a : b;

    public static T Clamp<T>(T v, T lo, T hi)
        where T : IComparisonOperators<T, T, bool>
    {
        if (v < lo)
        {
            return lo;
        }

        if (v > hi)
        {
            return hi;
        }

        return v;
    }
}
