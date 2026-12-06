using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.VG;

/// Turns polylines into stroke geometry, with joins, caps, dashing and an antialiased fringe.
public static class StrokeTessellator
{
    /// The antialiased fringe width, in pixels, matching the fill tessellator's.
    public const float FringeWidth = 0.75f;

    private const float StrokeEpsilon = 0.0001f;

    /// Below this, two edge normals are parallel enough that a join would be invisible.
    private const float JoinEpsilon = 0.001f;

    /// How far a miter may extend before it is clamped regardless of the style's limit.
    ///
    /// Six hundred half widths is far past anything anyone would want, and exists so a nearly
    /// doubled back edge cannot throw a vertex to infinity.
    private const float MiterHardLimit = 600.0f;

    /// The segments a round join or cap is drawn with, from the count its size asks for: at least
    /// `least`, at most 128 (a smooth arc at any size on screen). Unbounded, a stroke of a huge
    /// width (hostile SVG, a runaway value) asked for millions, and a non-finite size cast to an
    /// integer is undefined.
    public static int ArcSegments(float wanted, int least)
    {
        const float Most = 128.0f;
        if (!(wanted < Most))
        {
            // Also NaN, which the negated comparison is written this way to catch.
            return (int)Most;
        }

        return Max(least, (int)wanted);
    }

    /// Strokes a polyline.
    ///
    /// A dash pattern of fewer than two elements is IGNORED rather than applied: one element never
    /// alternates, so it would draw solid anyway, and skipping the dash machinery entirely is
    /// cheaper.
    public static void Tessellate(ReadOnlySpan<Float2> points, bool closed, StrokeStyle style,
        ReadOnlySpan<float> dashPattern, bool antiAlias, Color color, List<VGVertex> vertices,
        List<uint> indices, float fringeWidth = FringeWidth)
    {
        if (points.Length < 2)
        {
            return;
        }

        if (dashPattern.Length >= 2)
        {
            List<List<Float2>> dashes = [];
            DashGenerator.GenerateDashes(points, closed, dashPattern, style.DashOffset, dashes);

            // Every dash is its own OPEN polyline, so each gets its own caps: that is what makes a
            // round dashed line look like a row of capsules.
            foreach (List<Float2> dash in dashes)
            {
                if (dash.Count >= 2)
                {
                    TessellateSegment(CollectionsMarshal.AsSpan(dash), false, style, antiAlias,
                        color, vertices, indices, fringeWidth);
                }
            }

            return;
        }

        TessellateSegment(points, closed, style, antiAlias, color, vertices, indices, fringeWidth);
    }

