using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.VG;

/// Common shapes, emitted into a path builder.
public static class ShapeBuilder
{
    /// The control point offset that makes a cubic match a QUARTER circle. There is no exact cubic
    /// for a circular arc; this is the value that minimises the error.
    private const float QuarterArcK = 0.5522847498f;

    /// A rounded rectangle, clockwise from just past the top left corner.
    ///
    /// Each radius is CLAMPED to half the smaller side. Two radii that together exceed a side
    /// would otherwise cross, producing a shape that folds through itself.
    public static void BuildRoundedRect(Rectangle rect, CornerRadii radii, PathBuilder builder)
    {
        float maxRadius = Min(rect.Width, rect.Height) * 0.5f;
        float topLeft = Min(radii.TopLeft, maxRadius);
        float topRight = Min(radii.TopRight, maxRadius);
        float bottomRight = Min(radii.BottomRight, maxRadius);
        float bottomLeft = Min(radii.BottomLeft, maxRadius);

        float x = rect.X;
        float y = rect.Y;
        float w = rect.Width;
        float h = rect.Height;

        builder.MoveTo(x + topLeft, y);

        builder.LineTo(x + w - topRight, y);
        if (topRight > 0.0f)
        {
            ArcCorner(builder, x + w - topRight, y + topRight, topRight, -HalfPi, 0.0f);
        }

        builder.LineTo(x + w, y + h - bottomRight);
        if (bottomRight > 0.0f)
        {
            ArcCorner(builder, x + w - bottomRight, y + h - bottomRight, bottomRight, 0.0f,
                HalfPi);
        }

        builder.LineTo(x + bottomLeft, y + h);
        if (bottomLeft > 0.0f)
        {
            ArcCorner(builder, x + bottomLeft, y + h - bottomLeft, bottomLeft, HalfPi, Pi);
        }

        builder.LineTo(x, y + topLeft);
        if (topLeft > 0.0f)
        {
            ArcCorner(builder, x + topLeft, y + topLeft, topLeft, Pi, Pi * 1.5f);
        }

        builder.Close();
    }

    public static void BuildCircle(Float2 center, float radius, PathBuilder builder) =>
        BuildEllipse(center, radius, radius, builder);

    /// Four cubics, one per quadrant.
    public static void BuildEllipse(Float2 center, float rx, float ry, PathBuilder builder)
    {
        float kx = rx * QuarterArcK;
        float ky = ry * QuarterArcK;
        float cx = center.X;
        float cy = center.Y;

        builder.MoveTo(cx + rx, cy);
        builder.CubicTo(cx + rx, cy + ky, cx + kx, cy + ry, cx, cy + ry);
        builder.CubicTo(cx - kx, cy + ry, cx - rx, cy + ky, cx - rx, cy);
        builder.CubicTo(cx - rx, cy - ky, cx - kx, cy - ry, cx, cy - ry);
        builder.CubicTo(cx + kx, cy - ry, cx + rx, cy - ky, cx + rx, cy);
        builder.Close();
    }

    /// A regular polygon, starting at the TOP: an even sided one then rests on a flat side, which
    /// is what people expect of a hexagon.
    ///
    /// Fewer than three sides is not a polygon, and emits nothing rather than a degenerate shape
    /// the tessellator would have to reject later.
    public static void BuildRegularPolygon(Float2 center, float radius, int sides,
        PathBuilder builder)
    {
        if (sides < 3)
        {
            return;
        }

        float angleStep = TwoPi / sides;
        const float StartAngle = -HalfPi;

        for (int i = 0; i < sides; i++)
        {
            float angle = StartAngle + (angleStep * i);
            float x = center.X + (Cos(angle) * radius);
            float y = center.Y + (Sin(angle) * radius);

            if (i == 0)
            {
                builder.MoveTo(x, y);
            }
            else
            {
                builder.LineTo(x, y);
            }
        }

        builder.Close();
    }

    /// A star: twice as many vertices as points, alternating between the two radii.
    public static void BuildStar(Float2 center, float outerRadius, float innerRadius, int points,
        PathBuilder builder)
    {
        if (points < 3)
        {
            return;
        }

        int totalPoints = points * 2;
        float angleStep = TwoPi / totalPoints;
        const float StartAngle = -HalfPi;

        for (int i = 0; i < totalPoints; i++)
        {
            float angle = StartAngle + (angleStep * i);
            float radius = ((i % 2) == 0) ? outerRadius : innerRadius;
            float x = center.X + (Cos(angle) * radius);
            float y = center.Y + (Sin(angle) * radius);

            if (i == 0)
            {
                builder.MoveTo(x, y);
            }
            else
            {
                builder.LineTo(x, y);
            }
        }

        builder.Close();
    }

    /// One corner arc as a cubic. The same construction the arc converter uses, kept here rather
    /// than routed through it because a corner is always a quarter turn and needs none of the
    /// endpoint parameterisation.
    private static void ArcCorner(PathBuilder builder, float cx, float cy, float radius,
        float startAngle, float endAngle)
    {
        float sweep = endAngle - startAngle;
        float half = sweep * 0.5f;
        float alpha = Sin(sweep) * (Sqrt(4.0f + (3.0f * Tan(half) * Tan(half))) - 1.0f) / 3.0f;

        float cosStart = Cos(startAngle);
        float sinStart = Sin(startAngle);
        float cosEnd = Cos(endAngle);
        float sinEnd = Sin(endAngle);

        float x0 = cx + (cosStart * radius);
        float y0 = cy + (sinStart * radius);
        float x3 = cx + (cosEnd * radius);
        float y3 = cy + (sinEnd * radius);

        // The tangents at each end, which the control points travel along.
        float dx0 = -sinStart * radius;
        float dy0 = cosStart * radius;
        float dx3 = -sinEnd * radius;
        float dy3 = cosEnd * radius;

        builder.CubicTo(x0 + (alpha * dx0), y0 + (alpha * dy0), x3 - (alpha * dx3),
            y3 - (alpha * dy3), x3, y3);
    }
}
