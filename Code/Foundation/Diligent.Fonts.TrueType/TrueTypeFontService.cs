using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Imaging;
using Diligent.VFS;

namespace Diligent.Fonts.TrueType;

/// A font service over real TrueType and OpenType files.
///
/// Loads through the source format pipeline: parse, bake an atlas, expand it to something a
/// renderer can upload. With a file system set, a locator is a path opened through it; without
/// one it is a disk path, which is what a sandbox or a tool wants.
///
/// A distance field family serves every size from one bake, through scaled views. A coverage
/// family is baked again at each size asked for (once, rounded to whole pixels, from its kept
/// source), so a label's font size is the size it draws at.
public sealed class TrueTypeFontService : IFontService, IDisposable
{
    /// Coverage sizes baked per family.
    private const int MaxBakedSizes = 24;

    /// Distance-field views per family.
    private const int MaxScaledViews = 64;

    private readonly IFileSystem? m_fileSystem;
    private readonly List<FontEntry> m_fonts = [];
    private readonly List<FamilySource> m_sources = [];

    /// The sizes of a family that failed to bake: BakeSize does not try them again.
    private readonly List<FailedBake> m_failedBakes = [];

    private string m_defaultFamily = "Default";
    private CachedFont? m_defaultFont;

    /// `fileSystem` is optional and BORROWED.
    public TrueTypeFontService(IFileSystem? fileSystem = null)
    {
        m_fileSystem = fileSystem;
        TrueTypeFonts.Initialize();
    }

    /// The fonts it holds: each bake and each scaled view.
    public int FontCount => m_fonts.Count;

    /// The sizes that would not bake.
    public int FailedBakeCount => m_failedBakes.Count;

    /// Loads a family from a locator and bakes its atlas. The FIRST font loaded becomes the
    /// default, so a host that loads one never has to name it again.
    public FontLoadResult LoadFont(string familyName, string locator,
        FontLoadOptions? options = null)
    {
        FontLoadOptions loadOptions = options ?? FontLoadOptions.ExtendedLatin();
        FontLoadResult result = LoadFontUnremembered(familyName, locator, loadOptions);
        if (result == FontLoadResult.Success)
        {
            Remember(familyName, locator, default, loadOptions);
        }

        return result;
    }

    /// Loads a family from TTF or OTF bytes already in memory: the EMBEDDED fallback, so a
    /// relocated build still has a face whatever the disk looks like.
    public FontLoadResult LoadFontFromMemory(string familyName, ReadOnlySpan<byte> bytes,
        FontLoadOptions? options = null)
    {
        FontLoadOptions loadOptions = options ?? FontLoadOptions.ExtendedLatin();
        FontLoadResult result = BakeFromMemory(familyName, bytes, loadOptions);
        if (result == FontLoadResult.Success)
        {
            Remember(familyName, string.Empty, bytes, loadOptions);
        }

        return result;
    }

    /// Changes which family GetFont(pixelHeight) answers with.
    public void SetDefaultFamily(string name) => m_defaultFamily = name;

    // ---- IFontService ----

    public string DefaultFontFamily => m_defaultFamily;

    public bool HasFamily(string familyName)
    {
        foreach (FontEntry entry in m_fonts)
        {
            if (FamilyEquals(entry.Family, familyName))
            {
                return true;
            }
        }

        return false;
    }

    public CachedFont? GetFont(float pixelHeight) => GetFont(m_defaultFamily, pixelHeight);

