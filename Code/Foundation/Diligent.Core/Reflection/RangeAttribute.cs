using System;
using Diligent.Core.Reflection;

namespace Diligent.Core;

/// The bounds a numeric member accepts, and the granularity it moves in.
///
/// A reader turns a bounded number into a slider and an unbounded one into a plain field, so
/// applying this is also the statement "this is a magnitude, not an arbitrary number".
///
/// Step zero means unspecified: the reader picks.
///
/// On a method, it bounds the row an <see cref="InspectorPropertyAttribute"/> getter shows.
[NeedsAccessors]
[AttributeUsage(
    AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method,
    Inherited = false,
    AllowMultiple = false)]
public sealed class RangeAttribute : Attribute
{
    public RangeAttribute(float min, float max, float step = 0.0f)
    {
        Min = min;
        Max = max;
        Step = step;
    }

    public float Min { get; }

    public float Max { get; }

    public float Step { get; }
}
