using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// CSS easing functions: cubic-bezier(x1, y1, x2, y2), steps(n, position), linear, and the named
// curves (ease, ease-in, ease-out, ease-in-out, step-start, step-end), with the families past
// CSS's such as ease-out-back. A cubic Bezier maps time to progress through its x(s) = t, solved
// by Newton's method with a bisection fallback, then y(s).

public enum EasingKind : byte
{
    Linear,
    CubicBezier,
    Steps,

    /// One of the named curves past CSS's: a family eased in, out, or both.
    Named,
}

/// The named curves' families (easings.net's, as Godot's Tween and Zero's eases name them):
/// powers of t, a sine, an exponential, a circle, and three that leave [0, 1] on the way (back
/// overshoots, elastic rings, bounce bounces at the end).
public enum EaseFamily : byte
{
    Sine,
    Quad,
    Cubic,
    Quart,
    Quint,
    Expo,
    Circ,
    Back,
    Elastic,
    Bounce,
}

/// Which end of a family's curve is slow: the start (in), the end (out), or both (in-out).
public enum EaseMode : byte
{
    In,
    Out,
    InOut,
}

/// Where a steps() easing jumps: at the start of each interval, at its end, at both, or at
/// neither (CSS's jump-start, jump-end, jump-both, jump-none; start and end alias the first two).
public enum StepPosition : byte
{
    JumpStart,
    JumpEnd,
    JumpNone,
    JumpBoth,
}

public partial struct Easing
{
    public EasingKind Kind = EasingKind.Linear;

    /// CubicBezier's control points.
    public float X1 = 0.0f;
    public float Y1 = 0.0f;
    public float X2 = 1.0f;
    public float Y2 = 1.0f;

    public int Steps = 1;
    public StepPosition Position = StepPosition.JumpEnd;

    /// Named's.
    public EaseFamily Family = EaseFamily.Quad;
    public EaseMode Mode = EaseMode.Out;

    /// The field initialisers above are not all zero, so a default Easing is NOT this: X2 and Y2
    /// are 1 and Steps is 1. Anything building one goes through this constructor or a factory,
    /// as the Beef's did.
    public Easing()
    {
    }

    public static Easing Linear() => new Easing();

    public static Easing Bezier(float x1, float y1, float x2, float y2)
    {
        Easing e = new Easing
        {
            Kind = EasingKind.CubicBezier,
            X1 = x1,
            Y1 = y1,
            X2 = x2,
            Y2 = y2,
        };
        return e;
    }

    public static Easing Stepped(int steps, StepPosition position) => new Easing
    {
        Kind = EasingKind.Steps,
        Steps = steps,
        Position = position,
    };

    public static Easing Named(EaseFamily family, EaseMode mode) => new Easing
    {
        Kind = EasingKind.Named,
        Family = family,
        Mode = mode,
    };

    /// CSS's default easing.
    public static Easing Ease() => Bezier(0.25f, 0.1f, 0.25f, 1.0f);

    /// Progress at time `t` in [0, 1]. A Bezier's y may leave [0, 1]: overshoot is allowed.
    public readonly float Evaluate(float t)
    {
        float x = System.Math.Clamp(t, 0.0f, 1.0f);
        switch (Kind)
        {
            case EasingKind.Linear:
                return x;

            case EasingKind.CubicBezier:
                return BezierAt(SolveForX(x), Y1, Y2);

            case EasingKind.Steps:
                return StepAt(x);

            default:
                return NamedAt(x);
        }
    }

    /// One coordinate of the curve from (0, 0) through p1, p2 to (1, 1) at parameter s.
    private static float BezierAt(float s, float p1, float p2)
    {
        float u = 1.0f - s;
        return (3.0f * u * u * s * p1) + (3.0f * u * s * s * p2) + (s * s * s);
    }

