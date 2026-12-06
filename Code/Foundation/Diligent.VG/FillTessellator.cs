using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.VG;

/// Turns filled paths into triangles, with an analytically antialiased fringe.
///
/// The fringe is a ring of quads around the shape, running from full coverage on the inside to zero
/// on the outside. That is what gives smooth edges with no multisampling: the hardware interpolates
/// the coverage and the shader multiplies alpha by it.
public static class FillTessellator
{
    /// How wide the antialiased fringe is, in pixels. Under one, so the ring straddles the true
    /// edge rather than growing the shape.
    public const float FringeWidth = 0.75f;

    /// How wide the baked gradient ramp is.
    ///
    /// Public because the cover quad emitted for a stencil fill has to carry the SAME per vertex
    /// gradient data the tessellated path would, and it is built elsewhere.
    public const float GradientLutWidth = 256.0f;

    /// Below this, two points are the same point.
    private const float FillEpsilon = 0.0001f;

    /// A ramp parameter as a lookup coordinate at a TEXEL CENTRE.
    ///
    /// Centred so the endpoint stops come out exact under a clamping sampler: sampling at zero
    /// would land half a texel outside the ramp and blend with the edge.
    public static float LutU(float t) =>
        (0.5f + (Clamp(t, 0.0f, 1.0f) * (GradientLutWidth - 1.0f))) / GradientLutWidth;

    /// What to write as a vertex's texture coordinate for a gradient.
    public static Float2 GradientTexCoord(VGGradientTess mode, IVGFill fill, Float2 point,
        Rectangle bounds)
    {
        switch (mode)
        {
            case VGGradientTess.LinearLut:
                // Pad compresses to texel centres because its sampler clamps. Repeat and reflect
                // emit the RAW parameter instead and let the sampler's own wrap or mirror apply
                // the spread per pixel: clamping per vertex would flatten the tiling into a single
                // span.
                if (fill.Spread != VGGradientSpread.Pad)
                {
                    return new Float2(fill.GetParameterAt(point, bounds), 0.5f);
                }

                return new Float2(LutU(fill.GetParameterAt(point, bounds)), 0.5f);

            case VGGradientTess.RadialCoord:
            case VGGradientTess.ConicCoord:
                return fill.GradientCoord(point, bounds);

            case VGGradientTess.Gouraud:
                return new Float2(VGVertex.SolidUV, VGVertex.SolidUV);

            default:
                throw new ArgumentOutOfRangeException(nameof(mode));
        }
    }

    /// Tessellates a path filled with one colour.
    public static void Tessellate(Path path, FillRule fillRule, Color color, bool antiAlias,
        List<VGVertex> vertices, List<uint> indices, float tolerance = 0.25f,
        float fringeWidth = FringeWidth)
    {
        List<FlattenedSubPath> subPaths = [];
        PathFlattener.Flatten(path, tolerance, subPaths);

        foreach (FlattenedSubPath subPath in subPaths)
        {
            if (!UsablePointCount(subPath, out int count))
            {
                continue;
            }

            ReadOnlySpan<Float2> points =
                CollectionsMarshal.AsSpan(subPath.Points).Slice(0, count);

            if (antiAlias)
            {
                TessellateWithAA(points, fillRule, color, vertices, indices, fringeWidth);
                continue;
            }

            uint baseIndex = (uint)vertices.Count;
            foreach (Float2 point in points)
            {
                vertices.Add(VGVertex.Solid(point, color));
            }

            Triangulator.Triangulate(points, fillRule, indices, baseIndex);
        }
    }

