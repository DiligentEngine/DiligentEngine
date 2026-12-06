using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.VG.SVG;

/// One parsed element.
///
/// A single type with fields for every kind rather than a hierarchy: an SVG element's shape is
/// decided by its tag and the fields it happens to carry, and a document is walked far more often
/// than it is built.
public sealed class SVGElement
{
    public SVGElementType Type = SVGElementType.Path;

    /// The tessellatable geometry. Null for a group, or for an element whose attributes did not
    /// describe a shape.
    public Path? Path;

    public Float4x4 Transform = Float4x4.Identity();

    /// Null means none or inherit, which are DIFFERENT from black: an element with no fill draws
    /// nothing rather than a black shape.
    public Color? FillColor;

    /// Set when the fill was a reference, and resolved through the document.
    public string FillGradientId = string.Empty;

    public Color? StrokeColor;
    public float StrokeWidth = 1.0f;

    /// stroke-linecap.
    public VGLineCap StrokeCap = VGLineCap.Butt;

    /// stroke-linejoin.
    public VGLineJoin StrokeJoin = VGLineJoin.Miter;

    /// fill-rule (SVG's default is nonzero).
    public FillRule FillRule = FillRule.NonZero;

    public float Opacity = 1.0f;

    public List<SVGElement> Children { get; } = [];

    // Text only.
    public string TextContent = string.Empty;
    public float TextX;
    public float TextY;
    public float FontSize = 16.0f;
    public SVGTextAnchor TextAnchor = SVGTextAnchor.Start;
    public bool FontBold;

    public SVGElement()
    {
    }

    public SVGElement(SVGElementType type)
    {
        Type = type;
    }

    /// A group with something in it. An empty group is nothing to draw.
    public bool IsGroup => (Type == SVGElementType.Group) && (Children.Count > 0);
}
