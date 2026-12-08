using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

using static Diligent.Core.Math;

namespace Diligent.Render;

/// Immediate mode debug drawing.
///
/// Game code accumulates world space lines, triangles and wireframes, and screen or world anchored
/// text, over a frame; the debug passes then flush the lot. ONE ACCUMULATOR per source: a global one
/// drawn in every view, and one per scene drawn only when that scene renders, which is what keeps
/// two scenes side by side from bleeding into each other.
///
/// Every three dimensional method takes an overlay flag: false is depth tested, true is drawn over
/// everything. Immediate mode, so it is cleared once per frame. Colours are 0..1 sRGB, as entered
/// everywhere; the debug shaders decode them.
public sealed class DebugDraw
{
    private readonly List<DebugVertex> m_lines = [];
    private readonly List<DebugVertex> m_overlayLines = [];
    private readonly List<DebugVertex> m_triangles = [];
    private readonly List<DebugVertex> m_overlayTriangles = [];
    private readonly List<Debug2DCommand> m_commands2D = [];
    private readonly List<Debug3DTextCommand> m_textCommands3D = [];
    private readonly List<byte> m_textChars = [];

    private GridPlaneDesc m_grid = new GridPlaneDesc();
    private bool m_hasGrid;

    public ReadOnlySpan<DebugVertex> LineVertices => CollectionsMarshal.AsSpan(m_lines);

    public ReadOnlySpan<DebugVertex> OverlayLineVertices =>
        CollectionsMarshal.AsSpan(m_overlayLines);

    public ReadOnlySpan<DebugVertex> TriangleVertices => CollectionsMarshal.AsSpan(m_triangles);

    public ReadOnlySpan<DebugVertex> OverlayTriangleVertices =>
        CollectionsMarshal.AsSpan(m_overlayTriangles);

    public ReadOnlySpan<Debug2DCommand> Commands2D => CollectionsMarshal.AsSpan(m_commands2D);

    public ReadOnlySpan<Debug3DTextCommand> TextCommands3D =>
        CollectionsMarshal.AsSpan(m_textCommands3D);

    public ReadOnlySpan<byte> TextChars => CollectionsMarshal.AsSpan(m_textChars);

    public bool HasAnyDraws => (m_lines.Count != 0) || (m_overlayLines.Count != 0)
        || (m_triangles.Count != 0) || (m_overlayTriangles.Count != 0)
        || (m_commands2D.Count != 0) || (m_textCommands3D.Count != 0) || m_hasGrid;

    /// The shader grid this list asked for this frame, if any: one per list, the last wins.
    public GridPlaneDesc? GridPlane => m_hasGrid ? m_grid : null;

    /// Packs a colour with RED in the LOW byte, which is what a normalised byte vertex attribute
    /// reads as the first component. NOT the same order as the colour's own packing, which puts red
    /// highest.
    public static uint PackColor(Color color)
    {
        static uint ByteOf(float x) => (uint)((Clamp(x, 0.0f, 1.0f) * 255.0f) + 0.5f);

        return ByteOf(color.R) | (ByteOf(color.G) << 8) | (ByteOf(color.B) << 16)
            | (ByteOf(color.A) << 24);
    }

    /// Transforms a point and DIVIDES BY W, which the affine transform in Core does not: a frustum's
    /// corners come from an inverse view projection, where the divide is the whole point.
    public static Float3 ProjectPoint(Float4x4 m, Float3 p)
    {
        float x = (p.X * m.M[0][0]) + (p.Y * m.M[1][0]) + (p.Z * m.M[2][0]) + m.M[3][0];
        float y = (p.X * m.M[0][1]) + (p.Y * m.M[1][1]) + (p.Z * m.M[2][1]) + m.M[3][1];
        float z = (p.X * m.M[0][2]) + (p.Y * m.M[1][2]) + (p.Z * m.M[2][2]) + m.M[3][2];
        float w = (p.X * m.M[0][3]) + (p.Y * m.M[1][3]) + (p.Z * m.M[2][3]) + m.M[3][3];
        float inverseW = (w != 0.0f) ? (1.0f / w) : 1.0f;
        return new Float3(x * inverseW, y * inverseW, z * inverseW);
    }