    private static void TessellateSegment(ReadOnlySpan<Float2> points, bool closed,
        StrokeStyle style, bool antiAlias, Color color, List<VGVertex> vertices,
        List<uint> indices, float aaFringe)
    {
        int n = points.Length;
        if (n < 2)
        {
            return;
        }

        float fringeWidth = antiAlias ? aaFringe : 0.0f;
        float halfWidth = style.Width * 0.5f;

        // A closed polyline has one more edge than an open one: the closing edge.
        int edgeCount = closed ? n : (n - 1);

        Float2[] edgeDirections = new Float2[edgeCount];
        Float2[] edgeNormals = new Float2[edgeCount];
        float[] edgeLengths = new float[edgeCount];

        for (int i = 0; i < edgeCount; i++)
        {
            Float2 direction = points[(i + 1) % n] - points[i];
            float length = Length(direction);
            edgeLengths[i] = length;

            if (length > StrokeEpsilon)
            {
                direction /= length;
                edgeDirections[i] = direction;
                edgeNormals[i] = new Float2(-direction.Y, direction.X);
            }
            else
            {
                // A zero length edge has no direction. Straight up is arbitrary but finite, which
                // is all the following code needs.
                edgeDirections[i] = Float2.Zero;
                edgeNormals[i] = new Float2(0.0f, 1.0f);
            }
        }

        // Two normals per vertex: one scaled for the miter, which places the stroke edge, and one
        // of unit length, which places the fringe outside it.
        Float2[] vertexNormals = new Float2[n];
        Float2[] unitNormals = new Float2[n];

        for (int i = 0; i < n; i++)
        {
            if (closed)
            {
                int previousEdge = (i + edgeCount - 1) % edgeCount;
                int nextEdge = i % edgeCount;
                ComputeJoinNormal(edgeNormals[previousEdge], edgeNormals[nextEdge], style,
                    halfWidth, Min(edgeLengths[previousEdge], edgeLengths[nextEdge]),
                    out vertexNormals[i], out unitNormals[i]);
            }
            else if (i == 0)
            {
                // An endpoint has only one edge, so there is no join to compute.
                vertexNormals[0] = edgeNormals[0];
                unitNormals[0] = edgeNormals[0];
            }
            else if (i == (n - 1))
            {
                vertexNormals[i] = edgeNormals[edgeCount - 1];
                unitNormals[i] = edgeNormals[edgeCount - 1];
            }
            else
            {
                ComputeJoinNormal(edgeNormals[i - 1], edgeNormals[i], style, halfWidth,
                    Min(edgeLengths[i - 1], edgeLengths[i]), out vertexNormals[i],
                    out unitNormals[i]);
            }
        }

        // Which corners get extra geometry. A miter join needs none: the scaled normal already
        // carries the corner.
        bool[] needsJoin = new bool[n];
        if (style.Join != VGLineJoin.Miter)
        {
            for (int i = 0; i < n; i++)
            {
                bool isJoinVertex = closed || ((i > 0) && (i < (n - 1)));
                if (!isJoinVertex)
                {
                    continue;
                }

                int previousEdge = closed ? ((i + edgeCount - 1) % edgeCount) : (i - 1);
                int nextEdge = closed ? (i % edgeCount) : i;
                if ((previousEdge < 0) || (nextEdge >= edgeCount))
                {
                    continue;
                }

                float cross = (edgeNormals[previousEdge].X * edgeNormals[nextEdge].Y)
                    - (edgeNormals[previousEdge].Y * edgeNormals[nextEdge].X);

                // Near parallel edges have no visible corner to fill.
                needsJoin[i] = Abs(cross) >= JoinEpsilon;
            }
        }

        // The fringe straddles the stroke's edge, so the stroke covers its own width: solid to half
        // a fringe inside the edge, nothing half a fringe outside it. The fringe keeps the colour's
        // alpha and fades by coverage alone (the shader multiplies the two; fading both squared the
        // ramp to a stepped edge). A stroke thinner than the fringe is solid nowhere: it is drawn
        // as wide as its fringe, at the alpha that covers its own width.
        float innerHalf = Max(halfWidth - (fringeWidth * 0.5f), 0.0f);
        float outerHalf = halfWidth + (fringeWidth * 0.5f);
        Color strokeColor = color;
        if (antiAlias && ((halfWidth - (fringeWidth * 0.5f)) < 0.0f))
        {
            strokeColor.A *= 2.0f * halfWidth / outerHalf;
        }

        // Each side of a vertex is offset along its mitred normal, except the outer side of a round
        // or bevel join: there each segment ends square, along its own normal, and the join fills
        // the wedge between them. With one mitred vertex for both, the outer side ran out to the
        // miter point and the join was drawn under that spike, so a round or bevel corner showed as
        // a mitre.
        //
        // At a join: whether the left (+normal) side is the outside of the turn.
        bool[] outerLeft = new bool[n];
        for (int i = 0; i < n; i++)
        {
            if (!needsJoin[i])
            {
                continue;
            }

            int previousEdge = closed ? ((i + edgeCount - 1) % edgeCount) : (i - 1);
            int nextEdge = closed ? (i % edgeCount) : i;
            Float2 a = edgeNormals[previousEdge];
            Float2 b = edgeNormals[nextEdge];

            // Turning left (the normals' cross product positive), the outside is the right.
            outerLeft[i] = ((a.X * b.Y) - (a.Y * b.X)) < 0.0f;
        }

        // The normal segment `edge` uses at vertex `v` on its left (`left`) or right side.
        Float2 SideNormal(int v, int edge, bool left)
        {
            if (needsJoin[v] && (outerLeft[v] == left))
            {
                return edgeNormals[edge];
            }

            return vertexNormals[v];
        }

        // One end of an antialiased segment: its four lines' points.
        void AddEnd(Float2 p, Float2 l, Float2 r)
        {
            vertices.Add(VGVertex.Solid(p + (l * outerHalf), strokeColor, 0.0f));
            vertices.Add(VGVertex.Solid(p + (l * innerHalf), strokeColor, 1.0f));
            vertices.Add(VGVertex.Solid(p - (r * innerHalf), strokeColor, 1.0f));
            vertices.Add(VGVertex.Solid(p - (r * outerHalf), strokeColor, 0.0f));
        }

        int segmentCount = closed ? n : (n - 1);
        for (int i = 0; i < segmentCount; i++)
        {
            int j = (i + 1) % n;
            Float2 pi = points[i];
            Float2 pj = points[j];
            Float2 li = SideNormal(i, i, true);
            Float2 ri = SideNormal(i, i, false);
            Float2 lj = SideNormal(j, i, true);
            Float2 rj = SideNormal(j, i, false);
            uint baseIndex = (uint)vertices.Count;
            if (antiAlias)
            {
                // Four lines along the segment, at each end: the left fringe (coverage 0), the
                // left edge, the right edge (coverage 1) and the right fringe.
                AddEnd(pi, li, ri);
                AddEnd(pj, lj, rj);
                for (uint band = 0; band < 3; band++)
                {
                    // Start: this line and the next; end: the same.
                    AddQuad(indices, baseIndex + band, baseIndex + 4 + band, baseIndex + 5 + band,
                        baseIndex + band + 1);
                }
            }
            else
            {
                vertices.Add(VGVertex.Solid(pi + (li * halfWidth), color));
                vertices.Add(VGVertex.Solid(pi - (ri * halfWidth), color));
                vertices.Add(VGVertex.Solid(pj + (lj * halfWidth), color));
                vertices.Add(VGVertex.Solid(pj - (rj * halfWidth), color));
                indices.Add(baseIndex);
                indices.Add(baseIndex + 2);
                indices.Add(baseIndex + 1);
                indices.Add(baseIndex + 1);
                indices.Add(baseIndex + 2);
                indices.Add(baseIndex + 3);
            }
        }

        // The joins: the wedge between the two square segment ends, solid to the edge and,
        // antialiased, with a fringe outside it as the segments have.
        for (int i = 0; i < n; i++)
        {
            if (!needsJoin[i])
            {
                continue;
            }

            int previousEdge = closed ? ((i + edgeCount - 1) % edgeCount) : (i - 1);
            int nextEdge = closed ? (i % edgeCount) : i;
            AddJoin(points[i], edgeNormals[previousEdge], edgeNormals[nextEdge],
                antiAlias ? innerHalf : halfWidth, antiAlias ? outerHalf : 0.0f, style.Join,
                strokeColor, vertices, indices);
        }

        // Only an open path has ends to cap, and a butt cap is the absence of geometry.
        if (closed || (style.Cap == VGLineCap.Butt))
        {
            return;
        }

        {
            Float2 direction = points[1] - points[0];
            float length = Length(direction);
            if (length > StrokeEpsilon)
            {
                direction /= length;

                // NEGATED: the start cap extends backwards, away from the line.
                AddCap(points[0], -direction, edgeNormals[0], innerHalf,
                    antiAlias ? outerHalf : innerHalf, style.Cap, strokeColor, vertices, indices);
            }
        }

        {
            Float2 direction = points[n - 1] - points[n - 2];
            float length = Length(direction);
            if (length > StrokeEpsilon)
            {
                direction /= length;
                AddCap(points[n - 1], direction, edgeNormals[edgeCount - 1], innerHalf,
                    antiAlias ? outerHalf : innerHalf, style.Cap, strokeColor, vertices, indices);
            }
        }
    }

