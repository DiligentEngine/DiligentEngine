using System;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.Fonts.DistanceField.Baker;
using Diligent.Fonts.TrueType;
using Diligent.VG;
using Diligent.VG.SVG;
using CoreMath = Diligent.Core.Math;
using SampleImage = Diligent.Imaging.Image;

namespace Diligent.Samples.VGSandbox;

/// Everything the sandbox draws, and the content it draws with.
///
/// Separate from the application because none of it touches a device: a scene is a series of
/// calls into a VGContext, which is what makes the whole demo testable and what keeps the
/// application to bringing a window and a renderer up.
public sealed class SandboxScene : IDisposable
{
    private readonly TrueTypeFontService m_fontService = new TrueTypeFontService();

    private SampleImage? m_checker;
    private SVGDocument? m_badge;
    private SVGDocument? m_icon;

    private CachedFont? m_fontSmall;
    private CachedFont? m_fontMedium;
    private CachedFont? m_fontLarge;

    /// A distance field atlas baked once, sampled crisp at any scale.
    private CachedFont? m_fontDistanceField;

    public IFontService FontService => m_fontService;

    /// False when this checkout has no font asset, which only costs the text panels.
    public bool HasFonts => m_fontSmall != null;

    /// Loads what it can find. MISSING CONTENT IS SKIPPED rather than fatal: the geometry panels
    /// are the point of the sandbox, and they need nothing off disk.
    public void Initialize()
    {
        if (SandboxContent.FindFile(SandboxContent.FontFile, out string fontPath))
        {
            LoadSize(fontPath, 14.0f);
            LoadSize(fontPath, 20.0f);
            LoadSize(fontPath, 36.0f);
            m_fontSmall = m_fontService.GetFont("Roboto", 14.0f);
            m_fontMedium = m_fontService.GetFont("Roboto", 20.0f);
            m_fontLarge = m_fontService.GetFont("Roboto", 36.0f);

            DistanceFieldFonts.Initialize();
            FontLoadOptions options = FontLoadOptions.DistanceField();
            options.PixelHeight = 48.0f;
            options.AtlasWidth = 1024;
            options.AtlasHeight = 1024;
            if (m_fontService.LoadFont("RobotoDF", fontPath, options) == FontLoadResult.Success)
            {
                m_fontDistanceField = m_fontService.GetFont("RobotoDF", 48.0f);
            }
        }
        else
        {
            Console.Error.WriteLine($"VGSandbox: '{SandboxContent.FontFile}' was not found, "
                + "so the text panels are skipped");
        }

        m_checker = SampleImage.CreateCheckerboard(128, new Color32(230, 230, 230, 255),
            new Color32(60, 60, 70, 255), 16);

        // The badge disc is filled from an SVG radial gradient declared in a defs block and
        // referenced by url(), which is the gradient pass through's visible proof: the tinted
        // copy beside it must come out FLAT.
        m_badge = LoadDocument("""
            <svg viewBox="0 0 100 100">
            <defs><radialGradient id="disc" cx="0.35" cy="0.3" r="0.8">
            <stop offset="0%" stop-color="#5A9BE8"/>
            <stop offset="100%" stop-color="#1E4E96"/>
            </radialGradient></defs>
            <circle cx="50" cy="50" r="45" fill="url(#disc)" stroke="#1A4A90" stroke-width="3"/>
            <circle cx="50" cy="50" r="30" fill="none" stroke="#4A9AFF" stroke-width="1.5" opacity="0.6"/>
            <text x="50" y="58" text-anchor="middle" font-size="28" font-weight="bold" fill="#FFFFFF">VG</text>
            </svg>
            """);

        m_icon = LoadDocument("""
            <svg viewBox="0 0 24 24">
            <path d="M12 2L15.09 8.26L22 9.27L17 14.14L18.18 21.02L12 17.77L5.82 21.02L7 14.14L2 9.27L8.91 8.26L12 2Z" fill="#FFD700" stroke="#B8960F" stroke-width="0.8"/>
            <text x="12" y="14" text-anchor="middle" font-size="6" fill="#8B6914">5</text>
            </svg>
            """);
    }

    /// The service's faces go before the backends that made them are unregistered.
    public void Dispose()
    {
        m_fontService.Dispose();
        DistanceFieldFonts.Shutdown();
    }

    // ---- the scene ----

    public void Draw(VGContext vg, float w, float h, float t)
    {
        ArgumentNullException.ThrowIfNull(vg);

        DrawLineWidths(vg, 10, 10);
        DrawLineCaps(vg, 10, 230);
        DrawEyes(vg, w - 250, 10, 150, 100, t);
        DrawLineJoins(vg, 10, 290, 500, 50, t);
        DrawColorWheel(vg, w - 280, 120, 250, 250, t);
        DrawGraph(vg, 0, h - 180, w, 180, t);
        DrawScissor(vg, 20, h - 220, t);
        DrawImages(vg, 150, 20, t);
        DrawTextPanel(vg, 150, 170, t);
        DrawUIConvenience(vg, 150, 340);
        DrawImmediatePath(vg, 150, 410, t);
        DrawSVG(vg, 150, 470);
        DrawDistanceFieldText(vg, w - 280, 390, t);
        DrawFillCorrectness(vg, 560, 340, t);
    }

