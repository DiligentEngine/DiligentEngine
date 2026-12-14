using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Physics;
using Diligent.Render;
using static Diligent.Core.Math;

namespace Diligent.Editor.Physics;

/// Wireframes for the physics shapes: what every collider bearing component draws.
public static class ColliderShapeGizmo
{
    /// Two cap spheres and four side lines, in `frame`.
    public static void DrawWireCapsule(DebugDraw dd, Float4x4 frame, float radius, float halfHeight,
        Color color)
    {
        ArgumentNullException.ThrowIfNull(dd);

        Float3 top = TransformPoint(new Float3(0, halfHeight, 0), frame);
        Float3 bottom = TransformPoint(new Float3(0, -halfHeight, 0), frame);
        dd.DrawWireSphere(top, radius, color);
        dd.DrawWireSphere(bottom, radius, color);
        foreach (Float3 o in (Float3[])[new Float3(radius, 0, 0), new Float3(-radius, 0, 0),
            new Float3(0, 0, radius), new Float3(0, 0, -radius)])
        {
            dd.DrawLine(TransformPoint(new Float3(o.X, -halfHeight, o.Z), frame),
                TransformPoint(new Float3(o.X, halfHeight, o.Z), frame), color);
        }
    }

    /// Draws the shape in the RIGID part of `world`: a primitive ignores the entity's scale, as the
    /// simulation does; a cooked outline takes it.
    public static void DrawColliderShape(in ColliderShapeDraw s, Float4x4 world, Color color,
        DebugDraw dd)
    {
        ArgumentNullException.ThrowIfNull(dd);

        if (!Decompose(world, out Float3 position, out Quaternion rotation, out Float3 scale))
        {
            return;
        }

        Float4x4 rigid = new Transform(position, rotation, new Float3(1, 1, 1)).ToMatrix();
        switch (s.Shape)
        {
            case ShapeKind.Box:
                dd.DrawTransformedBox(Float3.Zero - s.HalfExtents, s.HalfExtents, rigid, color);
                break;

            case ShapeKind.Sphere:
                dd.DrawWireSphere(position, s.Radius, color);
                break;

            case ShapeKind.Capsule:
                DrawWireCapsule(dd, rigid, s.Radius, s.HalfHeight, color);
                break;

            case ShapeKind.Plane:
            {
                float extent = (s.PlaneHalfExtent < 25.0f) ? s.PlaneHalfExtent : 25.0f;
                const int Cells = 10;
                for (int g = -Cells; g <= Cells; g++)
                {
                    float off = extent * g / Cells;
                    dd.DrawLine(TransformPoint(new Float3(off, 0, -extent), rigid),
                        TransformPoint(new Float3(off, 0, extent), rigid), color);
                    dd.DrawLine(TransformPoint(new Float3(-extent, 0, off), rigid),
                        TransformPoint(new Float3(extent, 0, off), rigid), color);
                }

                break;
            }

            case ShapeKind.Heightfield:
                if (s.Heightfield != null)
                {
                    Float2 ws = s.Heightfield.WorldSize;
                    dd.DrawTransformedBox(
                        new Float3(-ws.X * 0.5f, s.Heightfield.MinY, -ws.Y * 0.5f),
                        new Float3(ws.X * 0.5f, s.Heightfield.MaxY, ws.Y * 0.5f), rigid, color);
                }

                break;

            case ShapeKind.Cooked:
                if (s.Cooked != null)
                {
                    Float4x4 shapeMatrix = new Transform(position, rotation, scale).ToMatrix();
                    List<Float3> outline = s.Cooked.Outline;
                    for (int t = 0; (t + 2) < outline.Count; t += 3)
                    {
                        Float3 a = TransformPoint(outline[t + 0], shapeMatrix);
                        Float3 b = TransformPoint(outline[t + 1], shapeMatrix);
                        Float3 d = TransformPoint(outline[t + 2], shapeMatrix);
                        dd.DrawLine(a, b, color);
                        dd.DrawLine(b, d, color);
                        dd.DrawLine(d, a, color);
                    }
                }

                break;

            default:
                break;
        }
    }
}
