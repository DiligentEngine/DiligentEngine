using Diligent.Core;
using Diligent.Fonts;
using static Diligent.Core.Float4x4;
using static Diligent.Core.Math;

namespace Diligent.VG.SVG;

/// Draws a parsed document into a vector graphics context.
public static class SVGRenderer
{
    /// Draws the document scaled to fit `bounds`.
    ///
    /// A `tint` OVERRIDES every colour in the document, gradients included, which is what
    /// recolours a monochrome icon to match a theme.
    public static void Render(VGContext vg, SVGDocument document, Rectangle bounds,
        Color? tint = null)
    {
        if (document.Elements.Count == 0)
        {
            return;
        }

        // A document with no stated size is drawn at ITS OWN scale rather than stretched by a
        // division by zero.
        float scaleX = (document.Width > 0.0f) ? (bounds.Width / document.Width) : 1.0f;
        float scaleY = (document.Height > 0.0f) ? (bounds.Height / document.Height) : 1.0f;

        vg.PushState();
        vg.Translate(bounds.X, bounds.Y);
        vg.Scale(scaleX, scaleY);
        if (document.ViewBox.HasValue)
        {
            Rectangle view = document.ViewBox.Value;

            // The view box into width by height: one scale for both axes, the spare centred.
            float w = (document.Width > 0.0f) ? document.Width : view.Width;
            float h = (document.Height > 0.0f) ? document.Height : view.Height;
            float fit = Min(w / view.Width, h / view.Height);
            vg.Translate((w - (view.Width * fit)) * 0.5f, (h - (view.Height * fit)) * 0.5f);
            vg.Scale(fit, fit);
            vg.Translate(-view.X, -view.Y);
        }

        foreach (SVGElement element in document.Elements)
        {
            RenderElement(vg, element, tint, document);
        }

        vg.PopState();
    }

    /// Draws one element and its children.
    ///
    /// The `document` resolves gradient references. Without one, an element that names a gradient
    /// falls back to the colour it was given instead.
    public static void RenderElement(VGContext vg, SVGElement element, Color? tint = null,
        SVGDocument? document = null)
    {
        // Fully transparent: nothing to draw, and its children are transparent too.
        if (element.Opacity <= 0.0f)
        {
            return;
        }

        vg.PushState();

        // COMPOSED with whatever is in effect rather than replacing it, so a nested group's
        // transform accumulates down the tree.
        if (element.Transform != Identity())
        {
            vg.SetTransform(element.Transform * vg.GetTransform());
        }

        if (element.Opacity < 1.0f)
        {
            vg.PushOpacity(element.Opacity);
        }

        if (element.IsGroup)
        {
            foreach (SVGElement child in element.Children)
            {
                RenderElement(vg, child, tint, document);
            }
        }
        else if (element.Type == SVGElementType.Text)
        {
            RenderText(vg, element, tint);
        }
        else if (element.Path != null)
        {
            RenderShape(vg, element, tint, document);
        }

        if (element.Opacity < 1.0f)
        {
            vg.PopOpacity();
        }

        vg.PopState();
    }

    private static void RenderShape(VGContext vg, SVGElement element, Color? tint,
        SVGDocument? document)
    {
        Path path = element.Path!;

        // A tint overrides everything, so a gradient is not even looked up under one.
        SVGGradient? gradient = ((tint == null) && (document != null)
            && (element.FillGradientId.Length > 0))
            ? FindGradient(document, element.FillGradientId)
            : null;

        if ((gradient != null) && (gradient.Stops.Count > 0))
        {
            FillWithGradient(vg, path, gradient, element.FillRule);
        }
        else if (element.FillColor != null)
        {
            vg.FillPath(path, (tint != null) ? tint.Value : element.FillColor.Value,
                element.FillRule);
        }

        if ((element.StrokeColor != null) && (element.StrokeWidth > 0.0f))
        {
            vg.StrokePath(path, (tint != null) ? tint.Value : element.StrokeColor.Value,
                new StrokeStyle(element.StrokeWidth, element.StrokeCap, element.StrokeJoin));
        }
    }