    private static void AddQuad(List<uint> indices, uint a, uint b, uint c, uint d)
    {
        indices.Add(a);
        indices.Add(b);
        indices.Add(c);
        indices.Add(a);
        indices.Add(c);
        indices.Add(d);
    }

    /// The two normals for a vertex where two edges meet.
    ///
    /// `miterNormal` is scaled so the stroke edge lands on the corner's true outside;
    /// `unitNormal` stays unit length so the fringe outside it keeps its width.
    private static void ComputeJoinNormal(Float2 previousNormal, Float2 nextNormal,
        StrokeStyle style, float halfWidth, float minEdgeLength, out Float2 miterNormal,
        out Float2 unitNormal)
    {
        Float2 average = (previousNormal + nextNormal) * 0.5f;
        float length = Length(average);

        // The edges double back exactly, so there is no outward direction between them.
        if (length < StrokeEpsilon)
        {
            miterNormal = previousNormal;
            unitNormal = previousNormal;
            return;
        }

        average /= length;
        unitNormal = average;

        float dot = (previousNormal.X * average.X) + (previousNormal.Y * average.Y);
        if (dot <= StrokeEpsilon)
        {
            miterNormal = previousNormal;
            unitNormal = previousNormal;
            return;
        }

        // The miter length that puts the corner on the intersection of the two offset edges. It
        // grows without bound as the corner sharpens, hence the clamps.
        float miterLength = Min(1.0f / dot, MiterHardLimit);

        // A miter longer than the SHORTER adjacent edge would reach past the far end of it,
        // crossing the geometry of the next segment.
        if (minEdgeLength > StrokeEpsilon)
        {
            miterLength = Min(miterLength, Max(1.01f, minEdgeLength / halfWidth));
        }

        // Past the style's limit a miter join gives up and becomes a flat cut, which is what the
        // limit is for.
        if ((miterLength > style.MiterLimit) && (style.Join == VGLineJoin.Miter))
        {
            miterNormal = average;
            return;
        }

        miterNormal = average * miterLength;
    }