    /// The pixel x a 2D text command starts at.
    ///
    /// A left aligned command stores its x directly; DrawScreenTextRight stores -(margin + 1), and
    /// its left edge is the viewport width less the margin less the text's width in glyph cells.
    /// The LIST cannot resolve that, not knowing the viewport, so the pass does it at draw time
    /// through here.
    public static float ResolveScreenTextX(float storedX, int textLength, float glyphWidth,
        uint viewportWidth)
    {
        if (storedX >= 0.0f)
        {
            return storedX;
        }

        float margin = -storedX - 1.0f;
        return viewportWidth - margin - (textLength * glyphWidth);
    }

    /// The four corners of a 2D line drawn `thickness` pixels wide from `a` to `b`: the segment
    /// widened half the thickness to each side, in the order a-left, b-left, b-right, a-right (two
    /// triangles: 0 1 2 and 0 2 3). A zero length line widens along X.
    ///
    /// Takes a span where the Beef took `ref Float2[4]`: a fixed size array is not a parameter type
    /// in C#, and a span says the same thing while accepting an array, a stack buffer or a slice.
    public static void ScreenLineQuad(Float2 a, Float2 b, float thickness, Span<Float2> outCorners)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(outCorners.Length, 4);

        float dx = b.X - a.X;
        float dy = b.Y - a.Y;
        float lengthSq = (dx * dx) + (dy * dy);
        if (lengthSq <= 1.0e-12f)
        {
            dx = 1.0f;
            dy = 0.0f;
        }
        else
        {
            float inverse = 1.0f / Sqrt(lengthSq);
            dx *= inverse;
            dy *= inverse;
        }

        float half = 0.5f * thickness;

