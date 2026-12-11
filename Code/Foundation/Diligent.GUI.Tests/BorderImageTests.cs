using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Imaging;
using Diligent.VG;
using Diligent.VG.SVG;
using Xunit;

namespace Diligent.GUI.Tests;

/// A 64 by 32 atlas, whatever path is asked for (each asking remembered).
internal sealed class BorderAtlas : ResourceProvider
{
    public BorderAtlas() => Img = new OwnedImageData(64, 32, PixelFormat.RGBA8, new byte[64 * 32 * 4]);

    public OwnedImageData Img { get; }

    public List<string> Asked { get; } = [];

    public override ImageData? LoadImage(ReadOnlySpan<char> path)
    {
        Asked.Add(path.ToString());
        return Img;
    }

    public override bool LoadText(ReadOnlySpan<char> path, StringBuilder outText) => false;

    public override SVGDocument? LoadSvg(ReadOnlySpan<char> path) => null;
}

/// border-image from a sheet: slices, widths, fill and repeats from the shorthand; a percentage
/// slice; a spritesheet's sprite as an image; border-style's dashes and dots; an SVG sliced in its
/// own units and drawn as paths, then from its bake; a root redrawing when a bake lands.
///
/// ALL SEVEN CASES OF THE BEEF SUITE. [DrawingTests] holds its FakeBaker.
public class BorderImageTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    /// A panel of class `skin` in a GUI, styled by `css` with the atlas as its resources.
    private sealed class Bed
    {
        public Bed(string css)
        {
            Atlas = new BorderAtlas();
            Root = SceneFixtures.NewScene();
            Panel = new Panel();
            Styles = new StyleManager();
            Panel.AddClass("skin");
            Root.AddChild(Panel);
            Styles.ResourceProvider = Atlas;
            WidgetFixtures.UseSheet(Styles, css);
            Styles.ApplyTree(Root);
        }

        public BorderAtlas Atlas { get; }

        public SceneRoot Root { get; }

        public Panel Panel { get; }

        public StyleManager Styles { get; }
    }

    [Fact]
    public void SlicesWidthsFillAndRepeatsFromTheShorthand()
    {
        Bed bed = new Bed(
            ".skin { border-width: 4px; border-style: solid;"
            + " border-image: url(frame.png) 8 12 fill / 2 6px round repeat; }");

        BorderImage skin = bed.Panel.Box.Skin;
        Assert.Same(bed.Atlas.Img, skin.Image);

        // Top, right, then bottom as top and left as right.
        Assert.True(Near(skin.Slice[0], 8.0f));
        Assert.True(Near(skin.Slice[1], 12.0f));
        Assert.True(Near(skin.Slice[2], 8.0f));
        Assert.True(Near(skin.Slice[3], 12.0f));
        Assert.True(skin.Fill);

        // 2 times the 4px border.
        Assert.True(Near(skin.Width[0], 8.0f));
        Assert.True(Near(skin.Width[1], 6.0f));
        Assert.Equal(BorderImageRepeat.Round, skin.RepeatX);
        Assert.Equal(BorderImageRepeat.Repeat, skin.RepeatY);
        Assert.False(bed.Panel.Box.IsEmpty);
    }

    [Fact]
    public void APercentageSliceIsOfTheImageAndNoSliceIsAllOfIt()
    {
        Bed bed = new Bed(".skin { border-image: url(frame.png) 25% stretch; }");
        BorderImage skin = bed.Panel.Box.Skin;

        // 25% of 32, then 25% of 64.
        Assert.True(Near(skin.Slice[0], 8.0f));
        Assert.True(Near(skin.Slice[1], 16.0f));

        // No width: the border's.
        Assert.True(skin.Width[0] < 0.0f);
        Assert.Equal(BorderImageRepeat.Stretch, skin.RepeatX);
    }

    [Fact]
    public void ASpriteNamedAsAnImageIsItsAtlasAndRegionInABorderImageAndABackground()
    {
        Bed bed = new Bed(
            "@spritesheet ui { src: url(theme/atlas.png); button: 0px 0px 32px 16px;"
            + " star: 32 16 16 16; } "
            + ".skin { border-image: url(button) 4 fill; background-image: url(\"star\");"
            + " background-size: auto; }");

        NodeBox area = bed.Panel.Box;
        Assert.NotNull(area.Skin.Image);
        Assert.True(Near(area.Skin.Source.Width, 32.0f));
        Assert.True(Near(area.Skin.Source.Height, 16.0f));
        Assert.Single(area.Layers);
        Assert.True(Near(area.Layers[0].Source.X, 32.0f));
        Assert.True(Near(area.Layers[0].Source.Y, 16.0f));
        foreach (string path in bed.Atlas.Asked)
        {
            // The atlas, not the sprite's name.
            Assert.Equal("theme/atlas.png", path);
        }

        // Its own size is the region's.
        Rectangle placed = NodeBox.PlaceImageLayer(
            area.Layers[0], new Rectangle(0.0f, 0.0f, 100.0f, 100.0f), 16.0f, 16.0f);

        Assert.True(Near(placed.Width, 16.0f));
    }

    [Fact]
    public void DashedAndDottedSidesAreRecordedTheRestAreSolid()
    {
        Bed bed = new Bed(
            ".skin { border-width: 2px; border-color: red;"
            + " border-style: dashed dotted solid double; }");

        NodeBox area = bed.Panel.Box;
        Assert.Equal(BorderLine.Dashed, area.BorderLines[0]);
        Assert.Equal(BorderLine.Dotted, area.BorderLines[1]);
        Assert.Equal(BorderLine.Solid, area.BorderLines[2]);

        // double: drawn solid.
        Assert.Equal(BorderLine.Solid, area.BorderLines[3]);
        Assert.True(Near(area.BorderWidths.Top, 2.0f));
    }

    [Fact]
    public void AnSvgIsSlicedInItsOwnUnitsEachPieceDrawnAsPathsClippedToItsPlace()
    {
        // 30 by 30: a red, a green and a blue band, 10 wide each, sliced 10 from every side.
        Bed bed = new Bed(
            ".skin { border-width: 10px; border-style: solid;"
            + " border-image: url(\"data:image/svg+xml,<svg width='30' height='30'>"
            + "<rect width='10' height='30' fill='red'/>"
            + "<rect x='10' width='10' height='30' fill='lime'/>"
            + "<rect x='20' width='10' height='30' fill='blue'/></svg>\") 10 fill; }");

        NodeBox area = bed.Panel.Box;
        Assert.NotNull(area.Skin.Svg);
        Assert.Null(area.Skin.Image);

        // In its units.
        Assert.True(Near(area.Skin.Slice[1], 10.0f));
        Assert.False(area.IsEmpty);

        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);
        area.DrawUnder(dc, new Rect(0.0f, 0.0f, 100.0f, 40.0f));
        VGBatch batch = ctx.GetBatch();
        int clipped = 0;
        int red = 0;
        int green = 0;
        int blue = 0;
        foreach (VGCommand command in batch.Commands)
        {
            if (!command.Scissored && (command.ClipMode == VGClipMode.None))
            {
                continue;
            }

            ++clipped;
            Rectangle clip = command.ClipRect;
            for (int k = 0; k < command.IndexCount; ++k)
            {
                VGVertex v = batch.Vertices[(int)batch.Indices[command.StartIndex + k]];
                if ((v.Position.X < clip.X - 0.01f)
                    || (v.Position.X > clip.X + clip.Width + 0.01f))
                {
                    // Cut off by its piece's clip.
                    continue;
                }

                if (v.Coverage < 0.99f)
                {
                    // An edge's anti-aliasing fringe, half a pixel out.
                    continue;
                }

                if (v.Color.R > 0.5f)
                {
                    ++red;

                    // The left column alone.
                    Assert.True(v.Position.X <= 10.1f);
                }
                else if (v.Color.G > 0.5f)
                {
                    ++green;

                    // The middle, stretched across.
                    Assert.True(v.Position.X >= 9.9f);
                    Assert.True(v.Position.X <= 90.1f);
                }
                else if (v.Color.B > 0.5f)
                {
                    ++blue;

                    // The right column alone.
                    Assert.True(v.Position.X >= 89.9f);
                }
            }
        }

        // A clip per piece.
        Assert.True(clipped >= 9);
        Assert.True(red > 0);
        Assert.True(green > 0);
        Assert.True(blue > 0);
    }

    [Fact]
    public void AnSvgSkinDrawsFromItsBakeOnceThereIsOneSizedAtItsCornersScaleInDevicePixels()
    {
        // 30 units sliced 10, drawn 20 wide: twice its size; at a device scale of 1.5, three times.
        Bed bed = new Bed(
            ".skin { border-image: url(\"data:image/svg+xml,<svg width='30' height='30'>"
            + "<rect width='30' height='30' fill='red'/></svg>\") 10 fill / 20px stretch; }");

        NodeBox area = bed.Panel.Box;
        Assert.NotNull(area.Skin.Svg);
        FakeBaker baker = new FakeBaker();
        {
            VGContext ctx = new VGContext();
            DrawContext dc = new DrawContext(ctx)
            {
                PictureBaker = baker,
            };

            ctx.Scale(1.5f, 1.5f);

            // Not baked yet: queued, drawn as paths.
            area.DrawUnder(dc, new Rect(0.0f, 0.0f, 100.0f, 60.0f));
            Assert.Equal(1, baker.Asked);

            // 30 units, twice, at 1.5.
            Assert.Equal(90u, baker.Width);
            Assert.Equal(90u, baker.Height);
            bool layered = false;
            foreach (VGCommand command in ctx.GetBatch().Commands)
            {
                layered = layered || (command.DrawMode == VGDrawMode.Layer);
            }

            Assert.False(layered);

            // Paths, not nine quads.
            Assert.True(ctx.GetBatch().Vertices.Count > 36);
        }

        baker.Ready = true;
        {
            VGContext ctx = new VGContext();
            DrawContext dc = new DrawContext(ctx)
            {
                PictureBaker = baker,
            };

            ctx.Scale(1.5f, 1.5f);
            area.DrawUnder(dc, new Rect(0.0f, 0.0f, 100.0f, 60.0f));
            int draws = 0;
            int indices = 0;
            foreach (VGCommand command in ctx.GetBatch().Commands)
            {
                if (command.DrawMode != VGDrawMode.Layer)
                {
                    continue;
                }

                draws++;
                indices += command.IndexCount;
                Assert.Equal(-1, command.CompositeLayer);
                Assert.Same(baker.Key, ctx.GetBatch().Textures[command.TextureIndex]);
            }

            // A premultiplied quad a piece, the middle filled: nine quads of one texture, one draw.
            Assert.Equal(1, draws);
            Assert.Equal(9 * 6, indices);
            Assert.Equal(36, ctx.GetBatch().Vertices.Count);
        }
    }

    [Fact]
    public void ARootRedrawsWhenABakeLands()
    {
        Bed bed = new Bed(".skin { width: 40px; height: 40px; }");
        FakeBaker baker = new FakeBaker();
        bed.Root.Context.PictureBaker = baker;
        bed.Root.Size = new Float2(100.0f, 100.0f);
        _ = bed.Root.UpdateLayout();
        _ = bed.Root.NeedsFrame();
        VGContext ctx = new VGContext();
        {
            DrawContext dc = new DrawContext(ctx);
            bed.Root.DrawFrame(dc);
        }

        // Drawn: nothing new.
        Assert.False(bed.Root.NeedsFrame());

        // A bake landed.
        baker.Gen = 1;
        Assert.True(bed.Root.NeedsFrame());
        Assert.True(bed.Root.LastFrameStats.Reasons.Redraw);
        {
            DrawContext dc = new DrawContext(ctx);
            bed.Root.DrawFrame(dc);
        }

        Assert.False(bed.Root.NeedsFrame());
    }
}