    public CachedFont? GetFont(string familyName, float pixelHeight)
    {
        FontEntry? exact = FindExact(familyName, pixelHeight);
        if (exact is not null)
        {
            return exact.Cached;
        }

        FontEntry? closest = FindClosest(familyName, pixelHeight);
        if (closest is null)
        {
            return m_defaultFont;
        }

        // A distance field family serves EVERY size from one bake, so a request for a size it
        // was not baked at gets a scaled view rather than the bake's own tables, which would
        // shape glyphs at the bake size and place them at this one.
        if ((closest.Cached?.Atlas is not null)
            && (closest.Cached.Atlas.Mode == AtlasMode.DistanceField)
            && (System.Math.Abs(closest.PixelHeight - pixelHeight) > 0.0001f))
        {
            // Sizes to a quarter pixel, and so many to a family: entries are never freed (the
            // GUI holds them without counting), so a size that animates must not leave one
            // behind for every value it passes through.
            float quantized = Diligent.Core.Math.Round(pixelHeight * 4.0f) * 0.25f;
            FontEntry? near = FindExact(familyName, quantized);
            if (near is not null)
            {
                return near.Cached;
            }

            if (CountEntries(familyName, true) >= MaxScaledViews)
            {
                return closest.Cached;
            }

            return SynthesizeScaled(closest, familyName, quantized);
        }

        // A coverage atlas holds glyphs at its one size: drawn at another, the text came out at
        // the bake's size whatever was asked (every label in a game without a UI font drew
        // alike). Bake the size asked for, once, from the family's source.
        CachedFont? baked = BakeSize(familyName, pixelHeight);
        return baked ?? closest.Cached;
    }

    public ImageData? GetAtlasTexture(CachedFont? font)
    {
        foreach (FontEntry entry in m_fonts)
        {
            if (ReferenceEquals(entry.Cached, font))
            {
                return entry.Texture;
            }
        }

        return null;
    }

    public ImageData? GetAtlasTexture(string familyName, float pixelHeight)
    {
        // The size's own bake, if it wants one.
        _ = GetFont(familyName, pixelHeight);

        FontEntry? exact = FindExact(familyName, pixelHeight);
        if (exact is not null)
        {
            return exact.Texture;
        }

        FontEntry? closest = FindClosest(familyName, pixelHeight);
        if (closest is not null)
        {
            return closest.Texture;
        }

        foreach (FontEntry entry in m_fonts)
        {
            if (ReferenceEquals(entry.Cached, m_defaultFont))
            {
                return entry.Texture;
            }
        }

        return null;
    }

    /// The service owns its fonts, so giving one back is nothing to do.
    public void ReleaseFont(CachedFont? font)
    {
    }

    /// What the Beef's destructor did. Every entry's font, atlas and shaper go, and the textures
    /// it owns; a shared texture belongs to the base entry and is left to that one.
    public void Dispose()
    {
        foreach (FontEntry entry in m_fonts)
        {
            entry.Cached?.Dispose();
            if (!entry.SharedTexture)
            {
                (entry.Texture as IDisposable)?.Dispose();
            }
        }

        m_fonts.Clear();
        m_defaultFont = null;
    }

    /// Case insensitive, because a family is written however the caller felt like writing it.
    private static bool FamilyEquals(string a, string b)
        => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// The shaper a font gets: the registered backend's (HarfBuzz, when installed), else the
    /// basic one.
    private static ITextShaper MakeShaper()
        => TextShaperFactory.Create() ?? new TrueTypeTextShaper();

    /// Parses `locator` and bakes it at `options`: LoadFont, and a coverage family's next size.
    private FontLoadResult LoadFontUnremembered(string familyName, string locator,
        FontLoadOptions options)
    {
        IFont font;
        if (m_fileSystem is not null)
        {
            IStream? stream = m_fileSystem.Open(locator, Diligent.Core.IO.FileMode.Read);
            if (stream is null)
            {
                return FontLoadResult.FileNotFound;
            }

            try
            {
                string fileExtension = System.IO.Path.GetExtension(locator);
                Result<IFont, FontLoadResult> parsed =
                    FontParserFactory.ParseFromStream(stream, fileExtension, options);
                if (parsed.IsError)
                {
                    return parsed.Error;
                }

                font = parsed.Value;
            }
            finally
            {
                (stream as IDisposable)?.Dispose();
            }
        }
        else
        {
            Result<IFont, FontLoadResult> parsed =
                FontParserFactory.ParseFromFile(locator, options);
            if (parsed.IsError)
            {
                return parsed.Error;
            }

            font = parsed.Value;
        }

        return CacheFont(familyName, font, options);
    }