    // ---- colour ----

    public static Color HSLToColor(float h, float s, float l)
    {
        float hue = h - (int)h;
        if (hue < 0.0f)
        {
            hue += 1.0f;
        }

        if (s <= 0.0f)
        {
            return GC((byte)(l * 255.0f), (byte)(l * 255.0f), (byte)(l * 255.0f));
        }

        float q = (l < 0.5f) ? (l * (1.0f + s)) : (l + s - (l * s));
        float p = (2.0f * l) - q;
        return GC(
            (byte)(HueToRGB(p, q, hue + (1.0f / 3.0f)) * 255.0f),
            (byte)(HueToRGB(p, q, hue) * 255.0f),
            (byte)(HueToRGB(p, q, hue - (1.0f / 3.0f)) * 255.0f));
    }

    /// An sRGB authored byte colour, which is how every colour in this scene is written.
    private static Color GC(byte r, byte g, byte b, byte a = 255) =>
        CoreMath.ToColor(new Color32(r, g, b, a));

    private static float HueToRGB(float p, float q, float t)
    {
        float hue = t;
        if (hue < 0.0f)
        {
            hue += 1.0f;
        }

        if (hue > 1.0f)
        {
            hue -= 1.0f;
        }

        if (hue < (1.0f / 6.0f))
        {
            return p + ((q - p) * 6.0f * hue);
        }

        if (hue < 0.5f)
        {
            return q;
        }

        if (hue < (2.0f / 3.0f))
        {
            return p + ((q - p) * ((2.0f / 3.0f) - hue) * 6.0f);
        }

        return p;
    }

    private static SVGDocument? LoadDocument(string markup) =>
        SVGLoader.Load(markup).ValueOr(null!);

    // ---- helpers over the builder, which hands back a path ----

    private static void FillBuilt(VGContext vg, PathBuilder builder, Color color,
        FillRule fillRule = FillRule.EvenOdd) =>
        vg.FillPath(builder.ToPath(), color, fillRule);

    private static void FillBuilt(VGContext vg, PathBuilder builder, IVGFill fill,
        FillRule fillRule = FillRule.EvenOdd) =>
        vg.FillPath(builder.ToPath(), fill, fillRule);

    private static void StrokeBuilt(VGContext vg, PathBuilder builder, Color color,
        StrokeStyle style) =>
        vg.StrokePath(builder.ToPath(), color, style);

    private void LoadSize(string path, float pixelHeight)
    {
        FontLoadOptions options = FontLoadOptions.ExtendedLatin();
        options.PixelHeight = pixelHeight;
        if (m_fontService.LoadFont("Roboto", path, options) != FontLoadResult.Success)
        {
            Console.Error.WriteLine($"VGSandbox: Roboto at {pixelHeight}px did not load");
        }
    }

    /// Twenty hairlines from a tenth of a pixel up, which is where a stroker either holds its
    /// width or collapses.
    private static void DrawLineWidths(VGContext vg, float x, float y)
    {
        for (int i = 0; i < 20; i++)
        {
            float width = (i + 0.5f) * 0.1f;
            PathBuilder builder = new PathBuilder();
            builder.MoveTo(x, y + (i * 10.0f));
            builder.LineTo(x + 100.0f, y + (i * 10.0f));
            StrokeBuilt(vg, builder, GC(255, 255, 255), new StrokeStyle(width));
        }
    }

    /// Each cap over a hairline of the same line, so the overhang a square or round cap adds is
    /// visible against where the geometry actually ends.
    private static void DrawLineCaps(VGContext vg, float x, float y)
    {
        VGLineCap[] caps = [VGLineCap.Butt, VGLineCap.Round, VGLineCap.Square];
        for (int i = 0; i < 3; i++)
        {
            float lineY = y + (i * 14.0f);

            PathBuilder thick = new PathBuilder();
            thick.MoveTo(x, lineY);
            thick.LineTo(x + 80.0f, lineY);
            StrokeBuilt(vg, thick, GC(255, 255, 255, 160),
                new StrokeStyle(8.0f, caps[i], VGLineJoin.Miter));

            PathBuilder hairline = new PathBuilder();
            hairline.MoveTo(x, lineY);
            hairline.LineTo(x + 80.0f, lineY);
            StrokeBuilt(vg, hairline, GC(0, 192, 255), new StrokeStyle(1.0f));
        }
    }