    /// Tessellates a path filled with a style.
    ///
    /// `gradientTess` says what the vertices carry: with anything but Gouraud they carry a texture
    /// coordinate and white, and the caller has baked and bound a ramp so the fragment shader
    /// samples it per pixel. Gouraud interpolates the colour itself across the triangle, which is
    /// exact only for a linear gradient.
    public static void TessellateWithFill(Path path, FillRule fillRule, IVGFill fill,
        bool antiAlias, List<VGVertex> vertices, List<uint> indices, float tolerance = 0.25f,
        float fringeWidth = FringeWidth, VGGradientTess gradientTess = VGGradientTess.Gouraud)
    {
        // A fill with nothing to interpolate is just a colour, and takes the cheaper path.
        if (!fill.RequiresInterpolation)
        {
            Tessellate(path, fillRule, fill.BaseColor, antiAlias, vertices, indices, tolerance,
                fringeWidth);
            return;
        }

        Rectangle bounds = path.GetBounds();

        List<FlattenedSubPath> subPaths = [];
        PathFlattener.Flatten(path, tolerance, subPaths);

        foreach (FlattenedSubPath subPath in subPaths)
        {
            if (!UsablePointCount(subPath, out int count))
            {
                continue;
            }

            ReadOnlySpan<Float2> points =
                CollectionsMarshal.AsSpan(subPath.Points).Slice(0, count);

            if (antiAlias)
            {
                TessellateWithAAFill(points, fillRule, fill, bounds, vertices, indices,
                    fringeWidth, gradientTess);
                continue;
            }

            uint baseIndex = (uint)vertices.Count;
            foreach (Float2 point in points)
            {
                if (gradientTess != VGGradientTess.Gouraud)
                {
                    vertices.Add(new VGVertex(point,
                        GradientTexCoord(gradientTess, fill, point, bounds), Color.White));
                }
                else
                {
                    vertices.Add(VGVertex.Solid(point, fill.GetColorAt(point, bounds)));
                }
            }

            Triangulator.Triangulate(points, fillRule, indices, baseIndex);
        }
    }

    /// How many of a subpath's points to use, dropping a trailing repeat of the first.
    ///
    /// A contour that ends where it started would give the triangulator a zero length edge, whose
    /// normal is undefined and whose ear test never resolves.
    private static bool UsablePointCount(FlattenedSubPath subPath, out int count)
    {
        count = subPath.Points.Count;
        if (count < 3)
        {
            return false;
        }

        if (Distance(subPath.Points[0], subPath.Points[count - 1]) < FillEpsilon)
        {
            count--;
        }

        return count >= 3;
    }

    /// The outward normal at each point, averaged from the two edges meeting there.
    ///
    /// Averaged rather than per edge so the fringe is CONTINUOUS around a corner: two independent
    /// edge normals would leave a wedge shaped gap on the outside of every turn.
    private static Float2[] ComputeFringeNormals(ReadOnlySpan<Float2> points)
    {
        int n = points.Length;
        Float2[] normals = new Float2[n];

        // Which side is out depends on the winding, so the sign comes from the area.
        float sign = (Triangulator.PolygonArea(points) > 0.0f) ? 1.0f : -1.0f;

        for (int i = 0; i < n; i++)
        {
            int previous = (i + n - 1) % n;
            int next = (i + 1) % n;

            Float2 e0 = points[i] - points[previous];
            Float2 e1 = points[next] - points[i];
            float length0 = Length(e0);
            float length1 = Length(e1);
            if (length0 > FillEpsilon)
            {
                e0 /= length0;
            }

            if (length1 > FillEpsilon)
            {
                e1 /= length1;
            }

            Float2 n0 = new Float2(e0.Y, -e0.X) * sign;
            Float2 n1 = new Float2(e1.Y, -e1.X) * sign;

            Float2 average = (n0 + n1) * 0.5f;
            float averageLength = Length(average);

            if (averageLength > FillEpsilon)
            {
                average /= averageLength;

                // Lengthened like a miter, so the fringe keeps its width THROUGH a corner rather
                // than pinching to a point. Clamped, because a sharp corner's miter grows without
                // bound and would throw a spike off the shape.
                float dot = (n0.X * average.X) + (n0.Y * average.Y);
                if (dot > 0.1f)
                {
                    average *= Min(1.0f / dot, 3.0f);
                }
            }
            else
            {
                // The two edges double back on each other, so there is no average direction. One
                // of them is as good an answer as exists.
                average = n0;
            }

            normals[i] = average;
        }

        return normals;
    }

