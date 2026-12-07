using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Xunit;
using static Diligent.Fonts.Coverage.Tests.BakedFontTests;

namespace Diligent.Fonts.Coverage.Tests;

/// The pre-rasterised atlas: a coverage buffer and a region per glyph.
public class BakedFontAtlasTests
{
    /// The buffer is TAKEN, not copied: an atlas is a megabyte or two and one copy per bake is
    /// worth avoiding.
    [Fact]
    public void SetPixelsTakesTheBuffer()
    {
        BakedFontAtlas atlas = new BakedFontAtlas();
        List<byte> pixels = [];
        Resize(pixels, 64 * 64);
        for (int i = 0; i < pixels.Count; i++)
        {
            pixels[i] = (byte)(i & 0xFF);
        }

        // The Beef compared `PixelData.Ptr` against the list's `Ptr`. Unsafe.AreSame over the
        // span's first element is that same comparison: it asks whether the two refer to one
        // address, which is the only thing that distinguishes taking from copying.
        ref byte original = ref MemoryMarshal.GetReference(CollectionsMarshal.AsSpan(pixels));
        atlas.SetPixels(64, 64, pixels);

        Assert.Equal(64u, atlas.Width);
        Assert.Equal(64u, atlas.Height);
        Assert.Equal(64 * 64, atlas.PixelData.Length);
        Assert.Equal(0, atlas.PixelData[0]);
        Assert.Equal(255, atlas.PixelData[255]);

        // Taken, not copied.
        Assert.True(Unsafe.AreSame(ref original,
            ref MemoryMarshal.GetReference(atlas.PixelData)));
    }

    /// Setting a second buffer replaces the first, so an atlas rebaked at a new size reports the
    /// new one throughout.
    ///
    /// The Beef's case was about the DELETE: the first list had to be freed or a rebake leaked it.
    /// Here the dropped list is collected, so what is left to check is that nothing of the first
    /// buffer is still being reported.
    [Fact]
    public void SetPixelsReplacesWhatWasHeld()
    {
        BakedFontAtlas atlas = new BakedFontAtlas();

        List<byte> first = [];
        Resize(first, 16);
        atlas.SetPixels(4, 4, first);

        List<byte> second = [];
        Resize(second, 64);
        second[0] = 7;
        atlas.SetPixels(8, 8, second);

        Assert.Equal(8u, atlas.Width);
        Assert.Equal(8u, atlas.Height);
        Assert.Equal(64, atlas.PixelData.Length);
        Assert.Equal(7, atlas.PixelData[0]);
    }

    [Fact]
    public void TheRegionTableAnswersForWhatWasPacked()
    {
        BakedFontAtlas atlas = MakeAtlas();
        atlas.SetWhitePixelUV(0.99f, 0.99f);

        Assert.True(atlas.Contains('A'));
        Assert.False(atlas.Contains('Z'));

        Assert.True(atlas.TryGetRegion('A', out AtlasRegion region));
        Assert.Equal(16, region.X);
        Assert.Equal(32, region.Y);
        Assert.Equal(12, region.Width);
        Assert.Equal(14, region.Height);
        Assert.True(Near(region.OffsetY, -10.0f));
        Assert.True(Near(region.AdvanceX, 13.5f));

        // And the out value is cleared, not left as it was.
        Assert.False(atlas.TryGetRegion('Z', out AtlasRegion missing));
        Assert.True(missing.IsEmpty);

        // The white texel is what lets a caret or an underline be drawn from the SAME texture, and
        // so the same draw call, as the text.
        Assert.True(Near(atlas.WhitePixelUV.X, 0.99f));
        Assert.True(Near(atlas.WhitePixelUV.Y, 0.99f));

        // The table is readable for tooling.
        Assert.Single(atlas.Regions);
    }

    [Fact]
    public void AQuadStepsTheCursorPastTheGlyph()
    {
        BakedFontAtlas atlas = MakeAtlas();

        float cursorX = 100.0f;
        Assert.True(atlas.GetGlyphQuad('A', ref cursorX, 50.0f, out GlyphQuad quad));

        // 100 plus the offset, 50 minus 10, 101 plus the width, 40 plus the height.
        Assert.True(Near(quad.X0, 101.0f));
        Assert.True(Near(quad.Y0, 40.0f));
        Assert.True(Near(quad.X1, 113.0f));
        Assert.True(Near(quad.Y1, 54.0f));

        // And the cursor stepped by the ADVANCE, not the width.
        Assert.True(Near(cursorX, 113.5f));

        // The UVs are the region normalised into the atlas.
        Assert.True(Near(quad.U0, 16.0f / 128.0f));
        Assert.True(Near(quad.V0, 32.0f / 128.0f));
        Assert.True(Near(quad.U1, 28.0f / 128.0f));
        Assert.True(Near(quad.V1, 46.0f / 128.0f));
    }

    /// The absolute placement must not move the caller's cursor: it is for drawing a glyph
    /// somewhere chosen, not for walking a run of text.
    [Fact]
    public void APlacedQuadLeavesTheCursorAlone()
    {
        BakedFontAtlas atlas = MakeAtlas();

        float cursorX = 100.0f;
        Assert.True(atlas.GetGlyphQuadAt('A', 10.0f, 20.0f, out GlyphQuad quad));
        Assert.True(Near(quad.X0, 11.0f));
        Assert.True(Near(quad.Y0, 10.0f));

        // Untouched.
        Assert.True(Near(cursorX, 100.0f));
    }

