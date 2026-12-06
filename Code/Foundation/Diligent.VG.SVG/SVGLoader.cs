using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;

namespace Diligent.VG.SVG;

/// Reads an SVG document out of its text.
///
/// A hand written reader over the SUBSET an icon or a piece of interface art uses, rather than a
/// general XML parse: it recognises the shape and paint tags and SKIPS anything else, which is
/// what lets it survive the editor metadata real files are full of.
///
/// The paint attributes (fill, fill-rule, stroke, stroke-width, stroke-linecap, stroke-linejoin)
/// are inherited as SVG's are: from the &lt;svg&gt; element and each &lt;g&gt; down to the shapes
/// in them, a shape's own attribute winning. An icon set written once on its root (fill="none"
/// stroke=...) draws as written.
public static class SVGLoader
{
    /// How deep groups nest. Each level is a native call, and a file of nested groups would
    /// otherwise run the stack out; past it the load fails with OutOfRange.
    private const int MaxNesting = 128;

    /// The paint a shape inherits from the elements around it (SVG's initial values at the top).
    ///
    /// The gradient id is the attribute string the element that set it owns, where the Beef held a
    /// view into the text that element was parsed from.
    private struct PaintStyle
    {
        /// Null: fill="none".
        public Color? FillColor = Color.Black;

        public string FillGradientId = string.Empty;

        /// Null: no stroke.
        public Color? StrokeColor = null;

        public float StrokeWidth = 1.0f;
        public VGLineCap Cap = VGLineCap.Butt;
        public VGLineJoin Join = VGLineJoin.Miter;

        /// SVG's default.
        public FillRule FillRule = FillRule.NonZero;

        public PaintStyle()
        {
        }
    }

    public static Result<SVGDocument> Load(ReadOnlySpan<char> content)
    {
        int pos = 0;
        if (!FindTag(content, ref pos, "svg"))
        {
            return ErrorCode.InvalidArgument;
        }

        SVGDocument document = new SVGDocument();

        SVGAttributes attributes = new SVGAttributes();
        ParseAttributes(content, ref pos, attributes);

        document.Width = attributes.Number("width", 0.0f);
        document.Height = attributes.Number("height", 0.0f);

        ReadViewBox(attributes, document);

        PaintStyle rootPaint = Cascade(new PaintStyle(), attributes);
        Result read = ParseChildren(content, ref pos, document.Elements, document, rootPaint);
        if (read.TryGetError(out ErrorCode error))
        {
            // Nested past the limit: the whole document fails rather than loading a part of it.
            return error;
        }

        return document;
    }

    /// The view box: the user coordinates the drawing is in. It was read only without a width and
    /// height, so a file with all three (most exported icons: width="24" viewBox="0 0 960 960")
    /// was drawn at its raw coordinates, scaled as if they were the width and height. A size the
    /// file leaves out comes from the box.
    private static void ReadViewBox(SVGAttributes attributes, SVGDocument document)
    {
        if (!attributes.TryGet("viewBox", out string? text))
        {
            return;
        }

        int pos = 0;
        Span<float> view = stackalloc float[4];
        for (int i = 0; i < 4; i++)
        {
            if (!ScanListNumber(text, ref pos, out float number))
            {
                return;
            }

            view[i] = number;
        }

        if ((view[2] <= 0.0f) || (view[3] <= 0.0f))
        {
            return;
        }

        document.ViewBox = new Rectangle(view[0], view[1], view[2], view[3]);
        if ((document.Width == 0.0f) && (document.Height == 0.0f))
        {
            document.Width = view[2];
            document.Height = view[3];
        }
        else if (document.Width == 0.0f)
        {
            document.Width = document.Height * view[2] / view[3];
        }
        else if (document.Height == 0.0f)
        {
            document.Height = document.Width * view[3] / view[2];
        }
    }

