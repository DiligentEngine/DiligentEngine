using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Imaging;
using Diligent.VG.SVG;
using Xunit;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.Tests;

/// A 40 by 20 picture for any raster, and a 24 by 12 SVG for any SVG (each SVG asked remembered).
internal sealed class LayerPictures : ResourceProvider
{
    public LayerPictures() =>
        Img = new OwnedImageData(40, 20, PixelFormat.RGBA8, new byte[40 * 20 * 4]);

    public OwnedImageData Img { get; }

    public SVGDocument Picture { get; } = new SVGDocument(24.0f, 12.0f);

    public List<string> SvgsAsked { get; } = [];

    public override ImageData? LoadImage(ReadOnlySpan<char> path) => Img;

    public override bool LoadText(ReadOnlySpan<char> path, StringBuilder outText) => false;

    public override SVGDocument? LoadSvg(ReadOnlySpan<char> path)
    {
        SvgsAsked.Add(path.ToString());
        return Picture;
    }
}

/// background-size and background-position: an image layer fills its box unless sized (cover,
/// contain, lengths, auto), and is placed by percentages of the room left over or by lengths from
/// the box's edge.
///
/// ALL THREE CASES OF THE BEEF SUITE.
public class BackgroundLayerTests
{
    /// doctest's Approx: within a relative epsilon (scaled by 1 plus the larger magnitude).
    private static bool Near(float a, float b, float epsilon = 1.2e-5f) =>
        CoreMath.Abs(a - b) < epsilon * (1.0f + CoreMath.Max(CoreMath.Abs(a), CoreMath.Abs(b)));

    private static void CheckRect(Rectangle r, float x, float y, float w, float h)
    {
        Assert.True(Near(r.X, x), $"x was {r.X}, expected {x}");
        Assert.True(Near(r.Y, y), $"y was {r.Y}, expected {y}");
        Assert.True(Near(r.Width, w), $"width was {r.Width}, expected {w}");
        Assert.True(Near(r.Height, h), $"height was {r.Height}, expected {h}");
    }

    [Fact]
    public void AnImageLayerSizedAndPlacedInItsBox()
    {
        Rectangle area = new Rectangle(10.0f, 10.0f, 100.0f, 100.0f);
        BoxLayer layer = new BoxLayer();

        // No size: filled.
        CheckRect(
            NodeBox.PlaceImageLayer(layer, area, 40.0f, 20.0f), 10.0f, 10.0f, 100.0f, 100.0f);

        // 5x: 200 by 100, from the top left.
        layer.Size = LayerSize.Cover;
        CheckRect(
            NodeBox.PlaceImageLayer(layer, area, 40.0f, 20.0f), 10.0f, 10.0f, 200.0f, 100.0f);

        // Centred: half the room (-100) left over.
        layer.X = new LayerLength(0.0f, 50.0f, false);
        CheckRect(
            NodeBox.PlaceImageLayer(layer, area, 40.0f, 20.0f), -40.0f, 10.0f, 200.0f, 100.0f);

        // 2.5x: 100 by 50.
        layer.Size = LayerSize.Contain;
        layer.Y = new LayerLength(0.0f, 100.0f, false);
        CheckRect(
            NodeBox.PlaceImageLayer(layer, area, 40.0f, 20.0f), 10.0f, 60.0f, 100.0f, 50.0f);

        // 50% wide, its height from the aspect.
        layer.Size = LayerSize.Lengths;
        layer.Width = new LayerLength(0.0f, 50.0f, false);
        layer.Height = new LayerLength(0.0f, 0.0f, true);
        layer.X = new LayerLength(5.0f, 0.0f, false);
        layer.Y = new LayerLength(0.0f, 0.0f, false);
        CheckRect(
            NodeBox.PlaceImageLayer(layer, area, 40.0f, 20.0f), 15.0f, 10.0f, 50.0f, 25.0f);

        layer.Size = LayerSize.Auto;
        CheckRect(
            NodeBox.PlaceImageLayer(layer, area, 40.0f, 20.0f), 15.0f, 10.0f, 40.0f, 20.0f);
    }

    [Fact]
    public void BackgroundSizeAndBackgroundPositionFromASheetACommaListPerLayer()
    {
        LayerPictures pictures = new LayerPictures();
        SceneRoot root = SceneFixtures.NewScene();
        Panel panel = new Panel();
        panel.AddClass("card");
        root.AddChild(panel);
        StyleManager styles = new StyleManager
        {
            ResourceProvider = pictures,
        };

        WidgetFixtures.UseSheet(
            styles,
            ".card { background-image: url(a.png), url(b.png), url(c.png);"
            + " background-size: cover, 50% auto; background-position: right bottom,"
            + " 10px center; }");

        styles.ApplyTree(root);
        List<BoxLayer> layers = panel.Box.Layers;
        Assert.Equal(3, layers.Count);
        Assert.Equal(LayerSize.Cover, layers[0].Size);
        Assert.True(Near(layers[0].X.Percent, 100.0f));
        Assert.True(Near(layers[0].Y.Percent, 100.0f));
        Assert.Equal(LayerSize.Lengths, layers[1].Size);
        Assert.True(Near(layers[1].Width.Percent, 50.0f));
        Assert.True(layers[1].Height.Auto);
        Assert.True(Near(layers[1].X.Px, 10.0f));
        Assert.True(Near(layers[1].Y.Percent, 50.0f));

        // Past the list: the last again.
        Assert.Equal(LayerSize.Lengths, layers[2].Size);
        Assert.True(Near(layers[2].X.Px, 10.0f));
    }

    [Fact]
    public void AnSvgLayerIsAskedForAsSvgAndPlacedByItsOwnSize()
    {
        LayerPictures pictures = new LayerPictures();
        SceneRoot root = SceneFixtures.NewScene();
        Panel panel = new Panel();
        panel.AddClass("badge");
        root.AddChild(panel);
        StyleManager styles = new StyleManager
        {
            ResourceProvider = pictures,
        };

        WidgetFixtures.UseSheet(
            styles,
            ".badge { background-image: url(icons/star.svg), url(paper.png);"
            + " background-size: contain; }");

        styles.ApplyTree(root);
        List<BoxLayer> layers = panel.Box.Layers;
        Assert.Equal(2, layers.Count);
        Assert.Same(pictures.Picture, layers[0].Svg);
        Assert.Null(layers[0].Image);
        Assert.Same(pictures.Img, layers[1].Image);
        Assert.Single(pictures.SvgsAsked);
        Assert.Equal("icons/star.svg", pictures.SvgsAsked[0]);

        // Contained in a 100 by 100 box, the 24 by 12 picture is 100 by 50.
        Rectangle placed = NodeBox.PlaceImageLayer(
            layers[0], new Rectangle(0.0f, 0.0f, 100.0f, 100.0f), 24.0f, 12.0f);

        CheckRect(placed, 0.0f, 0.0f, 100.0f, 50.0f);
    }
}