    /// The wedge of a round or bevel join, outside the turn: solid to `solidHalf`, then, when
    /// `fringeHalf` is past it, a fringe fading out to `fringeHalf`.
    private static void AddJoin(Float2 point, Float2 previousNormal, Float2 nextNormal,
        float solidHalf, float fringeHalf, VGLineJoin joinType, Color color,
        List<VGVertex> vertices, List<uint> indices)
    {
        float cross = (previousNormal.X * nextNormal.Y) - (previousNormal.Y * nextNormal.X);
        if (Abs(cross) < JoinEpsilon)
        {
            return;
        }

        if ((joinType != VGLineJoin.Round) && (joinType != VGLineJoin.Bevel))
        {
            return;
        }

        // The outside of the turn: right when turning left.
        float side = (cross > 0.0f) ? -1.0f : 1.0f;

        // The rim: unit directions from the point, from the incoming segment's normal to the
        // outgoing one's (two for a bevel, an arc's worth for a round join).
        List<Float2> rim = [];
        Float2 from = previousNormal * side;
        Float2 to = nextNormal * side;
        if (joinType == VGLineJoin.Round)
        {
            // The short way from one to the other, the turn's own angle.
            float startAngle = Atan2(from.Y, from.X);
            float endAngle = startAngle + Atan2((from.X * to.Y) - (from.Y * to.X),
                (from.X * to.X) + (from.Y * to.Y));

            // Segment count scales with both the sweep and the radius, so a wide stroke's corner
            // is no coarser than a thin one's.
            int segments = ArcSegments(Abs(endAngle - startAngle) * solidHalf * 0.5f, 3);
            float angleStep = (endAngle - startAngle) / segments;
            for (int k = 0; k <= segments; k++)
            {
                float angle = startAngle + (angleStep * k);
                rim.Add(new Float2(Cos(angle), Sin(angle)));
            }
        }
        else
        {
            rim.Add(from);
            rim.Add(to);
        }

        uint centre = (uint)vertices.Count;
        vertices.Add(VGVertex.Solid(point, color, 1.0f));
        uint solid = (uint)vertices.Count;
        foreach (Float2 d in rim)
        {
            vertices.Add(VGVertex.Solid(point + (d * solidHalf), color, 1.0f));
        }

        for (uint k = 0; (k + 1) < (uint)rim.Count; k++)
        {
            indices.Add(centre);
            indices.Add(solid + k);
            indices.Add(solid + k + 1);
        }

        if (fringeHalf <= solidHalf)
        {
            return;
        }

        // A bevel's fringe runs along its chord: its rim points pushed out across the chord.
        Float2 chordOut = (joinType == VGLineJoin.Round)
            ? Float2.Zero
            : (Normalized(from + to) * (fringeHalf - solidHalf));

        uint fringe = (uint)vertices.Count;
        foreach (Float2 d in rim)
        {
            Float2 edge = (joinType == VGLineJoin.Round)
                ? (point + (d * fringeHalf))
                : (point + (d * solidHalf) + chordOut);
            vertices.Add(VGVertex.Solid(edge, color, 0.0f));
        }

        for (uint k = 0; (k + 1) < (uint)rim.Count; k++)
        {
            AddQuad(indices, solid + k, fringe + k, fringe + k + 1, solid + k + 1);
        }
    }

