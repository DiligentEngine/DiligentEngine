using System;

namespace Diligent.GUI;

/// The value of a slider, a scroll bar, a progress bar or a number field, after Godot's Range: a
/// value between a minimum and a maximum, snapped to a step, a page (a scroll bar's visible
/// part, PageShown: the value goes no further than the maximum less it; a slider's and a number
/// field's page-key step), optionally exponential (its place along the track by logarithm, for a
/// frequency or a zoom) and optionally allowed past either end (a number field typed beyond its
/// range). The controls derive from RangeWidget, which holds one and reflects its properties (so
/// a progress bar carries a page it hides).
public struct RangeValue : IEquatable<RangeValue>
{
    public double Min = 0.0;
    public double Max = 1.0;

    /// What the value snaps to, from Min; 0: continuous.
    public double Step = 0.0;

    /// A scroll bar's visible part; a page key's step elsewhere (0: a tenth).
    public double Page = 0.0;

    public double Value = 0.0;

    /// Its place along the track by logarithm (with Min above 0).
    public bool Exponential = false;

    public bool AllowGreater = false;
    public bool AllowLesser = false;

    /// The page is a visible part (a scroll bar's), not just a key's step.
    public bool PageShown = false;

    public RangeValue()
    {
    }

    /// The largest value: the maximum, less the page when the page is shown past it.
    public readonly double Upper => System.Math.Max(Min, PageShown ? Max - Page : Max);

    /// Where the value lies along [Min, Upper], 0 to 1 (by logarithm when exponential).
    public readonly double Ratio => RatioOf(Value);

    /// An arrow key's step: the step, else a twentieth of the range.
    public readonly double KeyStep => (Step > 0.0) ? Step : ((Max - Min) / 20.0);

    /// A page key's step: the page, else a tenth of the range (never less than a key step).
    public readonly double PageStep =>
        System.Math.Max((Page > 0.0) ? Page : ((Max - Min) / 10.0), KeyStep);

    /// How many decimals the step shows (0.25: 2; 1: 0; continuous: 3).
    public readonly int Decimals
    {
        get
        {
            if (Step <= 0.0)
            {
                return 3;
            }

            // Whole once within a float's precision of a whole number: a step read from a float
            // (0.1f is 0.100000001) shows its own decimals, not eight.
            int decimals = 0;
            double s = Step;
            while ((decimals < 8)
                && (System.Math.Abs(s - RoundHalfAway(s))
                    > 1e-6 * System.Math.Max(1.0, System.Math.Abs(s))))
            {
                s *= 10.0;
                decimals++;
            }

            return decimals;
        }
    }

    private readonly bool UsesLog => Exponential && (Min > 0.0);

    public static bool operator ==(RangeValue a, RangeValue b) =>
        (a.Min == b.Min) && (a.Max == b.Max) && (a.Step == b.Step) && (a.Page == b.Page)
        && (a.Value == b.Value) && (a.Exponential == b.Exponential)
        && (a.AllowGreater == b.AllowGreater) && (a.AllowLesser == b.AllowLesser)
        && (a.PageShown == b.PageShown);

    public static bool operator !=(RangeValue a, RangeValue b) => !(a == b);

    /// `v` as the range takes it: snapped to the step, kept within the range unless allowed past
    /// it.
    public readonly double Constrain(double v)
    {
        double result = v;
        if (Step > 0.0)
        {
            // Snapped, then rounded to the step's decimals: a step that came from a float (0.1f is
            // 0.100000001) would otherwise leave its error in the value (12 snapped to it is
            // 12.0000001788).
            result = Min + (RoundHalfAway((result - Min) / Step) * Step);
            double scale = 1.0;
            for (int d = Decimals; d > 0; d--)
            {
                scale *= 10.0;
            }

            result = RoundHalfAway(result * scale) / scale;
        }

        if (!AllowGreater)
        {
            result = System.Math.Min(result, Upper);
        }

        if (!AllowLesser)
        {
            result = System.Math.Max(result, Min);
        }

        return result;
    }

    public readonly double RatioOf(double v)
    {
        double lo = Min;
        double hi = Upper;
        if (hi <= lo)
        {
            return 0.0;
        }

        if (UsesLog)
        {
            // Through float, as the C++ is: MathF rather than Math, so the logarithms carry the
            // same precision the Beef's `Math.Log` over a float gave and a ratio lands on the same
            // pixel.
            double l = MathF.Log((float)lo);
            double h = MathF.Log((float)hi);
            double x = MathF.Log((float)System.Math.Max(v, lo));
            return Clamp01((x - l) / (h - l));
        }

        return Clamp01((v - lo) / (hi - lo));
    }

    /// The value at `ratio` along [Min, Upper] (not yet snapped: Constrain does).
    public readonly double FromRatio(double ratio)
    {
        double lo = Min;
        double hi = Upper;
        double r = Clamp01(ratio);
        if (UsesLog)
        {
            double l = MathF.Log((float)lo);
            double h = MathF.Log((float)hi);
            return MathF.Exp((float)(l + ((h - l) * r)));
        }

        return lo + ((hi - lo) * r);
    }

    public readonly bool Equals(RangeValue other) => this == other;

    public override readonly bool Equals(object? obj) => (obj is RangeValue other) && Equals(other);

    public override readonly int GetHashCode()
    {
        HashCode hash = default;
        hash.Add(Min);
        hash.Add(Max);
        hash.Add(Step);
        hash.Add(Page);
        hash.Add(Value);
        hash.Add(Exponential);
        hash.Add(AllowGreater);
        hash.Add(AllowLesser);
        hash.Add(PageShown);
        return hash.ToHashCode();
    }

    private static double Clamp01(double r) => (r < 0.0) ? 0.0 : ((r > 1.0) ? 1.0 : r);

    private static double RoundHalfAway(double x) => (long)((x < 0.0) ? (x - 0.5) : (x + 0.5));
}
