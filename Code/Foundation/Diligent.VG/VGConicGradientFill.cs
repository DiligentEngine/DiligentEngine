using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.VG;

/// A gradient sweeping around a centre.
///
/// It wraps inherently, so it has no spread method: every angle is already inside one turn.
public sealed class VGConicGradientFill : IVGFill
{
    public VGConicGradientFill()
    {
    }

    public VGConicGradientFill(Float2 center, float startAngle = 0.0f)
    {
        Center = center;
        StartAngle = startAngle;
    }

    public Float2 Center { get; set; }

    /// In radians.
    public float StartAngle { get; set; }

    public List<GradientStop> Stops { get; } = [];

    public Color BaseColor => (Stops.Count == 0) ? Color.White : Stops[0].Color;

    public bool RequiresInterpolation => true;

    public VGGradientKind GradientKind => VGGradientKind.Conic;

    public void AddStop(float offset, Color color) => Stops.Add(new GradientStop(offset, color));

    /// Padded rather than wrapped, which costs nothing: the parameter is an angle over a full turn
    /// and is already inside zero to one by construction.
    public Color GetColorAt(Float2 position, Rectangle bounds) => SampleRamp(
        ColorUtils.ApplyGradientSpread(GetParameterAt(position, bounds), VGGradientSpread.Pad));

    public float GetParameterAt(Float2 position, Rectangle bounds)
    {
        float angle = Atan2(position.Y - Center.Y, position.X - Center.X) - StartAngle;

        // Into one full turn. A loop rather than a modulo because the angle is at most one turn
        // out either way, and the loop keeps the sign handling obvious.
        while (angle < 0.0f)
        {
            angle += TwoPi;
        }

        while (angle >= TwoPi)
        {
            angle -= TwoPi;
        }

        return angle / TwoPi;
    }

    public Color SampleRamp(float t) =>
        ColorUtils.InterpolateStops(CollectionsMarshal.AsSpan(Stops), t);

    /// The offset from the centre, rotated BACK by the start angle, so the shader's own angle
    /// measurement starts where this fill says it does.
    public Float2 GradientCoord(Float2 position, Rectangle bounds)
    {
        Float2 d = position - Center;
        float c = Cos(-StartAngle);
        float s = Sin(-StartAngle);
        return new Float2((d.X * c) - (d.Y * s), (d.X * s) + (d.Y * c));
    }
}