        // The perpendicular, half a thickness long.
        float sideX = -dy * half;
        float sideY = dx * half;
        outCorners[0] = new Float2(a.X + sideX, a.Y + sideY);
        outCorners[1] = new Float2(b.X + sideX, b.Y + sideY);
        outCorners[2] = new Float2(b.X - sideX, b.Y - sideY);
        outCorners[3] = new Float2(a.X - sideX, a.Y - sideY);
    }

    /// Drops everything accumulated. Once per frame, by the renderer.
    public void Clear()
    {
        m_lines.Clear();
        m_overlayLines.Clear();
        m_triangles.Clear();
        m_overlayTriangles.Clear();
        m_commands2D.Clear();
        m_textCommands3D.Clear();
        m_textChars.Clear();
        m_hasGrid = false;
    }

    /// A grid on a plane drawn by a shader: anti-aliased, fading, stepping with the camera
    /// (GridPlaneDesc). One per list per frame.
    public void DrawGridPlane(GridPlaneDesc grid)
    {
        m_grid = grid;
        m_hasGrid = true;
    }

    public void DrawLine(Float3 from, Float3 to, Color color, bool overlay = false)
    {
        List<DebugVertex> list = overlay ? m_overlayLines : m_lines;
        uint packed = PackColor(color);
        list.Add(new DebugVertex(from, packed));
        list.Add(new DebugVertex(to, packed));
    }

    public void DrawLineOverlay(Float3 from, Float3 to, Color color) =>
        DrawLine(from, to, color, true);

    public void DrawRay(Float3 origin, Float3 direction, Color color, bool overlay = false) =>
        DrawLine(origin, origin + direction, color, overlay);

    public void DrawTriangle(Float3 v0, Float3 v1, Float3 v2, Color color, bool overlay = false)
    {
        List<DebugVertex> list = overlay ? m_overlayTriangles : m_triangles;
        uint packed = PackColor(color);
        list.Add(new DebugVertex(v0, packed));
        list.Add(new DebugVertex(v1, packed));
        list.Add(new DebugVertex(v2, packed));
    }

    public void DrawQuad(Float3 v0, Float3 v1, Float3 v2, Float3 v3, Color color,
        bool overlay = false)
    {
        DrawTriangle(v0, v1, v2, color, overlay);
        DrawTriangle(v0, v2, v3, color, overlay);
    }

    public void DrawFilledBox(Float3 min, Float3 max, Color color, bool overlay = false)
    {
        Float3 v0 = new Float3(min.X, min.Y, min.Z);
        Float3 v1 = new Float3(max.X, min.Y, min.Z);
        Float3 v2 = new Float3(max.X, min.Y, max.Z);
        Float3 v3 = new Float3(min.X, min.Y, max.Z);
        Float3 v4 = new Float3(min.X, max.Y, min.Z);
        Float3 v5 = new Float3(max.X, max.Y, min.Z);
        Float3 v6 = new Float3(max.X, max.Y, max.Z);
        Float3 v7 = new Float3(min.X, max.Y, max.Z);

        DrawQuad(v0, v1, v2, v3, color, overlay);
        DrawQuad(v4, v7, v6, v5, color, overlay);
        DrawQuad(v0, v4, v5, v1, color, overlay);
        DrawQuad(v2, v6, v7, v3, color, overlay);
        DrawQuad(v0, v3, v7, v4, color, overlay);
        DrawQuad(v1, v5, v6, v2, color, overlay);
    }

    public void DrawFilledBoxCenter(Float3 center, Float3 halfExtents, Color color,
        bool overlay = false) =>
        DrawFilledBox(center - halfExtents, center + halfExtents, color, overlay);

    public void DrawWireBox(Float3 min, Float3 max, Color color, bool overlay = false)
    {
        Float3 c000 = new Float3(min.X, min.Y, min.Z);
        Float3 c100 = new Float3(max.X, min.Y, min.Z);
        Float3 c010 = new Float3(min.X, max.Y, min.Z);
        Float3 c110 = new Float3(max.X, max.Y, min.Z);
        Float3 c001 = new Float3(min.X, min.Y, max.Z);
        Float3 c101 = new Float3(max.X, min.Y, max.Z);
        Float3 c011 = new Float3(min.X, max.Y, max.Z);
        Float3 c111 = new Float3(max.X, max.Y, max.Z);

        DrawLine(c000, c100, color, overlay);
        DrawLine(c100, c101, color, overlay);
        DrawLine(c101, c001, color, overlay);
        DrawLine(c001, c000, color, overlay);
        DrawLine(c010, c110, color, overlay);
        DrawLine(c110, c111, color, overlay);
        DrawLine(c111, c011, color, overlay);
        DrawLine(c011, c010, color, overlay);
        DrawLine(c000, c010, color, overlay);
        DrawLine(c100, c110, color, overlay);
        DrawLine(c101, c111, color, overlay);
        DrawLine(c001, c011, color, overlay);
    }

    public void DrawWireBoxCenter(Float3 center, Float3 halfExtents, Color color,
        bool overlay = false) =>
        DrawWireBox(center - halfExtents, center + halfExtents, color, overlay);

    /// A local box carried through a world transform, which is to say an oriented one.
    public void DrawTransformedBox(Float3 min, Float3 max, Float4x4 world, Color color,
        bool overlay = false)
    {
        Span<Float3> corners =
        [
            ProjectPoint(world, new Float3(min.X, min.Y, min.Z)),
            ProjectPoint(world, new Float3(max.X, min.Y, min.Z)),
            ProjectPoint(world, new Float3(min.X, max.Y, min.Z)),
            ProjectPoint(world, new Float3(max.X, max.Y, min.Z)),
            ProjectPoint(world, new Float3(min.X, min.Y, max.Z)),
            ProjectPoint(world, new Float3(max.X, min.Y, max.Z)),
            ProjectPoint(world, new Float3(min.X, max.Y, max.Z)),
            ProjectPoint(world, new Float3(max.X, max.Y, max.Z)),
        ];

        DrawLine(corners[0], corners[1], color, overlay);
        DrawLine(corners[1], corners[5], color, overlay);
        DrawLine(corners[5], corners[4], color, overlay);
        DrawLine(corners[4], corners[0], color, overlay);
        DrawLine(corners[2], corners[3], color, overlay);
        DrawLine(corners[3], corners[7], color, overlay);
        DrawLine(corners[7], corners[6], color, overlay);
        DrawLine(corners[6], corners[2], color, overlay);
        DrawLine(corners[0], corners[2], color, overlay);
        DrawLine(corners[1], corners[3], color, overlay);
        DrawLine(corners[5], corners[7], color, overlay);
        DrawLine(corners[4], corners[6], color, overlay);
    }

    public void DrawCircle(Float3 center, Float3 u, Float3 v, float radius, Color color,
        int segments = 32, bool overlay = false)
    {
        Float3 uAxis = Normalized(u);
        Float3 vAxis = Normalized(v);
        Float3 previous = center + (uAxis * radius);

        for (int i = 1; i <= segments; i++)
        {
            float t = i / (float)segments * Pi * 2.0f;
            Float3 point = center + (uAxis * (radius * Cos(t))) + (vAxis * (radius * Sin(t)));
            DrawLine(previous, point, color, overlay);
            previous = point;
        }
    }

    public void DrawCircleNormal(Float3 center, float radius, Float3 normal, Color color,
        int segments = 32, bool overlay = false)
    {
        Float3 up = (Abs(normal.Y) < 0.99f) ? new Float3(0, 1, 0) : new Float3(1, 0, 0);
        Float3 right = Normalized(Cross(up, normal));
        Float3 forward = Cross(normal, right);
        DrawCircle(center, right, forward, radius, color, segments, overlay);
    }

    public void DrawWireSphere(Float3 center, float radius, Color color, int segments = 24,
        bool overlay = false)
    {
        DrawCircle(center, new Float3(1, 0, 0), new Float3(0, 1, 0), radius, color, segments,
            overlay);
        DrawCircle(center, new Float3(0, 1, 0), new Float3(0, 0, 1), radius, color, segments,
            overlay);
        DrawCircle(center, new Float3(1, 0, 0), new Float3(0, 0, 1), radius, color, segments,
            overlay);
    }

    public void DrawWireSphere(BoundingSphere sphere, Color color, int segments = 24,
        bool overlay = false) =>
        DrawWireSphere(sphere.Center, sphere.Radius, color, segments, overlay);

    public void DrawWireSphereOverlay(Float3 center, float radius, Color color,
        int segments = 24) =>
        DrawWireSphere(center, radius, color, segments, true);

    public void DrawCircleOverlay(Float3 center, Float3 u, Float3 v, float radius, Color color,
        int segments = 32) =>
        DrawCircle(center, u, v, radius, color, segments, true);

    /// A cylinder body between two hemisphere caps.
    public void DrawCapsule(Float3 center, float radius, float height, Color color,
        int segments = 16, bool overlay = false)
    {
        float halfHeight = (height * 0.5f) - radius;
        Float3 top = center + new Float3(0, halfHeight, 0);
        Float3 bottom = center - new Float3(0, halfHeight, 0);
        float step = Pi * 2.0f / segments;

        // The vertical lines, and the two end circles.
        for (int i = 0; i < segments; i++)
        {
            float a0 = i * step;
            float a1 = (i + 1) * step;
            Float3 o0 = new Float3(Cos(a0) * radius, 0, Sin(a0) * radius);
            Float3 o1 = new Float3(Cos(a1) * radius, 0, Sin(a1) * radius);
            DrawLine(top + o0, bottom + o0, color, overlay);
            DrawLine(top + o0, top + o1, color, overlay);
            DrawLine(bottom + o0, bottom + o1, color, overlay);
        }

        // The caps' arcs, in both vertical planes at each end.
        int halfSegments = segments / 2;
        float halfStep = Pi / halfSegments;
        for (int i = 0; i < halfSegments; i++)
        {
            float a0 = i * halfStep;
            float a1 = (i + 1) * halfStep;
            DrawLine(top + new Float3(Sin(a0) * radius, Cos(a0) * radius, 0),
                top + new Float3(Sin(a1) * radius, Cos(a1) * radius, 0), color, overlay);
            DrawLine(top + new Float3(0, Cos(a0) * radius, Sin(a0) * radius),
                top + new Float3(0, Cos(a1) * radius, Sin(a1) * radius), color, overlay);
            DrawLine(bottom + new Float3(Sin(a0) * radius, -Cos(a0) * radius, 0),
                bottom + new Float3(Sin(a1) * radius, -Cos(a1) * radius, 0), color, overlay);
            DrawLine(bottom + new Float3(0, -Cos(a0) * radius, Sin(a0) * radius),
                bottom + new Float3(0, -Cos(a1) * radius, Sin(a1) * radius), color, overlay);
        }
    }

    /// A transform's world axes, red, green then blue. The ROWS are the basis, this being the row
    /// vector convention.
    public void DrawAxis(Float4x4 transform, float size = 1.0f, bool overlay = false)
    {
        Float3 origin = new Float3(transform.M[3][0], transform.M[3][1], transform.M[3][2]);
        Float3 x = new Float3(transform.M[0][0], transform.M[0][1], transform.M[0][2]);
        Float3 y = new Float3(transform.M[1][0], transform.M[1][1], transform.M[1][2]);
        Float3 z = new Float3(transform.M[2][0], transform.M[2][1], transform.M[2][2]);

        DrawLine(origin, origin + (x * size), new Color(1, 0, 0, 1), overlay);
        DrawLine(origin, origin + (y * size), new Color(0, 1, 0, 1), overlay);
        DrawLine(origin, origin + (z * size), new Color(0, 0, 1, 1), overlay);
    }

    public void DrawCross(Float3 center, float size, Color color, bool overlay = false)
    {
        float half = size * 0.5f;
        DrawLine(center - new Float3(half, 0, 0), center + new Float3(half, 0, 0), color, overlay);
        DrawLine(center - new Float3(0, half, 0), center + new Float3(0, half, 0), color, overlay);
        DrawLine(center - new Float3(0, 0, half), center + new Float3(0, 0, half), color, overlay);
    }

    public void DrawArrow(Float3 start, Float3 end, Color color, float headSize = 0.1f,
        bool overlay = false)
    {
        DrawLine(start, end, color, overlay);

        Float3 direction = Normalized(end - start);
        Float3 perpendicular1 = Normalized(Cross(direction,
            (Abs(direction.Y) < 0.99f) ? new Float3(0, 1, 0) : new Float3(1, 0, 0)));
        Float3 perpendicular2 = Cross(direction, perpendicular1);
        Float3 headBase = end - (direction * headSize);
        float halfHead = headSize * 0.5f;

        DrawLine(end, headBase + (perpendicular1 * halfHead), color, overlay);
        DrawLine(end, headBase - (perpendicular1 * halfHead), color, overlay);
        DrawLine(end, headBase + (perpendicular2 * halfHead), color, overlay);
        DrawLine(end, headBase - (perpendicular2 * halfHead), color, overlay);
    }

    public void DrawGrid(Float3 center, float size, int divisions, Color color,
        bool overlay = false)
    {
        float half = size * 0.5f;
        float step = size / divisions;

        for (int i = 0; i <= divisions; i++)
        {
            float t = (i * step) - half;
            DrawLine(center + new Float3(-half, 0, t), center + new Float3(half, 0, t), color,
                overlay);
            DrawLine(center + new Float3(t, 0, -half), center + new Float3(t, 0, half), color,
                overlay);
        }
    }

    public void DrawCylinder(Float3 center, float radius, float height, Color color,
        int segments = 16, bool overlay = false)
    {
        float halfHeight = height * 0.5f;
        float step = Pi * 2.0f / segments;
        Float3 top = center + new Float3(0, halfHeight, 0);
        Float3 bottom = center - new Float3(0, halfHeight, 0);

        for (int i = 0; i < segments; i++)
        {
            float a0 = i * step;
            float a1 = (i + 1) * step;
            Float3 o0 = new Float3(Cos(a0) * radius, 0, Sin(a0) * radius);
            Float3 o1 = new Float3(Cos(a1) * radius, 0, Sin(a1) * radius);
            DrawLine(top + o0, bottom + o0, color, overlay);
            DrawLine(top + o0, top + o1, color, overlay);
            DrawLine(bottom + o0, bottom + o1, color, overlay);
        }
    }

    public void DrawCone(Float3 apex, Float3 direction, float length, float angle, Color color,
        int segments = 16, bool overlay = false)
    {
        Float3 axis = Normalized(direction);
        Float3 baseCenter = apex + (axis * length);
        float radius = length * (Sin(angle) / Cos(angle));
        Float3 up = (Abs(axis.Y) < 0.99f) ? new Float3(0, 1, 0) : new Float3(1, 0, 0);
        Float3 right = Normalized(Cross(up, axis));
        Float3 forward = Cross(axis, right);
        float step = Pi * 2.0f / segments;

        for (int i = 0; i < segments; i++)
        {
            float a0 = i * step;
            float a1 = (i + 1) * step;
            Float3 p0 = baseCenter + (((right * Cos(a0)) + (forward * Sin(a0))) * radius);
            Float3 p1 = baseCenter + (((right * Cos(a1)) + (forward * Sin(a1))) * radius);
            DrawLine(p0, p1, color, overlay);
            DrawLine(apex, p0, color, overlay);
        }
    }

    /// A camera's frustum edges, from the inverse of its view projection. The near plane sits at
    /// depth nought.
    public void DrawFrustum(Float4x4 invViewProj, Color color, bool overlay = false)
    {
        Span<Float3> corners = stackalloc Float3[8];
        int index = 0;
        for (int z = 0; z < 2; z++)
        {
            for (int y = 0; y < 2; y++)
            {
                for (int x = 0; x < 2; x++)
                {
                    corners[index++] = ProjectPoint(invViewProj,
                        new Float3((x == 0) ? -1.0f : 1.0f, (y == 0) ? -1.0f : 1.0f, z));
                }
            }
        }

        DrawLine(corners[0], corners[1], color, overlay);
        DrawLine(corners[1], corners[3], color, overlay);
        DrawLine(corners[3], corners[2], color, overlay);
        DrawLine(corners[2], corners[0], color, overlay);
        DrawLine(corners[4], corners[5], color, overlay);
        DrawLine(corners[5], corners[7], color, overlay);
        DrawLine(corners[7], corners[6], color, overlay);
        DrawLine(corners[6], corners[4], color, overlay);
        DrawLine(corners[0], corners[4], color, overlay);
        DrawLine(corners[1], corners[5], color, overlay);
        DrawLine(corners[2], corners[6], color, overlay);
        DrawLine(corners[3], corners[7], color, overlay);
    }

    public void DrawText3D(Float3 worldPosition, ReadOnlySpan<char> text, Color color)
    {
        if (text.IsEmpty)
        {
            return;
        }

        int start = m_textChars.Count;
        AppendChars(text);

        m_textCommands3D.Add(new Debug3DTextCommand
        {
            WorldPosition = worldPosition,
            Color = color,
            TextStart = start,
            TextLength = text.Length,
        });
    }

    public void DrawScreenText(float x, float y, ReadOnlySpan<char> text, Color color,
        float scale = 1.0f)
    {
        if (text.IsEmpty)
        {
            return;
        }

        int start = m_textChars.Count;
        AppendChars(text);

        m_commands2D.Add(new Debug2DCommand
        {
            Kind = Debug2DKind.Text,
            Position = new Float2(x, y),
            Size = new Float2(0, 0),
            Color = color,
            TextStart = start,
            TextLength = text.Length,
            Scale = scale,
        });
    }

    public void DrawScreenTextRight(float rightMargin, float y, ReadOnlySpan<char> text,
        Color color, float scale = 1.0f)
    {
        if (text.IsEmpty)
        {
            return;
        }

        int start = m_textChars.Count;
        AppendChars(text);

        // A NEGATIVE horizontal position is what tells the screen pass to right align. The one
        // added keeps a margin of nought from reading as a left aligned position of nought.
        m_commands2D.Add(new Debug2DCommand
        {
            Kind = Debug2DKind.Text,
            Position = new Float2(-(rightMargin + 1.0f), y),
            Size = new Float2(0, 0),
            Color = color,
            TextStart = start,
            TextLength = text.Length,
            Scale = scale,
        });
    }

    public void DrawScreenRect(float x, float y, float width, float height, Color color) =>
        m_commands2D.Add(new Debug2DCommand
        {
            Kind = Debug2DKind.Rectangle,
            Position = new Float2(x, y),
            Size = new Float2(width, height),
            Color = color,
            TextStart = 0,
            TextLength = 0,
            Scale = 1.0f,
        });

    /// A line in pixels, `thickness` wide, at any angle (the orientation gizmo's axes).
    public void DrawScreenLine(float x0, float y0, float x1, float y1, Color color,
        float thickness = 1.5f) =>
        m_commands2D.Add(new Debug2DCommand
        {
            Kind = Debug2DKind.Line,
            Position = new Float2(x0, y0),
            Size = new Float2(x1, y1),
            Color = color,
            TextStart = 0,
            TextLength = 0,
            Scale = thickness,
        });

    private void AppendChars(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            m_textChars.Add((byte)c);
        }
    }
}
