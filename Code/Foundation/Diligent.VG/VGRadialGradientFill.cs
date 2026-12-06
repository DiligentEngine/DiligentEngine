using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.VG;

/// A gradient outward from a centre.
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

    public float Radius { get; set; }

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
        if (Radius < 0.0001f)
        {
            return 0.0f;
        }

        return Length(position - Center) / Radius;
    }

    public Color SampleRamp(float t) =>
        ColorUtils.InterpolateStops(CollectionsMarshal.AsSpan(Stops), t);

    /// The offset from the centre over the radius. The shader takes its LENGTH, which is the
    /// parameter; doing that per pixel is what stops a curved ramp from banding.
    public Float2 GradientCoord(Float2 position, Rectangle bounds)
    {
        float radius = (Radius < 0.0001f) ? 1.0f : Radius;
        return (position - Center) / radius;
    }
}