    /// A glyph the atlas does not have is reported, rather than drawn as whatever happened to be
    /// at those texels.
    [Fact]
    public void AMissingGlyphIsRefused()
    {
        BakedFontAtlas atlas = MakeAtlas();

        float cursorX = 100.0f;
        Assert.False(atlas.GetGlyphQuad('Z', ref cursorX, 50.0f, out GlyphQuad quad));

        // And the cursor does not move for it, and the quad is cleared.
        Assert.True(Near(cursorX, 100.0f));
        Assert.True(Near(quad.Width, 0.0f));

        Assert.False(atlas.GetGlyphQuadAt('Z', 0.0f, 0.0f, out _));
    }

    /// Whitespace has an advance and no pixels. False means nothing to draw, which is NOT the same
    /// as the glyph being missing: the cursor still moves.
    [Fact]
    public void WhitespaceAdvancesWithoutAQuad()
    {
        BakedFontAtlas atlas = MakeAtlas();
        atlas.SetRegion(' ', new AtlasRegion(0, 0, 0, 0, 0, 0, 6.0f));

        float cursorX = 100.0f;
        Assert.False(atlas.GetGlyphQuad(' ', ref cursorX, 50.0f, out _));

        // Stepped by the advance even though nothing was drawn.
        Assert.True(Near(cursorX, 106.0f));
    }

    /// A packer rasterises glyph bitmaps at oversample times the logical size while the offsets
    /// and advances it records stay logical. The screen span therefore divides back down; not
    /// doing so draws every glyph at twice its size, overlapping its neighbours, while the cursor
    /// still steps by the logical advance.
    [Fact]
    public void OversamplingShrinksTheSpanAndNothingElse()
    {
        BakedFontAtlas atlas = MakeAtlas();
        atlas.SetOversample(2.0f, 2.0f);
        Assert.True(Near(atlas.OversampleX, 2.0f));

        float cursorX = 100.0f;
        Assert.True(atlas.GetGlyphQuad('A', ref cursorX, 50.0f, out GlyphQuad quad));

        // The offset is logical and does not scale.
        Assert.True(Near(quad.X0, 101.0f));

        // Twelve raw texels are six logical pixels.
        Assert.True(Near(quad.Width, 6.0f));
        Assert.True(Near(quad.Height, 7.0f));

        // The advance is logical too.
        Assert.True(Near(cursorX, 113.5f));

        // The UVs still name the RAW texels: the texture did not change.
        Assert.True(Near(quad.U1, 28.0f / 128.0f));
    }

    /// A zero or negative factor would divide the span to infinity, so it is refused in favour of
    /// one.
    [Fact]
    public void ANonsenseOversampleFallsBackToOne()
    {
        BakedFontAtlas atlas = new BakedFontAtlas();
        atlas.SetOversample(0.0f, -3.0f);
        Assert.True(Near(atlas.OversampleX, 1.0f));
        Assert.True(Near(atlas.OversampleY, 1.0f));
    }

    [Fact]
    public void ClearForReloadEmptiesInPlace()
    {
        BakedFontAtlas atlas = MakeAtlas();
        atlas.SetWhitePixelUV(0.5f, 0.5f);

        atlas.ClearForReload();

        Assert.Equal(0u, atlas.Width);
        Assert.Equal(0u, atlas.Height);
        Assert.Equal(0, atlas.PixelData.Length);
        Assert.False(atlas.Contains('A'));
        Assert.True(Near(atlas.WhitePixelUV.X, 0.0f));

        // And it takes a fresh bake.
        List<byte> pixels = [];
        Resize(pixels, 4);
        atlas.SetPixels(2, 2, pixels);
        atlas.SetRegion('B', new AtlasRegion(0, 0, 1, 1, 0, 0, 1.0f));
        Assert.True(atlas.Contains('B'));
        Assert.Equal(2u, atlas.Width);
    }

    /// An empty atlas answers an empty span rather than a window onto nothing.
    ///
    /// The Beef also asserted `PixelData.Ptr == null`. A C# span over an empty list is empty but
    /// its reference is not required to be null, and nothing reads it, so the assertion with
    /// meaning is the length.
    [Fact]
    public void AnEmptyAtlasHasNoPixels()
    {
        BakedFontAtlas atlas = new BakedFontAtlas();
        Assert.Equal(0, atlas.PixelData.Length);

        // A baked atlas is coverage unless it says otherwise. Through the INTERFACE, because both
        // of these are default interface members: BakedFontAtlas does not restate them, and C#
        // reaches a default member only through the interface type.
        IFontAtlas view = atlas;
        Assert.Equal(AtlasMode.Coverage, view.Mode);
        Assert.True(Near(view.DistanceFieldRange, 0.0f));
    }

    /// A 128 by 128 atlas with one glyph at texels (16,32) sized 12 by 14, offset (1,-10) and
    /// advancing 13.5, so the arithmetic in these cases can be checked by hand.
    private static BakedFontAtlas MakeAtlas(uint size = 128)
    {
        BakedFontAtlas atlas = new BakedFontAtlas();
        List<byte> pixels = [];
        Resize(pixels, (int)size * (int)size);
        atlas.SetPixels(size, size, pixels);
        atlas.SetRegion('A', new AtlasRegion(16, 32, 12, 14, 1.0f, -10.0f, 13.5f));
        return atlas;
    }

    /// The Beef's `List.Resize`, which grows a list to a count of zeroed elements. A C# list has
    /// no counterpart: a capacity is not a count, so the elements have to be added.
    private static void Resize(List<byte> list, int count)
    {
        list.Capacity = count;
        for (int i = list.Count; i < count; i++)
        {
            list.Add(0);
        }
    }
}