    private static float BezierSlope(float s, float p1, float p2)
    {
        float u = 1.0f - s;
        return (3.0f * u * u * p1) + (6.0f * u * s * (p2 - p1)) + (3.0f * s * s * (1.0f - p2));
    }

    /// Foundation's curves, by family and mode.
    private readonly float NamedAt(float t)
    {
        switch (Family)
        {
            case EaseFamily.Sine:
                return (Mode == EaseMode.In) ? Core.Math.EaseInSin(t)
                    : ((Mode == EaseMode.Out) ? Core.Math.EaseOutSin(t)
                        : Core.Math.EaseInOutSin(t));

            case EaseFamily.Quad:
                return (Mode == EaseMode.In) ? Core.Math.EaseInQuadratic(t)
                    : ((Mode == EaseMode.Out) ? Core.Math.EaseOutQuadratic(t)
                        : Core.Math.EaseInOutQuadratic(t));

            case EaseFamily.Cubic:
                return (Mode == EaseMode.In) ? Core.Math.EaseInCubic(t)
                    : ((Mode == EaseMode.Out) ? Core.Math.EaseOutCubic(t)
                        : Core.Math.EaseInOutCubic(t));

            case EaseFamily.Quart:
                return (Mode == EaseMode.In) ? Core.Math.EaseInQuartic(t)
                    : ((Mode == EaseMode.Out) ? Core.Math.EaseOutQuartic(t)
                        : Core.Math.EaseInOutQuartic(t));

            case EaseFamily.Quint:
                return (Mode == EaseMode.In) ? Core.Math.EaseInQuintic(t)
                    : ((Mode == EaseMode.Out) ? Core.Math.EaseOutQuintic(t)
                        : Core.Math.EaseInOutQuintic(t));

            case EaseFamily.Expo:
                return (Mode == EaseMode.In) ? Core.Math.EaseInExponential(t)
                    : ((Mode == EaseMode.Out) ? Core.Math.EaseOutExponential(t)
                        : Core.Math.EaseInOutExponential(t));

            case EaseFamily.Circ:
                return (Mode == EaseMode.In) ? Core.Math.EaseInCircular(t)
                    : ((Mode == EaseMode.Out) ? Core.Math.EaseOutCircular(t)
                        : Core.Math.EaseInOutCircular(t));

            case EaseFamily.Back:
                return (Mode == EaseMode.In) ? Core.Math.EaseInBack(t)
                    : ((Mode == EaseMode.Out) ? Core.Math.EaseOutBack(t)
                        : Core.Math.EaseInOutBack(t));

            case EaseFamily.Elastic:
                return (Mode == EaseMode.In) ? Core.Math.EaseInElastic(t)
                    : ((Mode == EaseMode.Out) ? Core.Math.EaseOutElastic(t)
                        : Core.Math.EaseInOutElastic(t));

            default:
                return (Mode == EaseMode.In) ? Core.Math.EaseInBounce(t)
                    : ((Mode == EaseMode.Out) ? Core.Math.EaseOutBounce(t)
                        : Core.Math.EaseInOutBounce(t));
        }
    }

    /// The parameter s whose x is `x`; x is monotonic in s for x1 and x2 in [0, 1].
    private readonly float SolveForX(float x)
    {
        float s = x;
        for (int i = 0; i < 8; i++)
        {
            float error = BezierAt(s, X1, X2) - x;
            if (MathF.Abs(error) < 1e-6f)
            {
                return s;
            }

            float slope = BezierSlope(s, X1, X2);
            if (MathF.Abs(slope) < 1e-6f)
            {
                break;
            }

            s -= error / slope;
        }

        float lo = 0.0f;
        float hi = 1.0f;
        s = x;
        for (int i = 0; i < 32; i++)
        {
            float at = BezierAt(s, X1, X2);
            if (MathF.Abs(at - x) < 1e-6f)
            {
                break;
            }

            if (at < x)
            {
                lo = s;
            }
            else
            {
                hi = s;
            }

            s = (lo + hi) * 0.5f;
        }

        return s;
    }