    /// Emits the filled interior and the fringe ring around it.
    ///
    /// The interior is inset by half the fringe and the ring straddles the true edge, so the shape
    /// neither grows nor shrinks.
    private static void EmitFringeRing(ReadOnlySpan<Float2> points, FillRule fillRule,
        Float2[] normals, Color[] innerColors, Color[] outerColors, List<VGVertex> vertices,
        List<uint> indices, float fringeWidth, Float2[]? texCoords)
    {
        int n = points.Length;
        uint innerBase = (uint)vertices.Count;

        Float2[] innerPoints = new Float2[n];
        for (int i = 0; i < n; i++)
        {
            innerPoints[i] = points[i] - (normals[i] * (fringeWidth * 0.5f));
            if (texCoords is not null)
            {
                vertices.Add(new VGVertex(innerPoints[i], texCoords[i], innerColors[i], 1.0f));
            }
            else
            {
                vertices.Add(VGVertex.Solid(innerPoints[i], innerColors[i], 1.0f));
            }
        }

        Triangulator.Triangulate(innerPoints, fillRule, indices, innerBase);

        uint outerBase = (uint)vertices.Count;
        for (int i = 0; i < n; i++)
        {
            Float2 outerPoint = points[i] + (normals[i] * (fringeWidth * 0.5f));

            // Coverage ZERO on the outside: the fringe fades out across the ring.
            if (texCoords is not null)
            {
                vertices.Add(new VGVertex(outerPoint, texCoords[i], outerColors[i], 0.0f));
            }
            else
            {
                vertices.Add(VGVertex.Solid(outerPoint, outerColors[i], 0.0f));
            }
        }

        // Two triangles per edge, joining the inner ring to the outer one.
        for (int i = 0; i < n; i++)
        {
            uint j = (uint)((i + 1) % n);
            uint i0 = innerBase + (uint)i;
            uint i1 = innerBase + j;
            uint o0 = outerBase + (uint)i;
            uint o1 = outerBase + j;

            indices.Add(i0);
            indices.Add(i1);
            indices.Add(o1);
            indices.Add(i0);
            indices.Add(o1);
            indices.Add(o0);
        }
    }

    private static void TessellateWithAA(ReadOnlySpan<Float2> points, FillRule fillRule,
        Color color, List<VGVertex> vertices, List<uint> indices, float fringeWidth)
    {
        int n = points.Length;

        Float2[] normals = ComputeFringeNormals(points);

        Color[] innerColors = new Color[n];
        Color[] outerColors = new Color[n];
        for (int i = 0; i < n; i++)
        {
            innerColors[i] = color;
            outerColors[i] = color; // faded by coverage alone (EmitFringeRing)
        }

        EmitFringeRing(points, fillRule, normals, innerColors, outerColors, vertices, indices,
            fringeWidth, null);
    }

    private static void TessellateWithAAFill(ReadOnlySpan<Float2> points, FillRule fillRule,
        IVGFill fill, Rectangle bounds, List<VGVertex> vertices, List<uint> indices,
        float fringeWidth, VGGradientTess gradientTess)
    {
        int n = points.Length;

        Float2[] normals = ComputeFringeNormals(points);

        Color[] innerColors = new Color[n];
        Color[] outerColors = new Color[n];

        if (gradientTess != VGGradientTess.Gouraud)
        {
            // The gradient rides in the texture coordinate and the colours carry white. The outer
            // ring still fades, through the coverage the ring emitter sets.
            Float2[] texCoords = new Float2[n];
            for (int i = 0; i < n; i++)
            {
                innerColors[i] = Color.White;
                outerColors[i] = Color.White;
                texCoords[i] = GradientTexCoord(gradientTess, fill, points[i], bounds);
            }

            EmitFringeRing(points, fillRule, normals, innerColors, outerColors, vertices, indices,
                fringeWidth, texCoords);
            return;
        }

        for (int i = 0; i < n; i++)
        {
            Color color = fill.GetColorAt(points[i], bounds);
            innerColors[i] = color;
            outerColors[i] = color; // faded by coverage alone: alpha too would square the ramp
        }

        EmitFringeRing(points, fillRule, normals, innerColors, outerColors, vertices, indices,
            fringeWidth, null);
    }
}
