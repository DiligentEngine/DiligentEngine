using System;
using Diligent.Core;

namespace Diligent.Fonts.TrueType.Tests;

/// A stand in for the MSDF baker, so the service's distance field behaviour can be tested
/// without the real one.
///
/// The real baker lives in another module, and a unit test project takes exactly one module under
/// test. What matters here is only that the atlas SAYS it is a distance field, which is what the
/// service branches on.
internal sealed class FakeDistanceFieldAtlas : IFontAtlas
{
    private readonly byte[] m_pixels = new byte[16];

    public uint Width => 2;

    public uint Height => 2;

    public Span<byte> PixelData => m_pixels;

    public AtlasMode Mode => AtlasMode.DistanceField;

    public float DistanceFieldRange => 4.0f;

    public Float2 WhitePixelUV => new Float2(0.5f, 0.5f);

    public bool TryGetRegion(int glyphId, out AtlasRegion region)
    {
        region = default;
        return false;
    }

    public bool GetGlyphQuad(int glyphId, ref float cursorX, float cursorY, out GlyphQuad quad)
    {
        quad = default;
        return false;
    }

    public bool GetGlyphQuadAt(int glyphId, float x, float y, out GlyphQuad quad)
    {
        quad = default;
        return false;
    }

    /// Keyed by codepoint for now: a codepoint is its own glyph id.
    public int GlyphFor(int codepoint) => codepoint;

    public bool Contains(int glyphId) => false;
}

internal sealed class FakeDistanceFieldBaker : IFontAtlasBaker
{
    private static readonly string[] ExtensionList = [".ttf"];

    public ReadOnlySpan<string> SupportedExtensions => ExtensionList;

    public bool SupportsExtension(ReadOnlySpan<char> fileExtension)
        => fileExtension.Equals(".ttf", StringComparison.Ordinal);

    public bool CanBake(IFont font)
        => (font is not null) && (font.BackendTypeId == TrueTypeCommon.BackendTypeId);

    /// Distance field requests ONLY, which is what tells this apart from the raster baker over
    /// the same font.
    public bool CanBake(IFont font, FontLoadOptions options)
        => CanBake(font) && (options.AtlasMode == AtlasMode.DistanceField);

    public Result<IFontAtlas, FontLoadResult> Bake(IFont font, FontLoadOptions options)
        => CanBake(font)
            ? Result<IFontAtlas, FontLoadResult>.Ok(new FakeDistanceFieldAtlas())
            : Result<IFontAtlas, FontLoadResult>.Fail(FontLoadResult.UnsupportedFormat);
}
