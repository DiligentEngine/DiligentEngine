using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.SVG.Tests;

/// An icon at the size it is drawn, rasterized here as the GPU samples the batch (each pixel's
/// centre, coverage interpolated across a triangle, drawn over in order, a centre on an edge two
/// triangles share drawn by one of them): a symmetric icon comes out symmetric, and its edges are
/// anti-aliased (partial coverage), not stepped.
public class SVGIconRasterTests
{
    /// The editor's close icon: a round-capped stroke corner to corner.
    private const string Close =
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 16 16" fill="none" stroke="#ffffff" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"><path d="M4 4l8 8M12 4l-8 8"/></svg>""";

    /// And its plus: the same stroke across.
    private const string Plus =
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 16 16" fill="none" stroke="#ffffff" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"><path d="M8 3v10M3 8h10"/></svg>""";

    /// One case per icon and size, where the Beef looped over both inside one: a failure then
    /// names which of the four it was without reading the picture for it.
    [Theory]
    [InlineData(nameof(Close), 16)]
    [InlineData(nameof(Close), 14)]
    [InlineData(nameof(Plus), 16)]
    [InlineData(nameof(Plus), 14)]
    public void SymmetricStrokedIconsAreSymmetricAndAntiAliasedAtIconSize(string which, int size)
    {
        string icon = (which == nameof(Close)) ? Close : Plus;
        Assert.True(SVGLoader.Load(icon).TryGetValue(out SVGDocument? document),
            "the icon did not load");

        VGContext context = new VGContext();
        SVGRenderer.Render(context, document, new Rectangle(0.0f, 0.0f, size, size));

        List<float> alpha = [];
        Rasterize(context.GetBatch(), size, alpha);

        string picture = Picture(alpha, size, which);
        float worstMirror = 0.0f;
        int partial = 0;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float here = alpha[(y * size) + x];

                // Left to right, then top to bottom.
                worstMirror = Max(worstMirror,
                    Abs(here - alpha[(y * size) + (size - 1 - x)]));
                worstMirror = Max(worstMirror,
                    Abs(here - alpha[((size - 1 - y) * size) + x]));
                if ((here > 0.1f) && (here < 0.9f))
                {
                    partial++;
                }
            }
        }

        Assert.True(worstMirror < 0.15f, picture);
        Assert.True(partial >= 8, picture); // its edges graded
    }

    /// The batch's triangles into a `size` x `size` alpha grid, sampled at pixel centres.
    private static void Rasterize(VGBatch batch, int size, List<float> outAlpha)
    {
        outAlpha.Clear();
        for (int i = 0; i < size * size; i++)
        {
            outAlpha.Add(0.0f);
        }

        for (int t = 0; (t + 2) < batch.Indices.Count; t += 3)
        {
            VGVertex a = batch.Vertices[(int)batch.Indices[t]];
            VGVertex b = batch.Vertices[(int)batch.Indices[t + 1]];
            VGVertex c = batch.Vertices[(int)batch.Indices[t + 2]];
            float area = ((b.Position.X - a.Position.X) * (c.Position.Y - a.Position.Y))
                - ((c.Position.X - a.Position.X) * (b.Position.Y - a.Position.Y));
            if (Abs(area) < 1e-9f)
            {
                continue;
            }

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Nudged off the centre, as the GPU's fill rule breaks a tie: a centre
                    // exactly on a shared edge would otherwise be drawn by both triangles.
                    Float2 p = new Float2(x + 0.5f + 1e-4f, y + 0.5f + 3e-4f);
                    float w0 = (((b.Position.X - p.X) * (c.Position.Y - p.Y))
                        - ((c.Position.X - p.X) * (b.Position.Y - p.Y))) / area;
                    float w1 = (((c.Position.X - p.X) * (a.Position.Y - p.Y))
                        - ((a.Position.X - p.X) * (c.Position.Y - p.Y))) / area;
                    float w2 = 1.0f - w0 - w1;
                    if ((w0 < 0.0f) || (w1 < 0.0f) || (w2 < 0.0f))
                    {
                        continue;
                    }

                    float coverage = (w0 * a.Coverage) + (w1 * b.Coverage) + (w2 * c.Coverage);
                    float src = coverage
                        * ((w0 * a.Color.A) + (w1 * b.Color.A) + (w2 * c.Color.A));
                    int at = (y * size) + x;

                    // Over.
                    outAlpha[at] = src + (outAlpha[at] * (1.0f - src));
                }
            }
        }
    }

    private static string Picture(List<float> alpha, int size, string which)
    {
        StringBuilder text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"{which} at size {size}\n");
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int percent = (int)((alpha[(y * size) + x] * 100.0f) + 0.5f);
                text.Append(percent.ToString(CultureInfo.InvariantCulture).PadLeft(4));
            }

            text.Append('\n');
        }

        return text.ToString();
    }
}