    /// `inherited` with the paint attributes `attributes` sets over it.
    private static PaintStyle Cascade(PaintStyle inherited, SVGAttributes attributes)
    {
        PaintStyle style = inherited;
        if (attributes.TryGet("fill", out string? fill))
        {
            if (SVGScan.EqualsIgnoreCase(fill, "none"))
            {
                // Explicitly nothing, which is DIFFERENT from absent: an element with fill="none"
                // draws no fill at all.
                style.FillColor = null;
                style.FillGradientId = string.Empty;
            }
            else if (ParseUrlReference(fill, out string id))
            {
                // Black stands in until the reference resolves, so an element pointing at a
                // gradient that is missing still draws something.
                style.FillGradientId = id;
                style.FillColor = Color.Black;
            }
            else if (SVGColorParser.Parse(fill).TryGetValue(out Color color))
            {
                style.FillColor = color;
                style.FillGradientId = string.Empty;
            }
        }

        if (attributes.TryGet("stroke", out string? stroke))
        {
            if (SVGScan.EqualsIgnoreCase(stroke, "none"))
            {
                style.StrokeColor = null;
            }
            else if (SVGColorParser.Parse(stroke).TryGetValue(out Color color))
            {
                style.StrokeColor = color;
            }
        }

        style.StrokeWidth = attributes.Number("stroke-width", style.StrokeWidth);

        if (attributes.EqualsIgnoreCase("stroke-linecap", "round"))
        {
            style.Cap = VGLineCap.Round;
        }
        else if (attributes.EqualsIgnoreCase("stroke-linecap", "square"))
        {
            style.Cap = VGLineCap.Square;
        }
        else if (attributes.EqualsIgnoreCase("stroke-linecap", "butt"))
        {
            style.Cap = VGLineCap.Butt;
        }

        if (attributes.EqualsIgnoreCase("stroke-linejoin", "round"))
        {
            style.Join = VGLineJoin.Round;
        }
        else if (attributes.EqualsIgnoreCase("stroke-linejoin", "bevel"))
        {
            style.Join = VGLineJoin.Bevel;
        }
        else if (attributes.EqualsIgnoreCase("stroke-linejoin", "miter"))
        {
            style.Join = VGLineJoin.Miter;
        }

        if (attributes.EqualsIgnoreCase("fill-rule", "evenodd"))
        {
            style.FillRule = FillRule.EvenOdd;
        }
        else if (attributes.EqualsIgnoreCase("fill-rule", "nonzero"))
        {
            style.FillRule = FillRule.NonZero;
        }

        return style;
    }

    /// Fails only with OutOfRange, when the elements nest past MaxNesting; anything this reader
    /// does not draw is skipped.
    private static Result ParseChildren(ReadOnlySpan<char> content, ref int pos,
        List<SVGElement> elements, SVGDocument document, PaintStyle inherited, int depth = 0)
    {
        if (depth > MaxNesting)
        {
            return ErrorCode.OutOfRange;
        }

        while (pos < content.Length)
        {
            SVGScan.SkipWhitespace(content, ref pos);
            if (pos >= content.Length)
            {
                break;
            }

            // A closing tag ends this level.
            if (((pos + 1) < content.Length) && (content[pos] == '<') && (content[pos + 1] == '/'))
            {
                break;
            }

            if (content[pos] != '<')
            {
                pos++;
                continue;
            }

            int saved = pos;
            Result parsed = TryParseElement(content, ref pos, elements, document, inherited,
                depth);
            if (parsed.TryGetError(out ErrorCode error))
            {
                // Too deep: the whole load fails, never skipped and read on.
                if (error == ErrorCode.OutOfRange)
                {
                    return error;
                }

                // An unrecognised tag is SKIPPED rather than failing the document: real files
                // carry editor metadata and namespaced elements that no renderer needs, and
                // refusing them would reject most of them.
                pos = saved;
                SkipTag(content, ref pos);
            }
        }

        return Result.Ok;
    }