    private FontLoadResult BakeFromMemory(string familyName, ReadOnlySpan<byte> bytes,
        FontLoadOptions options)
    {
        Result<IFont, FontLoadResult> parsed =
            FontParserFactory.ParseFromMemory(bytes, ".ttf", options);
        return parsed.IsError
            ? parsed.Error
            : CacheFont(familyName, parsed.Value, options);
    }

    /// The first load names the family's source; a later one, another size of it, does not.
    private void Remember(string familyName, string locator, ReadOnlySpan<byte> bytes,
        FontLoadOptions options)
    {
        foreach (FamilySource existing in m_sources)
        {
            if (FamilyEquals(existing.Family, familyName))
            {
                return;
            }
        }

        m_sources.Add(new FamilySource
        {
            Family = familyName,
            Locator = locator,
            Bytes = bytes.IsEmpty ? [] : bytes.ToArray(),
            Options = options,
        });
    }

    /// A coverage family baked at `pixelHeight`, rounded to whole pixels from 4 to 256, its atlas
    /// grown until the glyphs fit (to 4096 a side). Null when the family has no kept source or
    /// the bake fails, and the caller then draws with the closest bake.
    private CachedFont? BakeSize(string familyName, float pixelHeight)
    {
        FamilySource? source = null;
        foreach (FamilySource candidate in m_sources)
        {
            if (FamilyEquals(candidate.Family, familyName))
            {
                source = candidate;
                break;
            }
        }

        if ((source is null) || (source.Options.AtlasMode == AtlasMode.DistanceField))
        {
            return null;
        }

        float rounded = System.Math.Clamp(Diligent.Core.Math.Round(pixelHeight), 4.0f, 256.0f);
        FontEntry? already = FindExact(familyName, rounded);
        if (already is not null)
        {
            return already.Cached;
        }

        // A size that would not bake is not tried again on every request for it, and a family
        // bakes so many sizes before the closest serves the rest (bakes are never freed).
        foreach (FailedBake failed in m_failedBakes)
        {
            if ((failed.Size == rounded) && FamilyEquals(failed.Family, familyName))
            {
                return null;
            }
        }

        if (CountEntries(familyName, false) >= MaxBakedSizes)
        {
            return null;
        }

        FontLoadOptions options = source.Options;
        options.PixelHeight = rounded;

        // The atlas the family loaded with, grown with the size: glyph area goes with its square.
        float grow = System.Math.Max(1.0f, rounded / System.Math.Max(source.Options.PixelHeight, 1.0f));
        uint side = System.Math.Max(source.Options.AtlasWidth, source.Options.AtlasHeight);
        while ((side < source.Options.AtlasWidth * grow) && (side < 4096))
        {
            side *= 2;
        }

        while (true)
        {
            options.AtlasWidth = side;
            options.AtlasHeight = side;
            FontLoadResult result = FontLoadResult.Unknown;
            if (source.Bytes.Length > 0)
            {
                result = BakeFromMemory(familyName, source.Bytes, options);
            }
            else if (source.Locator.Length > 0)
            {
                result = LoadFontUnremembered(familyName, source.Locator, options);
            }

            if (result == FontLoadResult.Success)
            {
                return FindExact(familyName, rounded)?.Cached;
            }

            if ((result != FontLoadResult.AtlasPackingFailed) || (side >= 4096))
            {
                m_failedBakes.Add(new FailedBake { Family = familyName, Size = rounded });
                return null;
            }

            side *= 2;
        }
    }

    /// The family's entries: its scaled views (`views`) or its own bakes.
    private int CountEntries(string familyName, bool views)
    {
        int count = 0;
        foreach (FontEntry entry in m_fonts)
        {
            if ((entry.SharedTexture == views) && FamilyEquals(entry.Family, familyName))
            {
                count++;
            }
        }

        return count;
    }