    /// Two eyes tracking a moving point: nested ellipses, radial and linear gradients, and the
    /// convenience circles.
    private static void DrawEyes(VGContext vg, float x, float y, float w, float h, float t)
    {
        float ex = w * 0.23f;
        float ey = h * 0.5f;
        float br = MathF.Min(ex, ey) * 0.5f;
        float lookX = x + (w * 0.5f) + (MathF.Cos(t * 0.8f) * w * 0.3f);
        float lookY = y + (h * 0.5f) + (MathF.Sin(t * 0.6f) * h * 0.4f);

        for (int side = 0; side < 2; side++)
        {
            float cx = x + ex + (side * (w - (ex * 2.0f)));
            float cy = y + ey;

            // Shadow.
            {
                PathBuilder builder = new PathBuilder();
                ShapeBuilder.BuildEllipse(new Float2(cx + 1.0f, cy + 2.0f), ex + 1.0f, ey + 1.0f,
                    builder);
                VGRadialGradientFill fill = new VGRadialGradientFill(new Float2(cx, cy),
                    MathF.Max(ex, ey));
                fill.AddStop(0.0f, GC(0, 0, 0, 40));
                fill.AddStop(1.0f, GC(0, 0, 0, 0));
                FillBuilt(vg, builder, fill);
            }

            // White.
            {
                PathBuilder builder = new PathBuilder();
                ShapeBuilder.BuildEllipse(new Float2(cx, cy), ex, ey, builder);
                VGLinearGradientFill fill = new VGLinearGradientFill(
                    new Float2(cx, cy - (ey * 0.5f)), new Float2(cx, cy + (ey * 0.5f)));
                fill.AddStop(0.0f, GC(255, 255, 255));
                fill.AddStop(1.0f, GC(220, 220, 220));
                FillBuilt(vg, builder, fill);
            }

            // Iris, which tracks the look at point.
            {
                float dx = lookX - cx;
                float dy = lookY - cy;
                float distance = MathF.Sqrt((dx * dx) + (dy * dy));
                if (distance > 1.0f)
                {
                    dx /= distance;
                    dy /= distance;
                }

                float irisX = cx + (dx * (ex - br) * 0.4f);
                float irisY = cy + (dy * (ey - br) * 0.5f);

                PathBuilder builder = new PathBuilder();
                ShapeBuilder.BuildCircle(new Float2(irisX, irisY), br, builder);
                VGRadialGradientFill fill = new VGRadialGradientFill(new Float2(irisX, irisY),
                    br);
                fill.AddStop(0.0f, GC(60, 90, 160));
                fill.AddStop(0.7f, GC(30, 50, 90));
                fill.AddStop(1.0f, GC(20, 30, 60));
                FillBuilt(vg, builder, fill);

                vg.FillCircle(new Float2(irisX, irisY), br * 0.45f, GC(20, 20, 20));
                vg.FillCircle(new Float2(irisX - (br * 0.25f), irisY - (br * 0.2f)), br * 0.15f,
                    GC(255, 255, 255, 200));
            }
        }
    }

    /// Every join over every cap, on a hinge that keeps moving so the miter limit is crossed and
    /// recrossed.
    private static void DrawLineJoins(VGContext vg, float x, float y, float w, float h, float t)
    {
        const float S = 30.0f;
        VGLineJoin[] joins = [VGLineJoin.Miter, VGLineJoin.Round, VGLineJoin.Bevel];
        VGLineCap[] caps = [VGLineCap.Butt, VGLineCap.Round, VGLineCap.Square];

        for (int i = 0; i < 3; i++)
        {
            for (int j = 0; j < 3; j++)
            {
                float fx = x + (((i * 3.0f) + j) * (w / 9.0f)) + (S * 0.5f);
                float fy = y + (h * 0.5f);

                PathBuilder builder = new PathBuilder();
                builder.MoveTo(fx + ((-S * 0.25f) + (MathF.Cos(t * 0.3f) * S * 0.5f)),
                    fy + (MathF.Sin(t * 0.3f) * S * 0.5f));
                builder.LineTo(fx - (S * 0.25f), fy);
                builder.LineTo(fx + (S * 0.25f), fy);
                builder.LineTo(fx + ((S * 0.25f) + (MathF.Cos(-t * 0.3f) * S * 0.5f)),
                    fy + (MathF.Sin(-t * 0.3f) * S * 0.5f));

                Path path = builder.ToPath();
                vg.StrokePath(path, GC(0, 0, 0, 160),
                    new StrokeStyle(S * 0.3f, caps[j], joins[i]));
                vg.StrokePath(path, GC(0, 192, 255),
                    new StrokeStyle(1.0f, VGLineCap.Butt, VGLineJoin.Miter));
            }
        }
    }

