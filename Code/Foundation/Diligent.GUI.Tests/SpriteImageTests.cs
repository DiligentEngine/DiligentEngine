namespace Diligent.GUI.Tests;

using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Imaging;
using Diligent.VG;
using Diligent.VG.SVG;
using Xunit;

/// A 64 by 32 sheet for any path; an atlas named "{atlas}" with a trimmed frame "hero" (a 10 by 20
/// region cut from a 32 by 32 frame, 11 in and 6 down) and clips "walk" (three frames, round and
/// round) and "wave" (two frames, once).
internal sealed class Sheets : ResourceProvider
{
    public OwnedImageData Sheet { get; } =
        new OwnedImageData(64, 32, PixelFormat.RGBA8, new byte[64 * 32 * 4]);

    public List<string> Asked { get; } = [];

    public override ImageData? LoadImage(ReadOnlySpan<char> path)
    {
        Asked.Add(new string(path));
        return Sheet;
    }

    public override bool LoadText(ReadOnlySpan<char> path, StringBuilder outText) => false;

    public override SVGDocument? LoadSvg(ReadOnlySpan<char> path) => null;

    public override bool LoadSprite(ReadOnlySpan<char> atlas, ReadOnlySpan<char> name,
        out SpriteImage sprite)
    {
        sprite = default;
        if (!atlas.Equals("{atlas}", StringComparison.Ordinal)
            || !name.Equals("hero", StringComparison.Ordinal))
        {
            return false;
        }

        sprite = new SpriteImage
        {
            Sheet = Sheet,
            Region = new Rectangle(40.0f, 0.0f, 10.0f, 20.0f),
            FrameSize = new Float2(32.0f, 32.0f),
            FrameOffset = new Float2(11.0f, 6.0f),
        };
        return true;
    }

    public override bool LoadSpriteClip(ReadOnlySpan<char> atlas, ReadOnlySpan<char> name,
        out SpriteClipImage? clip)
    {
        clip = null;
        if (!atlas.Equals("{atlas}", StringComparison.Ordinal))
        {
            return false;
        }

        bool walk = name.Equals("walk", StringComparison.Ordinal);
        int count = walk ? 3 : name.Equals("wave", StringComparison.Ordinal) ? 2 : 0;
        if (count == 0)
        {
            return false;
        }

        clip = new SpriteClipImage { SecondsPerFrame = 0.1f, Loop = walk };
        for (int i = 0; i < count; i++)
        {
            clip.Frames.Add(new SpriteImage
            {
                Sheet = Sheet,
                Region = new Rectangle(i * 16.0f, 0.0f, 16.0f, 16.0f),
            });
        }

        return true;
    }
}