    /// A per size entry over a distance field base: the views BORROW the base's font and atlas,
    /// the CachedFont owns the views and its own shaper, and the entry shares the base's texture.
    /// Kept in the list so the next request for this size finds it exactly.
    private CachedFont SynthesizeScaled(FontEntry baseEntry, string familyName, float pixelHeight)
    {
        ScaledFontView fontView = new ScaledFontView(baseEntry.Cached!.Font, pixelHeight);
        ScaledFontAtlasView atlasView =
            new ScaledFontAtlasView(baseEntry.Cached.Atlas, fontView.Scale);
        CachedFont cached = new CachedFont(fontView, atlasView, MakeShaper());

        m_fonts.Add(new FontEntry
        {
            Family = familyName,
            PixelHeight = pixelHeight,
            Cached = cached,
            Texture = baseEntry.Texture,
            SharedTexture = true,
        });

        return cached;
    }

    /// Bakes, expands and records. TAKES OWNERSHIP of `font`, which it disposes on any failure.
    private FontLoadResult CacheFont(string familyName, IFont font, FontLoadOptions options)
    {
        Result<IFontAtlas, FontLoadResult> baked = FontAtlasBakerFactory.Bake(font, options);
        if (baked.IsError)
        {
            (font as IDisposable)?.Dispose();
            return baked.Error;
        }

        IFontAtlas atlas = baked.Value;

        // A distance field atlas already holds RGBA texels, the signed distance channels, and is
        // wrapped LINEAR: the field is geometry, not colour, and an sRGB decode would bend it. A
        // coverage atlas is single channel and expands to RGBA8.
        ImageData? texture = atlas.Mode == AtlasMode.DistanceField
            ? new OwnedImageData(atlas.Width, atlas.Height, PixelFormat.RGBA8, atlas.PixelData,
                ImageColorSpace.Linear)
            : FontAtlasTexture.ExpandR8ToRGBA8(atlas);
        if (texture is null)
        {
            (atlas as IDisposable)?.Dispose();
            (font as IDisposable)?.Dispose();
            return FontLoadResult.OutOfMemory;
        }

        FontEntry entry = new FontEntry
        {
            Family = familyName,
            PixelHeight = options.PixelHeight,
            Cached = new CachedFont(font, atlas, MakeShaper()),
            Texture = texture,
            SharedTexture = false,
        };
        m_fonts.Add(entry);

        if (m_defaultFont is null)
        {
            m_defaultFont = entry.Cached;
            m_defaultFamily = familyName;
        }

        return FontLoadResult.Success;
    }

    private FontEntry? FindExact(string family, float pixelHeight)
    {
        foreach (FontEntry entry in m_fonts)
        {
            if (FamilyEquals(entry.Family, family)
                && (System.Math.Abs(entry.PixelHeight - pixelHeight) < 0.001f))
            {
                return entry;
            }
        }

        return null;
    }

    /// The nearest BAKED size. A synthesized entry is skipped: scaling a scaled view would
    /// compound the two scales.
    private FontEntry? FindClosest(string family, float pixelHeight)
    {
        FontEntry? best = null;
        float bestDifference = float.MaxValue;

        foreach (FontEntry entry in m_fonts)
        {
            if (entry.SharedTexture || !FamilyEquals(entry.Family, family))
            {
                continue;
            }

            float difference = System.Math.Abs(entry.PixelHeight - pixelHeight);
            if (difference < bestDifference)
            {
                bestDifference = difference;
                best = entry;
            }
        }

        return best;
    }

    /// Where a family came from, to bake it again at another size.
    private sealed class FamilySource
    {
        public string Family { get; init; } = string.Empty;

        /// A LoadFont locator; empty for in-memory bytes.
        public string Locator { get; init; } = string.Empty;

        /// A LoadFontFromMemory face, the service's own copy.
        public byte[] Bytes { get; init; } = [];

        public FontLoadOptions Options { get; init; }
    }

    /// One family at one baked size, with the texture its atlas expanded to.
    private sealed class FontEntry
    {
        public string Family { get; init; } = string.Empty;

        public float PixelHeight { get; init; }

        /// Owns its font, atlas and shaper.
        public CachedFont? Cached { get; init; }

        /// Owned unless SharedTexture, in which case it belongs to the base entry.
        public ImageData? Texture { get; init; }

        public bool SharedTexture { get; init; }
    }

    /// A size of a family that would not bake.
    private sealed class FailedBake
    {
        public string Family { get; init; } = string.Empty;

        public float Size { get; init; }
    }
}