    /// Thirty six gradient wedges around a ring, with a selector and the saturation triangle:
    /// many small gradient fills in one frame.
    private static void DrawColorWheel(VGContext vg, float x, float y, float w, float h, float t)
    {
        float cx = x + (w * 0.5f);
        float cy = y + (h * 0.5f);
        float outer = (MathF.Min(w, h) * 0.5f) - 5.0f;
        float inner = outer - 20.0f;
        float hue = MathF.Sin(t * 0.12f) * CoreMath.TwoPi;

        const int SegmentCount = 36;
        float segmentAngle = CoreMath.TwoPi / SegmentCount;
        for (int i = 0; i < SegmentCount; i++)
        {
            float a0 = (i * segmentAngle) - (segmentAngle * 0.5f);
            float a1 = a0 + segmentAngle;

            PathBuilder builder = new PathBuilder();
            const int Steps = 4;
            for (int s = 0; s <= Steps; s++)
            {
                float a = a0 + ((a1 - a0) * ((float)s / Steps));
                float px = cx + (MathF.Cos(a) * outer);
                float py = cy + (MathF.Sin(a) * outer);
                if (s == 0)
                {
                    builder.MoveTo(px, py);
                }
                else
                {
                    builder.LineTo(px, py);
                }
            }

            for (int s = Steps; s >= 0; s--)
            {
                float a = a0 + ((a1 - a0) * ((float)s / Steps));
                builder.LineTo(cx + (MathF.Cos(a) * inner), cy + (MathF.Sin(a) * inner));
            }

            builder.Close();

            float mid = (inner + outer) * 0.5f;
            VGLinearGradientFill fill = new VGLinearGradientFill(
                new Float2(cx + (MathF.Cos(a0) * mid), cy + (MathF.Sin(a0) * mid)),
                new Float2(cx + (MathF.Cos(a1) * mid), cy + (MathF.Sin(a1) * mid)));
            fill.AddStop(0.0f, HSLToColor(a0 / CoreMath.TwoPi, 1.0f, 0.5f));
            fill.AddStop(1.0f, HSLToColor(a1 / CoreMath.TwoPi, 1.0f, 0.5f));
            FillBuilt(vg, builder, fill);
        }

        // The selector on the ring.
        {
            vg.PushState();
            vg.Translate(cx, cy);
            vg.Rotate(hue);

            PathBuilder builder = new PathBuilder();
            builder.MoveTo(inner - 1.0f, -3.0f);
            builder.LineTo(outer + 1.0f, -3.0f);
            builder.LineTo(outer + 1.0f, 3.0f);
            builder.LineTo(inner - 1.0f, 3.0f);
            builder.Close();
            StrokeBuilt(vg, builder, GC(255, 255, 255, 192), new StrokeStyle(2.0f));

            vg.PopState();
        }

        // The saturation triangle, filled twice: the hue ramp, then a darkening ramp over it.
        {
            float r = inner - 6.0f;
            float ax = cx + (MathF.Cos(hue + (CoreMath.TwoPi / 3.0f)) * r);
            float ay = cy + (MathF.Sin(hue + (CoreMath.TwoPi / 3.0f)) * r);
            float bx = cx + (MathF.Cos(hue - (CoreMath.TwoPi / 3.0f)) * r);
            float by = cy + (MathF.Sin(hue - (CoreMath.TwoPi / 3.0f)) * r);
            float hx = cx + (MathF.Cos(hue) * r);
            float hy = cy + (MathF.Sin(hue) * r);
            Color hueColor = HSLToColor(hue / CoreMath.TwoPi, 1.0f, 0.5f);

            PathBuilder builder = new PathBuilder();
            builder.MoveTo(ax, ay);
            builder.LineTo(bx, by);
            builder.LineTo(hx, hy);
            builder.Close();
            Path path = builder.ToPath();

            VGLinearGradientFill toHue = new VGLinearGradientFill(new Float2(ax, ay),
                new Float2(hx, hy));
            toHue.AddStop(0.0f, GC(255, 255, 255));
            toHue.AddStop(1.0f, hueColor);
            vg.FillPath(path, toHue);

            VGLinearGradientFill toBlack = new VGLinearGradientFill(
                new Float2((ax + bx) * 0.5f, (ay + by) * 0.5f), new Float2(hx, hy));
            toBlack.AddStop(0.0f, GC(0, 0, 0, 128));
            toBlack.AddStop(1.0f, GC(0, 0, 0, 0));
            vg.FillPath(path, toBlack);

            vg.StrokePath(path, GC(0, 0, 0, 64), new StrokeStyle(2.0f));

            float selX = ax + ((hx - ax) * 0.3f) + ((bx - ax) * 0.4f);
            float selY = ay + ((hy - ay) * 0.3f) + ((by - ay) * 0.4f);
            vg.StrokeCircle(new Float2(selX, selY), 5.0f, GC(255, 255, 255, 192), 2.0f);
            vg.FillCircle(new Float2(selX, selY), 3.5f, hueColor);
        }
    }