    private static Result TryParseElement(ReadOnlySpan<char> content, ref int pos,
        List<SVGElement> elements, SVGDocument document, PaintStyle inherited, int depth)
    {
        if ((pos >= content.Length) || (content[pos] != '<'))
        {
            return ErrorCode.InvalidArgument;
        }

        pos++;
        SVGScan.SkipWhitespace(content, ref pos);

        int tagStart = pos;
        while ((pos < content.Length) && (content[pos] != ' ') && (content[pos] != '>')
            && (content[pos] != '/') && (content[pos] != '\t') && (content[pos] != '\n'))
        {
            pos++;
        }

        ReadOnlySpan<char> tag = content.Slice(tagStart, pos - tagStart);

        SVGAttributes attributes = new SVGAttributes();
        bool selfClosing = ParseAttributes(content, ref pos, attributes);
        PaintStyle paint = Cascade(inherited, attributes);

        // A gradient or a defs block registers on the DOCUMENT rather than becoming an element,
        // so it is parsed and then not emitted.
        if (SVGScan.EqualsIgnoreCase(tag, "defs"))
        {
            if (!selfClosing)
            {
                List<SVGElement> discarded = [];

                // Nothing in a defs block is drawn from here, so it inherits nothing.
                Result read = ParseChildren(content, ref pos, discarded, document,
                    new PaintStyle(), depth + 1);
                if (read.IsError)
                {
                    return read;
                }

                SkipClosingTag(content, ref pos);
            }

            return Result.Ok;
        }

        if (SVGScan.EqualsIgnoreCase(tag, "linearGradient")
            || SVGScan.EqualsIgnoreCase(tag, "radialGradient"))
        {
            ParseGradient(content, ref pos, tag, attributes, selfClosing, document);
            return Result.Ok;
        }

        SVGElement element = new SVGElement();
        Result built = BuildGeometry(content, ref pos, tag, attributes, paint, selfClosing,
            element, document, depth);
        if (built.IsError)
        {
            return built;
        }

        ApplyStyle(attributes, paint, element);
        elements.Add(element);
        return Result.Ok;
    }

    /// Fills in the element's type and geometry. InvalidArgument means the tag is not one this
    /// reader draws; OutOfRange, a group nested past MaxNesting.
    private static Result BuildGeometry(ReadOnlySpan<char> content, ref int pos,
        ReadOnlySpan<char> tag, SVGAttributes attributes, PaintStyle paint, bool selfClosing,
        SVGElement element, SVGDocument document, int depth)
    {
        if (SVGScan.EqualsIgnoreCase(tag, "path"))
        {
            element.Type = SVGElementType.Path;
            if (attributes.TryGet("d", out string? data))
            {
                PathBuilder builder = new PathBuilder();

                // A path whose data does not parse becomes an element with NO geometry rather
                // than a failure, so its siblings still draw.
                if (SVGPathParser.Parse(data, builder).IsOk)
                {
                    element.Path = builder.ToPath();
                }
            }

            return Result.Ok;
        }

        if (SVGScan.EqualsIgnoreCase(tag, "rect"))
        {
            element.Type = SVGElementType.Rectangle;
            element.Path = BuildRect(attributes);
            return Result.Ok;
        }

        if (SVGScan.EqualsIgnoreCase(tag, "circle"))
        {
            element.Type = SVGElementType.Circle;
            PathBuilder builder = new PathBuilder();
            ShapeBuilder.BuildCircle(
                new Float2(attributes.Number("cx"), attributes.Number("cy")),
                attributes.Number("r"), builder);
            element.Path = builder.ToPath();
            return Result.Ok;
        }

        if (SVGScan.EqualsIgnoreCase(tag, "ellipse"))
        {
            element.Type = SVGElementType.Ellipse;
            PathBuilder builder = new PathBuilder();
            ShapeBuilder.BuildEllipse(
                new Float2(attributes.Number("cx"), attributes.Number("cy")),
                attributes.Number("rx"), attributes.Number("ry"), builder);
            element.Path = builder.ToPath();
            return Result.Ok;
        }

        if (SVGScan.EqualsIgnoreCase(tag, "line"))
        {
            element.Type = SVGElementType.Line;
            PathBuilder builder = new PathBuilder();
            builder.MoveTo(attributes.Number("x1"), attributes.Number("y1"));
            builder.LineTo(attributes.Number("x2"), attributes.Number("y2"));
            element.Path = builder.ToPath();
            return Result.Ok;
        }

        bool polygon = SVGScan.EqualsIgnoreCase(tag, "polygon");
        if (polygon || SVGScan.EqualsIgnoreCase(tag, "polyline"))
        {
            element.Type = polygon ? SVGElementType.Polygon : SVGElementType.Polyline;
            element.Path = BuildPoly(attributes, polygon);
            return Result.Ok;
        }

        if (SVGScan.EqualsIgnoreCase(tag, "g"))
        {
            element.Type = SVGElementType.Group;
            if (!selfClosing)
            {
                Result read = ParseChildren(content, ref pos, element.Children, document, paint,
                    depth + 1);
                if (read.IsError)
                {
                    return read;
                }

                SkipClosingTag(content, ref pos);
            }

            return Result.Ok;
        }

        if (SVGScan.EqualsIgnoreCase(tag, "text"))
        {
            element.Type = SVGElementType.Text;
            ReadText(content, ref pos, attributes, selfClosing, element);
            return Result.Ok;
        }

        return ErrorCode.InvalidArgument;
    }

