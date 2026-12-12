using System;
using Diligent.Core;
using Diligent.Engine.Render;
using Diligent.Engine.Spline;
using Diligent.Scenes;
using Diligent.Spline;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// The curve, sampled per segment, and a sphere at every control point.
public sealed class SplineGizmoRenderer : IGizmoRenderer
{
    public Type ComponentType => typeof(SplineComponent);

    public void Draw(object component, EntityHandle owner, GizmoContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        SplineComponent spline = (SplineComponent)component;
        SplineCurve? curve = spline.Curve;
        if (curve == null)
        {
            return;
        }

        Float4x4 world = ctx.Scene!.GetWorldMatrix(owner);
        Color curveColor = new Color(0.35f, 0.85f, 1.0f, 1.0f);
        uint segments = curve.SegmentCount;
        if (segments > 0)
        {
            uint steps = segments * SplineCurve.SamplesPerSegment;
            Float3 previous = TransformPoint(curve.Evaluate(0.0f), world);
            for (uint i = 1; i <= steps; i++)
            {
                float t = curve.MaxT * i / steps;
                Float3 position = TransformPoint(curve.Evaluate(t), world);
                ctx.Debug!.DrawLine(previous, position, curveColor);
                previous = position;
            }
        }

        foreach (SplinePoint point in curve.Points)
        {
            ctx.Debug!.DrawWireSphere(TransformPoint(point.Position, world), 0.1f,
                new Color(1.0f, 0.85f, 0.2f, 1.0f), 12);
        }
    }
}