    /// An area chart: a curved ribbon under a stroked spline, with shadowed dots.
    private static void DrawGraph(VGContext vg, float x, float y, float w, float h, float t)
    {
        float[] samples = new float[6];
        for (int i = 0; i < 6; i++)
        {
            float raw = (1.0f
                + MathF.Sin((t * 1.2345f) + (i * 0.33457f) + (i * i * 0.12f))
                + MathF.Sin((t * 0.68363f) + (i * 1.3f))
                + MathF.Sin((t * 1.1642f) + (i * i * 0.54f))) * 0.25f;

            // Clamped at zero. The raw value reaches -0.5, and a negative sample puts the curve
            // BELOW the baseline, so the ribbon self intersects and ear clipping emits slivers:
            // the stray lines the original sample drew.
            samples[i] = MathF.Max(0.0f, raw);
        }

        float dx = w / 5.0f;

        // The filled area under the curve.
        {
            PathBuilder builder = new PathBuilder();
            builder.MoveTo(x, y + h);
            for (int i = 0; i < 6; i++)
            {
                float sx = x + (i * dx);
                float sy = y + (h * (1.0f - (samples[i] * 0.8f)));
                if (i == 0)
                {
                    builder.LineTo(sx, sy);
                    continue;
                }

                float px = x + ((i - 1) * dx);
                float py = y + (h * (1.0f - (samples[i - 1] * 0.8f)));
                builder.CubicTo(px + (dx * 0.5f), py, sx - (dx * 0.5f), sy, sx, sy);
            }

            builder.LineTo(x + w, y + h);
            builder.Close();

            VGLinearGradientFill fill = new VGLinearGradientFill(new Float2(x, y),
                new Float2(x, y + h));
            fill.AddStop(0.0f, GC(0, 160, 192, 128));
            fill.AddStop(1.0f, GC(0, 160, 192, 16));
            FillBuilt(vg, builder, fill);
        }

        // The curve itself, with a dropped shadow copy under it.
        {
            PathBuilder builder = new PathBuilder();
            for (int i = 0; i < 6; i++)
            {
                float sx = x + (i * dx);
                float sy = y + (h * (1.0f - (samples[i] * 0.8f)));
                if (i == 0)
                {
                    builder.MoveTo(sx, sy);
                    continue;
                }

                float px = x + ((i - 1) * dx);
                float py = y + (h * (1.0f - (samples[i - 1] * 0.8f)));
                builder.CubicTo(px + (dx * 0.5f), py, sx - (dx * 0.5f), sy, sx, sy);
            }

            Path path = builder.ToPath();

            vg.PushState();
            vg.Translate(0, 2);
            vg.StrokePath(path, GC(0, 0, 0, 32),
                new StrokeStyle(3.0f, VGLineCap.Round, VGLineJoin.Round));
            vg.PopState();
            vg.StrokePath(path, GC(0, 160, 192),
                new StrokeStyle(3.0f, VGLineCap.Round, VGLineJoin.Round));
        }

        for (int i = 0; i < 6; i++)
        {
            float sx = x + (i * dx);
            float sy = y + (h * (1.0f - (samples[i] * 0.8f)));

            PathBuilder builder = new PathBuilder();
            ShapeBuilder.BuildCircle(new Float2(sx, sy + 2.0f), 4.0f, builder);
            VGRadialGradientFill shadow = new VGRadialGradientFill(new Float2(sx, sy + 2.0f),
                6.0f);
            shadow.AddStop(0.0f, GC(0, 0, 0, 32));
            shadow.AddStop(1.0f, GC(0, 0, 0, 0));
            FillBuilt(vg, builder, shadow);

            vg.FillCircle(new Float2(sx, sy), 4.0f, GC(0, 160, 192));
            vg.FillCircle(new Float2(sx, sy), 2.0f, GC(220, 240, 255));
        }
    }

    /// Rectangular clipping under a rotation: a clip is in the space it was pushed in, and
    /// popping one restores exactly what was clipped before.
    private static void DrawScissor(VGContext vg, float x, float y, float t)
    {
        vg.PushState();
        vg.Translate(x, y);
        vg.Rotate(5.0f * CoreMath.Pi / 180.0f);
        vg.FillRect(new Rectangle(-20, -20, 60, 40), GC(255, 0, 0));

        vg.PushClipRect(new Rectangle(-20, -20, 60, 40));
        vg.Translate(40, 0);
        vg.Rotate(MathF.Sin(t) * 0.15f);

        vg.PopClip();
        vg.FillRect(new Rectangle(-20, -10, 60, 30), GC(255, 128, 0, 64));

        vg.PushClipRect(new Rectangle(-60, -30, 60, 40));
        vg.FillRect(new Rectangle(-20, -10, 60, 30), GC(255, 128, 0));
        vg.PopClip();

        vg.PopState();
    }

    /// Every image draw: at its own size, stretched, tinted, a sub rectangle, and rotated.
    private void DrawImages(VGContext vg, float x, float y, float t)
    {
        if (m_checker == null)
        {
            return;
        }

        float tw = m_checker.Width;
        float th = m_checker.Height;

        vg.DrawImage(m_checker, new Float2(x, y));
        vg.DrawImage(m_checker, new Rectangle(x + 140, y, 80, 50));
        vg.DrawImage(m_checker, new Rectangle(x + 230, y, 80, 80), new Rectangle(0, 0, tw, th),
            GC(255, 120, 120, 220));
        vg.DrawImage(m_checker, new Rectangle(x + 320, y, 80, 80), new Rectangle(0, 0, 64, 64),
            Color.White);

        vg.PushState();
        vg.Translate(x + 450, y + 40);
        vg.Rotate(t * 0.6f);
        vg.DrawImage(m_checker, new Rectangle(-40, -40, 80, 80));
        vg.PopState();
    }