    private readonly float StepAt(float t)
    {
        int n = (Steps > 1) ? Steps : 1;

        // CSS: the step index rounds down, starts a jump earlier for jump-start and jump-both,
        // and the output divides by the number of jumps.
        int step = (int)MathF.Floor(t * n);
        if ((Position == StepPosition.JumpStart) || (Position == StepPosition.JumpBoth))
        {
            step++;
        }

        if ((t >= 1.0f)
            && ((Position == StepPosition.JumpEnd) || (Position == StepPosition.JumpNone)))
        {
            // The last interval's end.
            step = n;
        }

        int jumps = n;
        if (Position == StepPosition.JumpNone)
        {
            jumps = n - 1;
        }
        else if (Position == StepPosition.JumpBoth)
        {
            jumps = n + 1;
        }

        if (jumps <= 0)
        {
            return (t >= 1.0f) ? 1.0f : 0.0f;
        }

        return System.Math.Clamp((float)((step < jumps) ? step : jumps) / jumps, 0.0f, 1.0f);
    }
}

/// What Easing keeps out of the public surface: the named curves' words.
internal static partial class EasingDetail
{
    public static readonly string[] FamilyNames =
        ["sine", "quad", "cubic", "quart", "quint", "expo", "circ", "back", "elastic", "bounce"];

    /// By EaseMode.
    public static readonly string[] ModePrefixes = ["ease-in-", "ease-out-", "ease-in-out-"];

    /// In-out first: "ease-in-" is a prefix of it.
    public static readonly EaseMode[] ModeOrder = [EaseMode.InOut, EaseMode.In, EaseMode.Out];
}

