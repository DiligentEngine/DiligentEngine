using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.VG.SVG;

/// A parsed document: its size, its elements, and the gradients they refer to.
public sealed class SVGDocument
{
    public float Width;
    public float Height;

    /// The user coordinates the elements are in (`viewBox`), null when none: it is fitted into
    /// Width by Height, uniformly and centred (SVG's default `xMidYMid meet`).
    public Rectangle? ViewBox;

    public List<SVGElement> Elements { get; } = [];

    /// By id, from a defs block or declared inline. The elements refer to these by name, so they
    /// outlive whichever element first mentioned one.
    public Dictionary<string, SVGGradient> Gradients { get; } =
        new Dictionary<string, SVGGradient>(StringComparer.Ordinal);

    public SVGDocument()
    {
    }

    public SVGDocument(float width, float height)
    {
        Width = width;
        Height = height;
    }
}