    private void DrawTextPanel(VGContext vg, float x, float y, float t)
    {
        if (!HasFonts)
        {
            return;
        }

        vg.DrawText("VG text rendering", m_fontLarge, new Float2(x, y + 30), GC(240, 240, 245));
        vg.DrawText("Medium size - the quick brown fox", m_fontMedium, new Float2(x, y + 60),
            GC(180, 200, 255));
        vg.DrawText("small caption @ 14px", m_fontSmall, new Float2(x, y + 82),
            GC(160, 170, 180));

        byte pulse = (byte)(160.0f + (MathF.Sin(t * 2.0f) * 60.0f));
        vg.DrawText("pulsing tint", m_fontMedium, new Float2(x, y + 108), GC(255, pulse, 80));

        Rectangle boxRect = new Rectangle(x + 350, y + 50, 200, 60);
        vg.StrokeRect(boxRect, GC(80, 100, 120), 1.0f);
        vg.DrawText("centered", m_fontMedium, boxRect, TextAlignment.Center, VerticalAlignment.Middle,
            GC(220, 220, 220));

        vg.PushState();
        vg.Translate(x + 280, y + 130);
        vg.Rotate(MathF.Sin(t * 0.7f) * 0.3f);
        vg.DrawText("rotated!", m_fontLarge, new Float2(-60, 10), GC(120, 255, 160));
        vg.PopState();
    }

    /// One distance field atlas at three scales. A rasterised atlas blurs when it is scaled; this
    /// one stays sharp, which is the whole reason for the mode.
    private void DrawDistanceFieldText(VGContext vg, float x, float y, float t)
    {
        if (m_fontDistanceField == null)
        {
            return;
        }

        if (m_fontSmall != null)
        {
            vg.DrawText("Distance Field Text (one atlas, multiple scales):", m_fontSmall,
                new Float2(x, y + 12), GC(180, 180, 190));
        }

        FontMetrics metrics = m_fontDistanceField.Font!.Metrics;
        float ascent = metrics.Ascent;
        float lineHeight = metrics.LineHeight;

        // Native size, which is where the baseline and the descenders have to land.
        vg.DrawText("Typography", m_fontDistanceField, new Float2(x, y + 20 + ascent),
            GC(255, 220, 100));

        // Minified.
        vg.PushState();
        vg.Translate(x, y + 20 + ascent + lineHeight + 4.0f);
        vg.Scale(0.6f, 0.6f);
        vg.DrawText("Typography", m_fontDistanceField, new Float2(0, ascent),
            GC(200, 255, 200));
        vg.PopState();

        // Magnified, and moving, so the resolution independence is visible rather than asserted.
        vg.PushState();
        vg.Translate(x, y + 20 + ascent + (lineHeight * 2.0f) + 12.0f);
        float zoom = 1.3f + (MathF.Sin(t * 0.8f) * 0.5f);
        vg.Scale(zoom, zoom);
        vg.DrawText("Typography", m_fontDistanceField, new Float2(0, ascent),
            GC(180, 235, 255));
        vg.PopState();
    }

    /// The primitives a UI actually calls: lines, an ellipse outline, and the two border
    /// rectangles beside the stroked ones they are easy to confuse with.
    private static void DrawUIConvenience(VGContext vg, float x, float y)
    {
        vg.DrawLine(new Float2(x, y + 5), new Float2(x + 120, y + 5), GC(200, 220, 255), 1.0f);
        vg.DrawLine(new Float2(x, y + 15), new Float2(x + 120, y + 15), GC(200, 220, 255), 2.5f);
        vg.DrawLine(new Float2(x, y + 30), new Float2(x + 120, y + 30), GC(200, 220, 255), 5.0f);

        vg.StrokeEllipse(new Float2(x + 180, y + 20), 40, 18, GC(255, 200, 140), 2.0f);

        Rectangle compare = new Rectangle(x + 250, y, 60, 40);
        vg.DrawBorderRect(compare, GC(120, 255, 160), 4.0f);
        vg.StrokeRect(compare, GC(255, 255, 255, 60), 1.0f);

        vg.DrawBorderRoundedRect(new Rectangle(x + 330, y, 80, 40), 10.0f, GC(180, 160, 255),
            3.0f);
        vg.DrawBorderRoundedRect(new Rectangle(x + 430, y, 80, 40), new CornerRadii(2, 12, 2, 12),
            GC(255, 180, 220), 2.0f);
    }

    /// The immediate mode path: begin, emit, fill or stroke, with no path object in sight.
    private static void DrawImmediatePath(VGContext vg, float x, float y, float t)
    {
        // An animated signature curve.
        vg.BeginPath();
        vg.MoveTo(x, y + 25);
        vg.CubicTo(x + 30, y + 25 - (MathF.Sin(t * 1.5f) * 15),
            x + 60, y + 25 + (MathF.Sin(t * 1.5f) * 15), x + 90, y + 25);
        vg.CubicTo(x + 120, y + 25 - (MathF.Sin((t * 1.5f) + 1) * 15),
            x + 150, y + 25 + (MathF.Sin((t * 1.5f) + 1) * 15), x + 180, y + 25);
        vg.Stroke(GC(120, 200, 255), 3.0f);

        // A filled star.
        float cx = x + 230;
        float cy = y + 25;
        const float Outer = 22.0f;
        const float Inner = 10.0f;
        const int Points = 5;
        vg.BeginPath();
        for (int i = 0; i < (Points * 2); i++)
        {
            float r = ((i % 2) == 0) ? Outer : Inner;
            float angle = (i * CoreMath.Pi / Points) - (CoreMath.Pi * 0.5f);
            float px = cx + (MathF.Cos(angle) * r);
            float py = cy + (MathF.Sin(angle) * r);
            if (i == 0)
            {
                vg.MoveTo(px, py);
            }
            else
            {
                vg.LineTo(px, py);
            }
        }

        vg.ClosePath();
        vg.Fill(GC(255, 220, 120));

        // A teardrop from two quadratics, filled and then outlined.
        vg.BeginPath();
        vg.MoveTo(x + 290, y + 5);
        vg.QuadTo(x + 320, y + 25, x + 290, y + 45);
        vg.QuadTo(x + 260, y + 25, x + 290, y + 5);
        vg.ClosePath();
        vg.Fill(GC(220, 140, 255));
        vg.Stroke(GC(255, 255, 255, 120), 1.0f);
    }

