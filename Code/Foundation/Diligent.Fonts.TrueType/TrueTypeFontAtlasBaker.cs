using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Fonts.TrueType;

/// Bakes a parsed TrueType font into a coverage atlas.
public sealed class TrueTypeFontAtlasBaker : IFontAtlasBaker
{
    public ReadOnlySpan<string> SupportedExtensions => TrueTypeCommon.Extensions;

    public bool SupportsExtension(ReadOnlySpan<char> fileExtension)
        => TrueTypeCommon.IsSupportedExtension(fileExtension);

    public bool CanBake(IFont font)
        => (font is not null) && (font.BackendTypeId == TrueTypeCommon.BackendTypeId);

    /// COVERAGE only. A distance field request over the same font belongs to the MSDF baker, and
    /// the two are told apart by the mode alone: they take the same font type, so without this
    /// check whichever registered first would answer for both.
    public bool CanBake(IFont font, FontLoadOptions options)
        => CanBake(font) && (options.AtlasMode == AtlasMode.Coverage);

    public Result<IFontAtlas, FontLoadResult> Bake(IFont font, FontLoadOptions options)
    {
        if (!CanBake(font))
        {
            return Result<IFontAtlas, FontLoadResult>.Fail(FontLoadResult.UnsupportedFormat);
        }

        // The range's glyphs, and what the registered shaper's substitutions reach from them.
        List<int> reachable = [];
        TextShaperFactory.ReachableGlyphs(font, options, reachable);

        TrueTypeFontAtlas atlas = new TrueTypeFontAtlas();
        FontLoadResult result = atlas.Create((TrueTypeFont)font, options,
            CollectionsMarshal.AsSpan(reachable));
        if (result != FontLoadResult.Success)
        {
            atlas.Dispose();
            return Result<IFontAtlas, FontLoadResult>.Fail(result);
        }

        return Result<IFontAtlas, FontLoadResult>.Ok(atlas);
    }
}