    /// The geometry past the end of an open stroke. Its outline runs from the stroke's one side,
    /// out through `direction`, round to its other side: solid to `innerHalf`, and with a fringe
    /// (`outerHalf` beyond it) faded by coverage to nothing there, meeting the body's fringe at
    /// either side.
    private static void AddCap(Float2 point, Float2 direction, Float2 normal, float innerHalf,
        float outerHalf, VGLineCap capType, Color color, List<VGVertex> vertices,
        List<uint> indices)
    {
        // The outline's offsets per unit of radius.
        List<Float2> outline = [];
        if (capType == VGLineCap.Square)
        {
            outline.Add(normal);
            outline.Add(normal + direction);
            outline.Add(direction - normal);
            outline.Add(-normal);
        }
        else if (capType == VGLineCap.Round)
        {
            // A half turn from one side of the stroke to the other, through its direction (an
            // angle from the normal alone would turn the end cap back over the stroke).
            int segments = ArcSegments(outerHalf * 0.5f, 4);
            for (int i = 0; i <= segments; i++)
            {
                float angle = Pi * i / segments;
                outline.Add((normal * Cos(angle)) + (direction * Sin(angle)));
            }
        }
        else
        {
            return;
        }

        uint count = (uint)outline.Count;
        uint centre = (uint)vertices.Count;
        vertices.Add(VGVertex.Solid(point, color));
        uint inner = (uint)vertices.Count;
        foreach (Float2 offset in outline)
        {
            vertices.Add(VGVertex.Solid(point + (offset * innerHalf), color));
        }

        for (uint i = 0; (i + 1) < count; i++)
        {
            indices.Add(centre);
            indices.Add(inner + i);
            indices.Add(inner + i + 1);
        }

        if (outerHalf <= innerHalf)
        {
            return;
        }

        uint outer = (uint)vertices.Count;
        foreach (Float2 offset in outline)
        {
            vertices.Add(VGVertex.Solid(point + (offset * outerHalf), color, 0.0f));
        }

        for (uint i = 0; (i + 1) < count; i++)
        {
            AddQuad(indices, inner + i, outer + i, outer + i + 1, inner + i + 1);
        }
    }
}