    private static Path BuildRect(SVGAttributes attributes)
    {
        float x = attributes.Number("x");
        float y = attributes.Number("y");
        float width = attributes.Number("width");
        float height = attributes.Number("height");

        // Either radius alone implies the other, which is what SVG says: rx="4" alone is a
        // uniformly rounded rectangle rather than an elliptical one.
        float rx = attributes.Number("rx");
        float ry = attributes.Number("ry");
        if (ry == 0.0f)
        {
            ry = rx;
        }

        if (rx == 0.0f)
        {
            rx = ry;
        }

        PathBuilder builder = new PathBuilder();
        if ((rx > 0.0f) || (ry > 0.0f))
        {
            ShapeBuilder.BuildRoundedRect(new Rectangle(x, y, width, height),
                new CornerRadii(rx), builder);
        }
        else
        {
            builder.MoveTo(x, y);
            builder.LineTo(x + width, y);
            builder.LineTo(x + width, y + height);
            builder.LineTo(x, y + height);
            builder.Close();
        }

        return builder.ToPath();
    }

    private static Path? BuildPoly(SVGAttributes attributes, bool closed)
    {
        if (!attributes.TryGet("points", out string? text))
        {
            return null;
        }

        PathBuilder builder = new PathBuilder();
        int pos = 0;
        bool first = true;

        while (pos < text.Length)
        {
            if (!ScanListNumber(text, ref pos, out float x))
            {
                break;
            }

            // A trailing lone number is DROPPED rather than paired with a zero, which would put a
            // stray vertex on the axis.
            if (!ScanListNumber(text, ref pos, out float y))
            {
                break;
            }

            if (first)
            {
                builder.MoveTo(x, y);
                first = false;
            }
            else
            {
                builder.LineTo(x, y);
            }
        }

        if (closed)
        {
            builder.Close();
        }

        return builder.ToPath();
    }

    private static void ReadText(ReadOnlySpan<char> content, ref int pos,
        SVGAttributes attributes, bool selfClosing, SVGElement element)
    {
        element.TextX = attributes.Number("x");
        element.TextY = attributes.Number("y");
        element.FontSize = attributes.Number("font-size", 16.0f);
        element.FontBold = attributes.EqualsIgnoreCase("font-weight", "bold");

        if (attributes.EqualsIgnoreCase("text-anchor", "middle"))
        {
            element.TextAnchor = SVGTextAnchor.Middle;
        }
        else if (attributes.EqualsIgnoreCase("text-anchor", "end"))
        {
            element.TextAnchor = SVGTextAnchor.End;
        }

        if (selfClosing)
        {
            return;
        }

        int textStart = pos;
        while ((pos + 1) < content.Length)
        {
            if ((content[pos] == '<') && (content[pos + 1] == '/'))
            {
                break;
            }

            pos++;
        }

        element.TextContent = CollapseText(content.Slice(textStart, pos - textStart));
        SkipClosingTag(content, ref pos);
    }

