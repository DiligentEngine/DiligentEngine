using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.VG;

/// A gradient along the line between two points.
///
/// Its parameter is AFFINE, which is why it needs no per pixel shader: interpolating it across a
/// triangle gives exactly the right answer.
public sealed class VGLinearGradientFill : IVGFill
{
    public VGLinearGradientFill()
    {
    }

    public VGLinearGradientFill(Float2 startPoint, Float2 endPoint)
    {
        StartPoint = startPoint;
        EndPoint = endPoint;
    }

    public Float2 StartPoint { get; set; }

    public Float2 EndPoint { get; set; }

    public List<GradientStop> Stops { get; } = [];

    public VGGradientSpread Spread { get; set; } = VGGradientSpread.Pad;

    public Color BaseColor => (Stops.Count == 0) ? Color.White : Stops[0].Color;

    public bool RequiresInterpolation => true;

    public VGGradientKind GradientKind => VGGradientKind.Linear;

    /// Explicitly implemented, as the Beef did, because the spread is also a settable member of
    /// this type's own and C# will not have both under one name any other way.
    VGGradientSpread IVGFill.Spread => Spread;

    public void AddStop(float offset, Color color) => Stops.Add(new GradientStop(offset, color));

    public Color GetColorAt(Float2 position, Rectangle bounds) =>
        SampleRamp(ColorUtils.ApplyGradientSpread(GetParameterAt(position, bounds), Spread));

    /// The projection of the point onto the gradient line, normalised by its length.
    public float GetParameterAt(Float2 position, Rectangle bounds)
    {
        Float2 direction = EndPoint - StartPoint;
        float lengthSquared = (direction.X * direction.X) + (direction.Y * direction.Y);

        // A degenerate gradient is one colour rather than a division by zero.
        if (lengthSquared < 0.0001f)
        {
            return 0.0f;
        }

        Float2 toPoint = position - StartPoint;
        return ((toPoint.X * direction.X) + (toPoint.Y * direction.Y)) / lengthSquared;
    }

    public Color SampleRamp(float t) =>
        ColorUtils.InterpolateStops(CollectionsMarshal.AsSpan(Stops), t);

    public Float2 GradientCoord(Float2 position, Rectangle bounds) => Float2.Zero;
}