/// Reading and writing easings as a sheet spells them. The Beef's free functions, which it wrote
/// in a `static {}` block; C# has none, so they stand together under a name.
public static class Easings
{
    /// A named curve: `ease-in-FAMILY`, `ease-out-FAMILY` or `ease-in-out-FAMILY`, the family one
    /// of sine, quad, cubic, quart, quint, expo, circ, back, elastic, bounce.
    public static Easing? ParseNamed(ReadOnlySpan<char> v)
    {
        foreach (EaseMode mode in EasingDetail.ModeOrder)
        {
            string prefix = EasingDetail.ModePrefixes[(int)mode];
            if ((v.Length <= prefix.Length)
                || !v[..prefix.Length].Equals(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            ReadOnlySpan<char> family = v[prefix.Length..];
            for (int i = 0; i < EasingDetail.FamilyNames.Length; i++)
            {
                if (family.Equals(EasingDetail.FamilyNames[i], StringComparison.Ordinal))
                {
                    return Easing.Named((EaseFamily)i, mode);
                }
            }

            return null;
        }

        return null;
    }

    /// A named curve's name, as ParseNamed reads it, appended to `outText`.
    public static void AppendNamed(Easing e, System.Text.StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        outText.Append(EasingDetail.ModePrefixes[(int)e.Mode]);
        outText.Append(EasingDetail.FamilyNames[(int)e.Family]);
    }

    /// A CSS easing function: linear, ease, ease-in, ease-out, ease-in-out, step-start, step-end,
    /// cubic-bezier(x1, y1, x2, y2) with x1 and x2 in [0, 1], or steps(n[, position]); or a named
    /// curve past CSS's, so that sheets and code ease alike.
    public static Easing? Parse(ReadOnlySpan<char> text)
    {
        ReadOnlySpan<char> v = ParseUtil.Trim(text);

        Easing? named = ParseNamed(v);
        if (named.HasValue)
        {
            return named;
        }

        if (v.Equals("linear", StringComparison.Ordinal))
        {
            return Easing.Linear();
        }

        if (v.Equals("ease", StringComparison.Ordinal))
        {
            return Easing.Ease();
        }

        if (v.Equals("ease-in", StringComparison.Ordinal))
        {
            return Easing.Bezier(0.42f, 0.0f, 1.0f, 1.0f);
        }

        if (v.Equals("ease-out", StringComparison.Ordinal))
        {
            return Easing.Bezier(0.0f, 0.0f, 0.58f, 1.0f);
        }

        if (v.Equals("ease-in-out", StringComparison.Ordinal))
        {
            return Easing.Bezier(0.42f, 0.0f, 0.58f, 1.0f);
        }

        if (v.Equals("step-start", StringComparison.Ordinal))
        {
            return Easing.Stepped(1, StepPosition.JumpStart);
        }

        if (v.Equals("step-end", StringComparison.Ordinal))
        {
            return Easing.Stepped(1, StepPosition.JumpEnd);
        }

        if (!ParseUtil.SplitFunction(v, out Range nameAt, out Range argumentsAt))
        {
            return null;
        }

        ReadOnlySpan<char> name = v[nameAt];
        List<Range> args = [];
        ParseUtil.SplitTopLevel(v[argumentsAt], ',', args);
        ReadOnlySpan<char> arguments = v[argumentsAt];

        if (name.Equals("cubic-bezier", StringComparison.Ordinal))
        {
            if (args.Count != 4)
            {
                return null;
            }

            Span<float> p = stackalloc float[4];
            for (int i = 0; i < 4; i++)
            {
                float? n = CSSValues.ParseLength(arguments[args[i]]);
                if (!n.HasValue)
                {
                    return null;
                }

                p[i] = n.Value;
            }

            if ((p[0] < 0.0f) || (p[0] > 1.0f) || (p[2] < 0.0f) || (p[2] > 1.0f))
            {
                return null;
            }

            return Easing.Bezier(p[0], p[1], p[2], p[3]);
        }

        if (name.Equals("steps", StringComparison.Ordinal))
        {
            if ((args.Count == 0) || (args.Count > 2))
            {
                return null;
            }

            float? n = CSSValues.ParseLength(arguments[args[0]]);
            if (!n.HasValue || (n.Value < 1.0f) || (n.Value != MathF.Floor(n.Value)))
            {
                return null;
            }

            StepPosition position = StepPosition.JumpEnd;
            if (args.Count == 2)
            {
                ReadOnlySpan<char> p = arguments[args[1]];
                if (p.Equals("jump-start", StringComparison.Ordinal)
                    || p.Equals("start", StringComparison.Ordinal))
                {
                    position = StepPosition.JumpStart;
                }
                else if (p.Equals("jump-end", StringComparison.Ordinal)
                    || p.Equals("end", StringComparison.Ordinal))
                {
                    position = StepPosition.JumpEnd;
                }
                else if (p.Equals("jump-none", StringComparison.Ordinal))
                {
                    position = StepPosition.JumpNone;
                }
                else if (p.Equals("jump-both", StringComparison.Ordinal))
                {
                    position = StepPosition.JumpBoth;
                }
                else
                {
                    return null;
                }
            }

            if ((position == StepPosition.JumpNone) && (n.Value < 2.0f))
            {
                return null;
            }

            return Easing.Stepped((int)n.Value, position);
        }

        return null;
    }

    /// A CSS time: `300ms` or `0.3s`, seconds out.
    public static float? ParseTime(ReadOnlySpan<char> text)
    {
        ReadOnlySpan<char> v = ParseUtil.Trim(text);

        if ((v.Length > 2) && v[^2..].Equals("ms", StringComparison.Ordinal))
        {
            float? n = CSSValues.ParseLength(v[..^2]);
            if (n.HasValue)
            {
                return n.Value / 1000.0f;
            }
        }

        if ((v.Length > 1) && (v[^1] == 's'))
        {
            float? n = CSSValues.ParseLength(v[..^1]);
            if (n.HasValue)
            {
                return n.Value;
            }
        }

        return null;
    }
}