    /// The style attributes every element kind shares.
    private static void ApplyStyle(SVGAttributes attributes, PaintStyle paint, SVGElement element)
    {
        // The paint: inherited, with the element's own attributes over it.
        element.FillColor = paint.FillColor;
        element.FillGradientId = paint.FillGradientId;
        element.StrokeColor = paint.StrokeColor;
        element.StrokeWidth = paint.StrokeWidth;
        element.StrokeCap = paint.Cap;
        element.StrokeJoin = paint.Join;
        element.FillRule = paint.FillRule;

        element.Opacity = attributes.Number("opacity", 1.0f);

        if (attributes.TryGet("transform", out string? transform))
        {
            // A transform that does not parse leaves the element UNTRANSFORMED rather than
            // somewhere arbitrary.
            if (SVGTransformParser.Parse(transform).TryGetValue(out Float4x4 matrix))
            {
                element.Transform = matrix;
            }
        }
    }

    /// The id out of a paint reference of the form url(#id).
    private static bool ParseUrlReference(ReadOnlySpan<char> text, out string id)
    {
        id = string.Empty;
        int pos = 0;
        SVGScan.SkipWhitespace(text, ref pos);

        if (!SVGScan.StartsWith(text, pos, "url("))
        {
            return false;
        }

        pos += 4;

        SVGScan.SkipWhitespace(text, ref pos);
        if ((pos >= text.Length) || (text[pos] != '#'))
        {
            return false;
        }

        pos++;

        int start = pos;
        while ((pos < text.Length) && (text[pos] != ')') && (text[pos] != ' '))
        {
            pos++;
        }

        if (pos == start)
        {
            return false;
        }

        id = text.Slice(start, pos - start).ToString();
        return true;
    }

    // === gradients ===

    private static void ParseGradient(ReadOnlySpan<char> content, ref int pos,
        ReadOnlySpan<char> tag, SVGAttributes attributes, bool selfClosing, SVGDocument document)
    {
        SVGGradient gradient = new SVGGradient
        {
            Radial = SVGScan.EqualsIgnoreCase(tag, "radialGradient"),
        };

        // The defaults are the SVG ones: a linear gradient runs left to right across the element,
        // and a radial one fills it from the middle.
        if (gradient.Radial)
        {
            gradient.Cx = attributes.Fraction("cx", 0.5f);
            gradient.Cy = attributes.Fraction("cy", 0.5f);
            gradient.R = attributes.Fraction("r", 0.5f);
        }
        else
        {
            gradient.X1 = attributes.Fraction("x1", 0.0f);
            gradient.Y1 = attributes.Fraction("y1", 0.0f);
            gradient.X2 = attributes.Fraction("x2", 1.0f);
            gradient.Y2 = attributes.Fraction("y2", 0.0f);
        }

        gradient.UserSpace = attributes.EqualsIgnoreCase("gradientUnits", "userSpaceOnUse");

        if (attributes.EqualsIgnoreCase("spreadMethod", "repeat"))
        {
            gradient.Spread = VGGradientSpread.Repeat;
        }
        else if (attributes.EqualsIgnoreCase("spreadMethod", "reflect"))
        {
            gradient.Spread = VGGradientSpread.Reflect;
        }

        if (!selfClosing)
        {
            ParseGradientStops(content, ref pos, gradient);
        }

        // An UNNAMED gradient can never be referenced, so there is nothing to keep.
        if (!attributes.TryGet("id", out string? id))
        {
            return;
        }

        // A repeated id replaces, which is what a later definition means.
        document.Gradients[id] = gradient;
    }

    private static void ParseGradientStops(ReadOnlySpan<char> content, ref int pos,
        SVGGradient gradient)
    {
        while (pos < content.Length)
        {
            SVGScan.SkipWhitespace(content, ref pos);

            if (((pos + 1) < content.Length) && (content[pos] == '<') && (content[pos + 1] == '/'))
            {
                break;
            }

            if ((pos >= content.Length) || (content[pos] != '<'))
            {
                pos++;
                continue;
            }

            int saved = pos;
            pos++;
            SVGScan.SkipWhitespace(content, ref pos);

            int tagStart = pos;
            while ((pos < content.Length) && (content[pos] != ' ') && (content[pos] != '>')
                && (content[pos] != '/') && (content[pos] != '\t') && (content[pos] != '\n'))
            {
                pos++;
            }

            if (!SVGScan.EqualsIgnoreCase(content.Slice(tagStart, pos - tagStart), "stop"))
            {
                pos = saved;
                SkipTag(content, ref pos);
                continue;
            }

            SVGAttributes attributes = new SVGAttributes();

            // Past the stop's '>' or '/>'.
            ParseAttributes(content, ref pos, attributes);

            gradient.Stops.Add(ReadStop(attributes));
        }

        SkipClosingTag(content, ref pos);
    }