    /// The SVG panel: one document at three sizes, one of them tinted flat, and an icon down to
    /// twenty pixels.
    private void DrawSVG(VGContext vg, float x, float y)
    {
        if (HasFonts)
        {
            vg.DrawText("SVG Rendering", m_fontMedium, new Float2(x, y + 16), GC(240, 240, 245));
        }

        if (m_badge != null)
        {
            SVGRenderer.Render(vg, m_badge, new Rectangle(x, y + 24, 80, 80));
            SVGRenderer.Render(vg, m_badge, new Rectangle(x + 90, y + 34, 48, 48));
            SVGRenderer.Render(vg, m_badge, new Rectangle(x + 148, y + 34, 48, 48),
                GC(255, 120, 80));
        }

        if (m_icon != null)
        {
            SVGRenderer.Render(vg, m_icon, new Rectangle(x + 210, y + 30, 56, 56));
            SVGRenderer.Render(vg, m_icon, new Rectangle(x + 272, y + 38, 40, 40));
            SVGRenderer.Render(vg, m_icon, new Rectangle(x + 318, y + 46, 28, 28));
            SVGRenderer.Render(vg, m_icon, new Rectangle(x + 352, y + 50, 20, 20));
        }
    }

    /// The block that says whether the fills are RIGHT rather than merely pretty.
    ///
    /// A donut whose hole must be a hole; a self intersecting star that must fill its core under
    /// the non zero rule and leave it open under even odd; the three gradient spreads side by
    /// side; a solid block butted against a gradient of the same colour, where a seam means the
    /// two colour paths disagree about what an authored byte means; the blend modes over a light
    /// strip; and a rotating star shaped clip over stripes.
    private static void DrawFillCorrectness(VGContext vg, float x, float y, float t)
    {
        vg.PushState();
        vg.Translate(x, y);

        // The donut: two circles in ONE path, the inner one carving the hole.
        {
            PathBuilder builder = new PathBuilder();
            ShapeBuilder.BuildCircle(new Float2(30.0f, 30.0f), 28.0f, builder);
            ShapeBuilder.BuildCircle(new Float2(30.0f, 30.0f), 14.0f, builder);
            FillBuilt(vg, builder, GC(255, 160, 60), FillRule.EvenOdd);
        }

        // The stars spin, so the multisampling shows on edges that are neither axis aligned nor
        // still.
        float spin = t * 0.3f;
        DrawStar(vg, 105.0f, 30.0f, spin, FillRule.NonZero, GC(120, 200, 120));
        DrawStar(vg, 180.0f, 30.0f, spin, FillRule.EvenOdd, GC(120, 160, 220));

        DrawGradientSpreads(vg);
        DrawBlendModes(vg);
        DrawStarClip(vg, t);

        vg.PopState();
    }

    /// A five pointed star drawn as every second vertex of a pentagon, which is what makes it
    /// self intersecting and therefore a fill rule test.
    private static void DrawStar(VGContext vg, float cx, float cy, float spin, FillRule fillRule,
        Color color)
    {
        vg.PushState();
        vg.Translate(cx, cy);
        vg.Rotate(spin);

        PathBuilder builder = new PathBuilder();
        const float R = 30.0f;
        for (int i = 0; i < 5; i++)
        {
            float a = (i * (4.0f * CoreMath.Pi / 5.0f)) - (CoreMath.Pi * 0.5f);
            float px = MathF.Cos(a) * R;
            float py = MathF.Sin(a) * R;
            if (i == 0)
            {
                builder.MoveTo(px, py);
            }
            else
            {
                builder.LineTo(px, py);
            }
        }

        builder.Close();
        FillBuilt(vg, builder, color, fillRule);

        vg.PopState();
    }