/// Sprites: a picture may be a region of its image, a sheet's @spritesheet sprite, or a frame or
/// a clip of a sprite atlas, which a provider that has atlases resolves.
public class SpriteImageTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    private sealed class Bed
    {
        public Sheets Resources { get; } = new Sheets();

        public SceneRoot Root { get; } = SceneFixtures.NewScene(200.0f, 200.0f);

        public Bed()
        {
            Root.EditLayoutStyle(s => s.AlignItems = Align.Start);
            Root.Context.ResourceProvider = Resources;
        }

        public Diligent.GUI.Image Add(string source)
        {
            Diligent.GUI.Image w = new Diligent.GUI.Image { Source = source };
            Root.AddChild(w);
            _ = Root.UpdateLayout();
            return w;
        }
    }

    /// The x extent of what a canvas drew.
    private static Float2 DrawnSpan(VGBatch batch)
    {
        Float2 span = new Float2(1e9f, -1e9f);
        foreach (VGVertex v in batch.Vertices)
        {
            span.X = System.Math.Min(span.X, v.Position.X);
            span.Y = System.Math.Max(span.Y, v.Position.X);
        }

        return span;
    }

    [Fact]
    public void ASourcesFragmentNamesARegionAndAnInlineSvgHasNone()
    {
        ResourceProvider.SplitImageFragment("atlas.png#xywh=8,0,16,4", out ReadOnlySpan<char> path,
            out ReadOnlySpan<char> fragment);
        Assert.Equal("atlas.png", new string(path));
        Assert.True(ResourceProvider.ParseRegionFragment(fragment, out Rectangle region));
        Assert.True(Near(region.X, 8.0f));
        Assert.True(Near(region.Height, 4.0f));
        Assert.False(ResourceProvider.ParseRegionFragment("xywh=1,2,3", out _));
        Assert.False(ResourceProvider.ParseRegionFragment("xywh=0,0,0,4", out _));
        Assert.False(ResourceProvider.ParseRegionFragment("walk_0", out _));
        ResourceProvider.SplitImageFragment("data:image/svg+xml,<svg fill='#fff'/>", out _,
            out fragment);
        Assert.Equal(0, fragment.Length);
    }

    [Fact]
    public void ARegionOfAnImageIsItsPictureSizedAsTheRegion()
    {
        Bed bed = new Bed();
        Diligent.GUI.Image w = bed.Add("atlas.png#xywh=16,0,16,8");
        Assert.Equal("atlas.png", bed.Resources.Asked[^1]);
        Assert.True(Near(w.Size.X, 16.0f));
        Assert.True(Near(w.Size.Y, 8.0f));
        ImageDrawable picture = Assert.IsType<ImageDrawable>(w.Drawable);
        Assert.True(Near(picture.Region.X, 16.0f));
    }

    [Fact]
    public void ASheetsSpriteWrittenAsTheSheetsSrcIsItsAtlassRegion()
    {
        Bed bed = new Bed();
        Diligent.GUI.Image w = new Diligent.GUI.Image();
        w.AddClass("star");
        bed.Root.AddChild(w);
        StyleManager styles = new StyleManager { ResourceProvider = bed.Resources };
        WidgetFixtures.UseSheet(styles,
            "@spritesheet ui { src: url(theme/atlas.png); star: 32 16 16 16; } .star { src: url(star); }");
        styles.ApplyTree(bed.Root);
        _ = bed.Root.UpdateLayout();
        ImageDrawable picture = Assert.IsType<ImageDrawable>(w.Drawable);
        Assert.True(Near(picture.Region.X, 32.0f));
        Assert.True(Near(picture.Region.Y, 16.0f));
        Assert.Equal("theme/atlas.png", bed.Resources.Asked[^1]);
    }

    [Fact]
    public void ASpriteAtlassTrimmedFrameKeepsItsFramesSizeAndPlacesItsRegionInIt()
    {
        Bed bed = new Bed();
        Diligent.GUI.Image w = bed.Add("{atlas}#hero");
        Assert.True(Near(w.Size.X, 32.0f)); // the untrimmed frame
        w.Size = new Float2(64.0f, 64.0f); // twice the frame
        VGContext canvas = new VGContext();
        w.Draw(new DrawContext(canvas));
        Float2 span = DrawnSpan(canvas.GetBatch());
        Assert.True(Near(span.X, 22.0f)); // 11 in, doubled
        Assert.True(Near(span.Y, 42.0f)); // and 10 wide, doubled
        Assert.Null(bed.Add("{atlas}#nobody").Drawable);
    }

    [Fact]
    public void ASpriteAtlassClipPlaysOnTheGuisClockRoundAndRoundOrOnce()
    {
        Bed bed = new Bed();
        Diligent.GUI.Image walk = bed.Add("{atlas}#walk");
        SpriteClipDrawable clip = Assert.IsType<SpriteClipDrawable>(walk.Drawable);
        Assert.True(Near(walk.Size.X, 16.0f));
        Assert.Equal(0, clip.CurrentFrame);
        walk.ClearNeedsRedraw();
        bed.Root.Context.Update(SceneFixtures.Seconds(0.15));
        Assert.Equal(1, clip.CurrentFrame);
        Assert.True(walk.NeedsRedraw);
        bed.Root.Context.Update(SceneFixtures.Seconds(0.2)); // 0.35: past the end, round to 0.05
        Assert.Equal(0, clip.CurrentFrame);

        Diligent.GUI.Image wave = bed.Add("{atlas}#wave");
        SpriteClipDrawable once = Assert.IsType<SpriteClipDrawable>(wave.Drawable);
        bed.Root.Context.Update(SceneFixtures.Seconds(0.25));
        Assert.Equal(1, once.CurrentFrame); // holds the last frame
        Assert.False(once.IsAnimated);
        bed.Root.Context.Update(SceneFixtures.Seconds(0.25));
        Assert.Equal(1, once.CurrentFrame);
        Assert.True(clip.IsAnimated); // the loop plays on
    }

    [Fact]
    public void ASrcWrittenAsAUrlIsItsPath()
    {
        Diligent.GUI.Image w = new Diligent.GUI.Image { Source = "url( \"pic.png\" )" };
        Assert.Equal("pic.png", w.Source);
        w.Source = "url(star)";
        Assert.Equal("star", w.Source);
    }
}