    private static GradientStop ReadStop(SVGAttributes attributes)
    {
        float offset = attributes.Fraction("offset", 0.0f);

        Color color = Color.Black;
        float alpha = 1.0f;

        if (attributes.TryGet("stop-color", out string? colorText)
            && SVGColorParser.Parse(colorText).TryGetValue(out Color parsedColor))
        {
            color = parsedColor;
        }

        if (attributes.TryGet("stop-opacity", out string? alphaText)
            && SVGAttributes.ParseNumber(alphaText).TryGetValue(out float parsedAlpha))
        {
            alpha = parsedAlpha;
        }

        // The style form OVERRIDES the attributes, because a style declaration wins in CSS and
        // that is the form most editors export.
        if (attributes.TryGet("style", out string? style))
        {
            ReadStopStyle(style, ref color, ref alpha);
        }

        // The opacity MULTIPLIES whatever alpha the colour already carried, so a colour with alpha
        // and a stop-opacity compose rather than one replacing the other.
        color.A *= alpha;
        return new GradientStop(offset, color);
    }

    /// The two stop properties out of a style attribute.
    ///
    /// A minimal splitter rather than a CSS parser: these are the only two declarations that mean
    /// anything on a stop.
    private static void ReadStopStyle(ReadOnlySpan<char> style, ref Color color, ref float alpha)
    {
        int i = 0;
        while (i < style.Length)
        {
            int end = i;
            while ((end < style.Length) && (style[end] != ';'))
            {
                end++;
            }

            ReadOnlySpan<char> declaration = style.Slice(i, end - i);
            int colon = 0;
            while ((colon < declaration.Length) && (declaration[colon] != ':'))
            {
                colon++;
            }

            if (colon < declaration.Length)
            {
                ReadOnlySpan<char> name = SVGScan.Trim(declaration.Slice(0, colon));
                ReadOnlySpan<char> value = SVGScan.Trim(declaration.Slice(colon + 1));

                if (SVGScan.EqualsIgnoreCase(name, "stop-color"))
                {
                    if (SVGColorParser.Parse(value).TryGetValue(out Color parsed))
                    {
                        color = parsed;
                    }
                }
                else if (SVGScan.EqualsIgnoreCase(name, "stop-opacity")
                    && SVGAttributes.ParseNumber(value).TryGetValue(out float parsedAlpha))
                {
                    alpha = parsedAlpha;
                }
            }

            i = end + 1;
        }
    }

    // === the tag scanning ===

    /// Advances to just past the named tag's name. False when it is not there.
    private static bool FindTag(ReadOnlySpan<char> content, ref int pos,
        ReadOnlySpan<char> tagName)
    {
        while (pos < content.Length)
        {
            if (content[pos] == '<')
            {
                int start = pos + 1;
                int end = start;
                while ((end < content.Length) && (content[end] != ' ') && (content[end] != '>')
                    && (content[end] != '/'))
                {
                    end++;
                }

                if (SVGScan.EqualsIgnoreCase(content.Slice(start, end - start), tagName))
                {
                    pos = end;
                    return true;
                }
            }

            pos++;
        }

        return false;
    }