    private static SVGGradient? FindGradient(SVGDocument document, string id) =>
        document.Gradients.TryGetValue(id, out SVGGradient? gradient) ? gradient : null;

    /// Turns a gradient definition into a fill and fills the path with it.
    ///
    /// The default units are a FRACTION of the path's own bounds, so one definition serves every
    /// element that references it whatever their sizes. User space units are document coordinates,
    /// which the context's transform already maps to the screen.
    private static void FillWithGradient(VGContext vg, Path path, SVGGradient gradient,
        FillRule fillRule)
    {
        Rectangle bounds = path.GetBounds();

        if (gradient.Radial)
        {
            VGRadialGradientFill radial = new VGRadialGradientFill();
            if (gradient.UserSpace)
            {
                radial.Center = new Float2(gradient.Cx, gradient.Cy);
                radial.Radius = gradient.R;
            }
            else
            {
                radial.Center = new Float2(bounds.X + (gradient.Cx * bounds.Width),
                    bounds.Y + (gradient.Cy * bounds.Height));

                // A fractional radius scales by the bounds' NORMALISED DIAGONAL, which is what
                // the specification says: it makes the circle fit a non square box sensibly
                // rather than following one axis.
                radial.Radius = gradient.R * Sqrt(((bounds.Width * bounds.Width)
                    + (bounds.Height * bounds.Height)) * 0.5f);
            }

            radial.Spread = gradient.Spread;
            radial.Stops.AddRange(gradient.Stops);
            vg.FillPath(path, radial, fillRule);
            return;
        }

        VGLinearGradientFill fill = new VGLinearGradientFill();
        if (gradient.UserSpace)
        {
            fill.StartPoint = new Float2(gradient.X1, gradient.Y1);
            fill.EndPoint = new Float2(gradient.X2, gradient.Y2);
        }
        else
        {
            fill.StartPoint = new Float2(bounds.X + (gradient.X1 * bounds.Width),
                bounds.Y + (gradient.Y1 * bounds.Height));
            fill.EndPoint = new Float2(bounds.X + (gradient.X2 * bounds.Width),
                bounds.Y + (gradient.Y2 * bounds.Height));
        }

        fill.Spread = gradient.Spread;
        fill.Stops.AddRange(gradient.Stops);
        vg.FillPath(path, fill, fillRule);
    }

    /// Draws a text element.
    ///
    /// Glyphs are rasterised at a FIXED pixel size, so the document's scale cannot be applied to
    /// them the way it is to geometry. Instead the scale is read off the transform, folded into
    /// the font size, and the text drawn in screen space with the transform reset: otherwise the
    /// glyphs would be scaled twice.
    private static void RenderText(VGContext vg, SVGElement element, Color? tint)
    {
        if ((element.TextContent.Length == 0) || (vg.FontService == null))
        {
            return;
        }

        Float4x4 transform = vg.GetTransform();

        // The vertical scale the transform applies, which is the length of its second row.
        float scaleY = Sqrt((transform[1, 0] * transform[1, 0])
            + (transform[1, 1] * transform[1, 1]));
        CachedFont? font = vg.FontService.GetFont(element.FontSize * scaleY);
        if (font == null)
        {
            return;
        }

        Color color = Color.Black;
        if (tint != null)
        {
            color = tint.Value;
        }
        else if (element.FillColor != null)
        {
            color = element.FillColor.Value;
        }

        Float2 position = TransformPoint2D(new Float2(element.TextX, element.TextY), transform);

        // Anchored in SCREEN space, because the measurement is in rasterised pixels.
        float x = position.X;
        switch (element.TextAnchor)
        {
            case SVGTextAnchor.Middle:
                x -= font.Font.MeasureString(element.TextContent) * 0.5f;
                break;

            case SVGTextAnchor.End:
                x -= font.Font.MeasureString(element.TextContent);
                break;

            case SVGTextAnchor.Start:
            default:
                break;
        }

        vg.PushState();
        vg.SetTransform(Identity());
        vg.DrawText(element.TextContent, font, new Float2(x, position.Y), color);
        vg.PopState();
    }
}
