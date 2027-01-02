namespace Diligent.VG;

using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using static Diligent.Core.Math;

/// A gradient outward from a centre: a circle, or an ellipse when RadiusY is set.
public sealed class VGRadialGradientFill : IVGFill
{
    public VGRadialGradientFill()
    {
    }

    public VGRadialGradientFill(Float2 center, float radius)
    {
        Center = center;
        Radius = radius;
    }

    public Float2 Center { get; set; }

    /// The radius, along x for an ellipse.
    public float Radius { get; set; }

    /// The radius along y for an ellipse; 0 is a circle of Radius.
    public float RadiusY { get; set; }

    private float EffectiveRadiusY => (RadiusY > 0.0f) ? RadiusY : Radius;

    public List<GradientStop> Stops { get; } = [];

    public VGGradientSpread Spread { get; set; } = VGGradientSpread.Pad;

    public Color BaseColor => (Stops.Count == 0) ? Color.White : Stops[0].Color;

    public bool RequiresInterpolation => true;

    public VGGradientKind GradientKind => VGGradientKind.Radial;

    VGGradientSpread IVGFill.Spread => Spread;

    public void AddStop(float offset, Color color) => Stops.Add(new GradientStop(offset, color));

    public Color GetColorAt(Float2 position, Rectangle bounds) =>
        SampleRamp(ColorUtils.ApplyGradientSpread(GetParameterAt(position, bounds), Spread));

    public float GetParameterAt(Float2 position, Rectangle bounds)
    {
        if ((Radius < 0.0001f) || (EffectiveRadiusY < 0.0001f))
        {
            return 0.0f;
        }

        return Length(GradientCoord(position, bounds));
    }

    public Color SampleRamp(float t) =>
        ColorUtils.InterpolateStops(CollectionsMarshal.AsSpan(Stops), t);

    /// The offset from the centre over the radius on each axis. The shader takes its LENGTH, which
    /// is the parameter; doing that per pixel is what stops a curved ramp from banding, and scaling
    /// each axis is what makes the ring an ellipse.
    public Float2 GradientCoord(Float2 position, Rectangle bounds)
    {
        float radiusX = (Radius < 0.0001f) ? 1.0f : Radius;
        float radiusY = (EffectiveRadiusY < 0.0001f) ? 1.0f : EffectiveRadiusY;
        return new Float2((position.X - Center.X) / radiusX, (position.Y - Center.Y) / radiusY);
    }
}