    /// Reads a tag's attributes and its end ('&gt;' or '/&gt;'), leaving `pos` past it. True when
    /// the tag closed itself: the caller cannot tell from the text before `pos`, which is the
    /// '&gt;'.
    ///
    /// An attribute with no value is SKIPPED rather than stored empty, because the reader only
    /// ever asks for ones that carry a value.
    private static bool ParseAttributes(ReadOnlySpan<char> content, ref int pos,
        SVGAttributes attributes)
    {
        while (pos < content.Length)
        {
            SVGScan.SkipWhitespace(content, ref pos);

            if ((pos >= content.Length) || (content[pos] == '>') || (content[pos] == '/'))
            {
                if ((pos < content.Length) && (content[pos] == '/'))
                {
                    pos++;
                    if ((pos < content.Length) && (content[pos] == '>'))
                    {
                        pos++;
                    }

                    return true;
                }

                if ((pos < content.Length) && (content[pos] == '>'))
                {
                    pos++;
                }

                return false;
            }

            int nameStart = pos;
            while ((pos < content.Length) && (content[pos] != '=') && (content[pos] != ' ')
                && (content[pos] != '>'))
            {
                pos++;
            }

            ReadOnlySpan<char> name = content.Slice(nameStart, pos - nameStart);

            SVGScan.SkipWhitespace(content, ref pos);
            if ((pos >= content.Length) || (content[pos] != '='))
            {
                continue;
            }

            pos++;
            SVGScan.SkipWhitespace(content, ref pos);

            // Either quote, because both are legal and editors use both.
            if ((pos >= content.Length) || ((content[pos] != '"') && (content[pos] != '\'')))
            {
                continue;
            }

            char quote = content[pos];
            pos++;

            int valueStart = pos;
            while ((pos < content.Length) && (content[pos] != quote))
            {
                pos++;
            }

            attributes.Add(name, content.Slice(valueStart, pos - valueStart));

            if (pos < content.Length)
            {
                pos++;
            }
        }

        return false;
    }

    /// Steps over a tag AND EVERYTHING INSIDE IT.
    ///
    /// Skipping only the opening tag would leave an unrecognised element's children at this
    /// level, and its closing tag would then end the level: a `metadata` or `style` block near the
    /// top of an editor's file would drop every sibling after it, which in practice is the whole
    /// drawing.
    private static void SkipTag(ReadOnlySpan<char> content, ref int pos)
    {
        if (SkipComment(content, ref pos))
        {
            return;
        }

        // The name is read before the cursor moves, because the cursor has to end past the
        // opening bracket either way.
        int nameStart = ((pos < content.Length) && (content[pos] == '<')) ? pos + 1 : pos;
        int cursor = nameStart;
        while ((cursor < content.Length) && !IsNameEnd(content[cursor]))
        {
            cursor++;
        }

        ReadOnlySpan<char> name = content.Slice(nameStart, cursor - nameStart);

        bool selfClosing = ScanToTagEnd(content, ref pos);

        // An empty element has no body, and neither does a declaration or a doctype, which have no
        // closing tag to look for.
        if (selfClosing || name.IsEmpty || (name[0] == '?') || (name[0] == '!'))
        {
            return;
        }

        // Same named elements NEST, so the first closing tag is not necessarily the match. Only a
        // tag of THIS name moves the depth: a self closing child of any other name once closed a
        // level, ending the skip early and dropping the siblings after it.
        int depth = 1;
        while ((pos < content.Length) && (depth > 0))
        {
            if (content[pos] != '<')
            {
                pos++;
                continue;
            }

            if (SkipComment(content, ref pos)
                || SkipDelimited(content, ref pos, "<![CDATA[", "]]>")
                || SkipDelimited(content, ref pos, "<?", "?>"))
            {
                continue;
            }

            bool closing = ((pos + 1) < content.Length) && (content[pos + 1] == '/');
            bool sameName = closing
                ? NameAt(content, pos + 2, name)
                : NameAt(content, pos + 1, name);
            bool emptyElement = ScanToTagEnd(content, ref pos);
            if (sameName)
            {
                if (closing)
                {
                    depth--;
                }
                else if (!emptyElement)
                {
                    depth++;
                }
            }
        }
    }

    /// Moves `pos` from a tag's '&lt;' to just past its '&gt;', a '&gt;' inside a quoted attribute
    /// value not counting. True when the tag closed itself with '/&gt;'.
    private static bool ScanToTagEnd(ReadOnlySpan<char> content, ref int pos)
    {
        char quote = (char)0;
        char last = (char)0;
        while (pos < content.Length)
        {
            char c = content[pos];
            if (quote != (char)0)
            {
                if (c == quote)
                {
                    quote = (char)0;
                }
            }
            else if ((c == '"') || (c == '\''))
            {
                quote = c;
            }
            else if (c == '>')
            {
                pos++;
                return last == '/';
            }

            if (!char.IsWhiteSpace(c))
            {
                last = c;
            }

            pos++;
        }

        return false;
    }

