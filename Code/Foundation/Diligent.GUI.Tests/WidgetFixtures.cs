using System;
using Diligent.Core;
using Diligent.Imaging;
using Diligent.VG;

namespace Diligent.GUI.Tests;

/// A drawable that counts how it is drawn, and with what tint; 10 by 10.
internal sealed class CountingDrawable : Drawable
{
    public int Plain { get; set; }

    public int Tinted { get; set; }

    public Color Tint { get; set; }

    public override Float2? IntrinsicSize => new Float2(10.0f, 10.0f);

    public override void Draw(DrawContext ctx, Rect dest) => Plain++;

    public override void DrawTinted(DrawContext ctx, Rect dest, Color tint)
    {
        Tinted++;
        Tint = tint;
    }
}

/// What the widget tests share.
internal static class WidgetFixtures
{
    /// `styles` styling by `css`.
    public static void UseSheet(StyleManager styles, string css)
    {
        ArgumentNullException.ThrowIfNull(styles);

        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css, sheet);
        styles.StyleSheet = sheet;
    }

    /// A 4 by 2 (aspect 2:1) RGBA image.
    public static OwnedImageData MakeImage()
    {
        byte[] pixels =
        [
            255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 255, 255, 255, 255,
            255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 255, 255, 255, 255,
        ];

        return new OwnedImageData(4, 2, PixelFormat.RGBA8, pixels);
    }

    /// How many vertices `node` draws (a canvas of its own).
    public static int DrawnVertices(Node node)
    {
        ArgumentNullException.ThrowIfNull(node);

        VGContext canvas = new VGContext();
        node.Draw(new DrawContext(canvas));
        return canvas.GetBatch().Vertices.Count;
    }

    /// How many vertices `node` draws, its box's included.
    public static int DrawnGeometry(Node node)
    {
        ArgumentNullException.ThrowIfNull(node);

        VGContext canvas = new VGContext();
        node.Draw(new DrawContext(canvas));
        VGBatch batch = canvas.GetBatch();
        return batch.Vertices.Count + batch.BoxVertices.Count;
    }
}