    /// One ramp over a gradient line spanning a THIRD of each square: pad clamps to blue after
    /// the first third, repeat shows three hard seamed bands, and reflect ping pongs.
    private static void DrawGradientSpreads(VGContext vg)
    {
        SpreadRect(vg, 0.0f, VGGradientSpread.Pad);
        SpreadRect(vg, 75.0f, VGGradientSpread.Repeat);
        SpreadRect(vg, 150.0f, VGGradientSpread.Reflect);

        {
            PathBuilder builder = new PathBuilder();
            ShapeBuilder.BuildCircle(new Float2(245.0f, 95.0f), 24.0f, builder);
            VGRadialGradientFill rings = new VGRadialGradientFill(new Float2(245.0f, 95.0f),
                8.0f);
            rings.AddStop(0.0f, GC(220, 60, 60));
            rings.AddStop(1.0f, GC(60, 90, 220));
            rings.Spread = VGGradientSpread.Repeat;
            FillBuilt(vg, builder, rings, FillRule.NonZero);
        }

        // Colour pipeline consistency: a SOLID fill, which goes down the vertex colour path,
        // butted against a two stop gradient of the SAME colour, which goes through the ramp
        // texture. One seamless block means both paths agree on what an authored byte means; a
        // visible seam is a decode regression.
        {
            PathBuilder solid = new PathBuilder();
            HalfRect(280.0f, solid);
            FillBuilt(vg, solid, GC(180, 60, 40), FillRule.NonZero);

            PathBuilder ramped = new PathBuilder();
            HalfRect(310.0f, ramped);
            VGLinearGradientFill flat = new VGLinearGradientFill(new Float2(310.0f, 75.0f),
                new Float2(340.0f, 75.0f));
            flat.AddStop(0.0f, GC(180, 60, 40));
            flat.AddStop(1.0f, GC(180, 60, 40));
            FillBuilt(vg, ramped, flat, FillRule.NonZero);
        }
    }

    private static void SpreadRect(VGContext vg, float cx, VGGradientSpread spread)
    {
        VGLinearGradientFill gradient = new VGLinearGradientFill(new Float2(cx, 75.0f),
            new Float2(cx + 20.0f, 75.0f));
        gradient.AddStop(0.0f, GC(220, 60, 60));
        gradient.AddStop(1.0f, GC(60, 90, 220));
        gradient.Spread = spread;

        PathBuilder builder = new PathBuilder();
        builder.MoveTo(cx, 75.0f);
        builder.LineTo(cx + 60.0f, 75.0f);
        builder.LineTo(cx + 60.0f, 115.0f);
        builder.LineTo(cx, 115.0f);
        builder.Close();
        FillBuilt(vg, builder, gradient, FillRule.NonZero);
    }

    private static void HalfRect(float cx, PathBuilder builder)
    {
        builder.MoveTo(cx, 75.0f);
        builder.LineTo(cx + 30.0f, 75.0f);
        builder.LineTo(cx + 30.0f, 115.0f);
        builder.LineTo(cx, 115.0f);
        builder.Close();
    }

    /// The blend modes over a LIGHT strip, which has to be bright in linear space or additive and
    /// screen look the same: the difference between them is how much of the destination survives,
    /// and a mid grey decodes to about 0.15 linear.
    private static void DrawBlendModes(VGContext vg)
    {
        PathBuilder strip = new PathBuilder();
        strip.MoveTo(0.0f, 135.0f);
        strip.LineTo(270.0f, 135.0f);
        strip.LineTo(270.0f, 165.0f);
        strip.LineTo(0.0f, 165.0f);
        strip.Close();
        FillBuilt(vg, strip, GC(220, 220, 225), FillRule.NonZero);

        BlendCircle(vg, 40.0f, VGBlendMode.Additive, GC(180, 60, 40));
        BlendCircle(vg, 110.0f, VGBlendMode.Multiply, GC(220, 160, 90));
        BlendCircle(vg, 180.0f, VGBlendMode.Screen, GC(180, 60, 40));

        // A normal one to eyeball the others against.
        BlendCircle(vg, 245.0f, VGBlendMode.Normal, GC(180, 60, 40));
    }

    private static void BlendCircle(VGContext vg, float cx, VGBlendMode mode, Color color)
    {
        vg.SetBlendMode(mode);

        PathBuilder builder = new PathBuilder();
        ShapeBuilder.BuildCircle(new Float2(cx, 150.0f), 18.0f, builder);
        FillBuilt(vg, builder, color, FillRule.NonZero);

        vg.SetBlendMode(VGBlendMode.Normal);
    }

    /// A rotating star shaped CLIP over a grid of stripes: they must appear only inside the star,
    /// with a hard edge, including where a complex fill is drawn while clipped.
    private static void DrawStarClip(VGContext vg, float t)
    {
        vg.PushState();
        vg.Translate(320.0f, 30.0f);
        vg.Rotate(t * 0.2f);

        PathBuilder starBuilder = new PathBuilder();
        ShapeBuilder.BuildStar(new Float2(0.0f, 0.0f), 30.0f, 12.0f, 5, starBuilder);
        vg.PushClipPath(starBuilder.ToPath());

        for (int i = -3; i <= 3; i++)
        {
            PathBuilder builder = new PathBuilder();
            float sy = (i * 9.0f) - 3.0f;
            builder.MoveTo(-32.0f, sy);
            builder.LineTo(32.0f, sy);
            builder.LineTo(32.0f, sy + 6.0f);
            builder.LineTo(-32.0f, sy + 6.0f);
            builder.Close();
            FillBuilt(vg, builder, ((i % 2) == 0) ? GC(240, 200, 60) : GC(60, 160, 220),
                FillRule.NonZero);
        }

        vg.PopClipPath();
        vg.PopState();
    }
}
