using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.VG;

/// One path's tessellated geometry, kept for reuse across frames.
///
/// The fill and the stroke are cached SEPARATELY, because a shape is commonly both filled and
/// stroked and the two are tessellated by different code with different inputs.
public sealed class CachedPath
{
    private readonly List<VGVertex> m_fillVertices = [];
    private readonly List<uint> m_fillIndices = [];
    private readonly List<VGVertex> m_strokeVertices = [];
    private readonly List<uint> m_strokeIndices = [];
    private readonly List<float> m_strokeDash = [];

    private bool m_fillValid;
    private Color m_fillColor = Color.White;
    private FillRule m_fillRule = FillRule.NonZero;
    private bool m_fillAntiAlias;
    private float m_fillTolerance;

    private bool m_strokeValid;
    private Color m_strokeColor = Color.White;
    private StrokeStyle m_strokeStyle = new StrokeStyle();
    private bool m_strokeAntiAlias;
    private float m_strokeTolerance;

    /// When this was last used, for eviction. A counter rather than a clock: it only has to order
    /// accesses, and a clock would tie the cache to a frame rate.
    public long LastAccessTime { get; set; }

    public bool IsFillValid => m_fillValid;

    public bool IsStrokeValid => m_strokeValid;

    /// Whether what is cached was tessellated for EXACTLY this request, the tolerance included: a
    /// finer tolerance flattens the same path into more points.
    public bool FillMatches(Color color, FillRule fillRule, bool antiAlias, float tolerance) =>
        m_fillValid && (m_fillColor == color) && (m_fillRule == fillRule)
        && (m_fillAntiAlias == antiAlias) && (m_fillTolerance == tolerance);

    /// The stroke twin, comparing EVERY input of the stroke tessellation: the whole style (miter
    /// limit and dash offset included), the dash pattern and the tolerance.
    ///
    /// Comparing the width, cap and join alone served the previous dashing to a caller that changed
    /// only the pattern or animated the offset, which looks like a frozen dash.
    public bool StrokeMatches(Color color, StrokeStyle style, ReadOnlySpan<float> dashPattern,
        bool antiAlias, float tolerance)
    {
        if (!m_strokeValid || (m_strokeColor != color) || (m_strokeAntiAlias != antiAlias)
            || (m_strokeTolerance != tolerance) || (m_strokeStyle.Width != style.Width)
            || (m_strokeStyle.Cap != style.Cap) || (m_strokeStyle.Join != style.Join)
            || (m_strokeStyle.MiterLimit != style.MiterLimit)
            || (m_strokeStyle.DashOffset != style.DashOffset)
            || (m_strokeDash.Count != dashPattern.Length))
        {
            return false;
        }

        for (int i = 0; i < m_strokeDash.Count; i++)
        {
            if (m_strokeDash[i] != dashPattern[i])
            {
                return false;
            }
        }

        return true;
    }

    /// EMPTY when invalid, so a caller that forgot to check appends nothing rather than stale
    /// geometry.
    public void GetFillMesh(out ReadOnlySpan<VGVertex> vertices, out ReadOnlySpan<uint> indices)
    {
        vertices = m_fillValid ? CollectionsMarshal.AsSpan(m_fillVertices) : default;
        indices = m_fillValid ? CollectionsMarshal.AsSpan(m_fillIndices) : default;
    }

    public void GetStrokeMesh(out ReadOnlySpan<VGVertex> vertices, out ReadOnlySpan<uint> indices)
    {
        vertices = m_strokeValid ? CollectionsMarshal.AsSpan(m_strokeVertices) : default;
        indices = m_strokeValid ? CollectionsMarshal.AsSpan(m_strokeIndices) : default;
    }

    public void SetFillData(ReadOnlySpan<VGVertex> vertices, ReadOnlySpan<uint> indices,
        Color color, FillRule fillRule, bool antiAlias, float tolerance)
    {
        m_fillVertices.Clear();
        m_fillVertices.AddRange(vertices);
        m_fillIndices.Clear();
        m_fillIndices.AddRange(indices);

        m_fillColor = color;
        m_fillRule = fillRule;
        m_fillAntiAlias = antiAlias;
        m_fillTolerance = tolerance;
        m_fillValid = true;
    }

    public void SetStrokeData(ReadOnlySpan<VGVertex> vertices, ReadOnlySpan<uint> indices,
        Color color, StrokeStyle style, ReadOnlySpan<float> dashPattern, bool antiAlias,
        float tolerance)
    {
        m_strokeVertices.Clear();
        m_strokeVertices.AddRange(vertices);
        m_strokeIndices.Clear();
        m_strokeIndices.AddRange(indices);

        m_strokeColor = color;
        m_strokeStyle = style;
        m_strokeAntiAlias = antiAlias;
        m_strokeTolerance = tolerance;
        m_strokeDash.Clear();
        m_strokeDash.AddRange(dashPattern);
        m_strokeValid = true;
    }

    /// Marks both meshes stale. The geometry is KEPT rather than freed, because the next
    /// tessellation will overwrite it and the buffers are already the right size.
    public void Invalidate()
    {
        m_fillValid = false;
        m_strokeValid = false;
    }
}