    /// Steps over a section from `open` to `close` (CDATA, a processing instruction), which can
    /// hold anything, brackets included. False when none starts at `pos`.
    private static bool SkipDelimited(ReadOnlySpan<char> content, ref int pos,
        ReadOnlySpan<char> open, ReadOnlySpan<char> close)
    {
        if (!Matches(content, pos, open))
        {
            return false;
        }

        pos += open.Length;
        while (pos < content.Length)
        {
            if (Matches(content, pos, close))
            {
                pos += close.Length;
                return true;
            }

            pos++;
        }

        return true;
    }

    /// A comment ends at `--&gt;` and can hold anything up to it, brackets included, so it is
    /// stepped over as one unit rather than read as a tag.
    private static bool SkipComment(ReadOnlySpan<char> content, ref int pos)
    {
        if (!Matches(content, pos, "<!--"))
        {
            return false;
        }

        pos += 4;
        while (pos < content.Length)
        {
            if (Matches(content, pos, "-->"))
            {
                pos += 3;
                return true;
            }

            pos++;
        }

        return true;
    }

    private static bool IsNameEnd(char c) =>
        (c == ' ') || (c == '>') || (c == '/') || (c == '\t') || (c == '\n') || (c == '\r');

    private static bool Matches(ReadOnlySpan<char> content, int at, ReadOnlySpan<char> literal)
    {
        if ((at < 0) || ((at + literal.Length) > content.Length))
        {
            return false;
        }

        return content.Slice(at, literal.Length).SequenceEqual(literal);
    }

    /// True when `name` sits at `at` as a WHOLE tag name rather than as the start of a longer one,
    /// so a linearGradient does not close a line.
    private static bool NameAt(ReadOnlySpan<char> content, int at, ReadOnlySpan<char> name)
    {
        if ((at < 0) || ((at + name.Length) > content.Length))
        {
            return false;
        }

        if (!SVGScan.EqualsIgnoreCase(content.Slice(at, name.Length), name))
        {
            return false;
        }

        int after = at + name.Length;
        return (after >= content.Length) || IsNameEnd(content[after]);
    }

    /// Steps over a closing tag when one is next.
    ///
    /// The NAME is not checked: the reader is positional, and a mismatched close in a malformed
    /// file would leave it stuck rather than recovering.
    private static void SkipClosingTag(ReadOnlySpan<char> content, ref int pos)
    {
        SVGScan.SkipWhitespace(content, ref pos);
        if (((pos + 1) >= content.Length) || (content[pos] != '<') || (content[pos + 1] != '/'))
        {
            return;
        }

        pos += 2;
        while ((pos < content.Length) && (content[pos] != '>'))
        {
            pos++;
        }

        if (pos < content.Length)
        {
            pos++;
        }
    }

    /// One number from a whitespace or comma separated list, such as a points attribute.
    private static bool ScanListNumber(ReadOnlySpan<char> text, ref int pos, out float value)
    {
        value = 0.0f;

        while ((pos < text.Length) && ((text[pos] == ' ') || (text[pos] == '\t')
            || (text[pos] == ',') || (text[pos] == '\n') || (text[pos] == '\r')))
        {
            pos++;
        }

        if (pos >= text.Length)
        {
            return false;
        }

        return SVGScan.ScanNumber(text, ref pos, out value);
    }

    /// Inner text with runs of whitespace collapsed to single spaces, then trimmed.
    private static string CollapseText(ReadOnlySpan<char> innerText)
    {
        StringBuilder text = new StringBuilder(innerText.Length);
        foreach (char c in innerText)
        {
            if ((c == '\n') || (c == '\r') || (c == '\t'))
            {
                // One space per RUN, so text laid out across several lines reads as one line
                // rather than carrying the file's indentation.
                if ((text.Length > 0) && (text[text.Length - 1] != ' '))
                {
                    text.Append(' ');
                }

                continue;
            }

            text.Append(c);
        }

        return text.ToString().Trim();
    }
}
