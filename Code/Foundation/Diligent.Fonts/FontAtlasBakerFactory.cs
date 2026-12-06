using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Fonts;

/// The registered bakers, dispatch to them, and the optional bake cache.
///
/// Owns what is registered, exactly as FontParserFactory does.
public static class FontAtlasBakerFactory
{
    private static readonly List<IFontAtlasBaker> Bakers = [];

    /// NOT owned: the app installs this and the app disposes it.
    private static IFontAtlasCache? s_cache;

    public static IFontAtlasCache? AtlasCache => s_cache;

    public static int BakerCount => Bakers.Count;

    public static bool HasBakers => Bakers.Count > 0;

    public static void RegisterBaker(IFontAtlasBaker? baker)
    {
        if (baker is null)
        {
            return;
        }

        foreach (IFontAtlasBaker existing in Bakers)
        {
            if (ReferenceEquals(existing, baker))
            {
                return;
            }
        }

        Bakers.Add(baker);
    }

    /// Takes a baker back out AND gives ownership back: the caller disposes it.
    ///
    /// Returns whether it was actually in the table, which is how a caller knows ownership came
    /// back. False means somebody already emptied the registry, which disposed it.
    public static bool UnregisterBaker(IFontAtlasBaker baker)
    {
        for (int i = 0; i < Bakers.Count; i++)
        {
            if (ReferenceEquals(Bakers[i], baker))
            {
                Bakers.RemoveAt(i);
                return true;
            }
        }

        return false;
    }

    public static IFontAtlasBaker? GetBakerForExtension(ReadOnlySpan<char> fileExtension)
    {
        foreach (IFontAtlasBaker baker in Bakers)
        {
            if (baker.SupportsExtension(fileExtension))
            {
                return baker;
            }
        }

        return null;
    }

    public static IFontAtlasBaker? GetBakerForFont(IFont font)
    {
        foreach (IFontAtlasBaker baker in Bakers)
        {
            if (baker.CanBake(font))
            {
                return baker;
            }
        }

        return null;
    }

    /// The options aware pick, which routes a distance field request to the distance field baker
    /// and a coverage request to the raster one even though both take the same font.
    public static IFontAtlasBaker? GetBakerForFont(IFont font, FontLoadOptions options)
    {
        foreach (IFontAtlasBaker baker in Bakers)
        {
            if (baker.CanBake(font, options))
            {
                return baker;
            }
        }

        return null;
    }

    /// Installs the bake cache, or clears it with null. App owned; never disposed here.
    public static void SetAtlasCache(IFontAtlasCache? cache) => s_cache = cache;

    /// Bakes an atlas, consulting the cache first.
    ///
    /// The baker is picked BEFORE the cache is asked, so an unbakeable font is refused rather than
    /// answered out of a cache that happens to hold something for it.
    public static Result<IFontAtlas, FontLoadResult> Bake(IFont font, FontLoadOptions options)
    {
        IFontAtlasBaker? baker = GetBakerForFont(font, options);
        if (baker is null)
        {
            return FontLoadResult.UnsupportedFormat;
        }

        if (s_cache is not null)
        {
            IFontAtlas? cached = s_cache.TryLoad(font, options);
            if (cached is not null)
            {
                // Spelt out rather than returned through the implicit conversion: C# forbids a
                // user defined conversion whose source is an INTERFACE, so an atlas never
                // converts to its own Result the way a float or a reason does.
                return Result<IFontAtlas, FontLoadResult>.Ok(cached);
            }
        }

        Result<IFontAtlas, FontLoadResult> baked = baker.Bake(font, options);
        if (baked.TryGetValue(out IFontAtlas? atlas))
        {
            s_cache?.Store(font, options, atlas);
        }

        return baked;
    }

    public static Result<IFontAtlas, FontLoadResult> BakeFromExtension(
        ReadOnlySpan<char> fileExtension, IFont font, FontLoadOptions options)
    {
        IFontAtlasBaker? baker = GetBakerForExtension(fileExtension);
        if (baker is null)
        {
            return FontLoadResult.UnsupportedFormat;
        }

        return baker.Bake(font, options);
    }

    /// Empties the registry and disposes the bakers it still owns. Leaves the cache alone, which
    /// the app owns.
    public static void Shutdown()
    {
        foreach (IFontAtlasBaker baker in Bakers)
        {
            (baker as IDisposable)?.Dispose();
        }

        Bakers.Clear();
    }
}
