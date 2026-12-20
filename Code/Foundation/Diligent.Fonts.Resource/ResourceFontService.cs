using System;
using System.Collections.Generic;
using Diligent.Core.Logging;
using Diligent.Fonts.TrueType;
using Diligent.Imaging;
using Diligent.Resource;

namespace Diligent.Fonts.Resource;

/// Resolves (family, size) over bound Font PRODUCTS.
///
/// The host binds fonts through the resource manager and registers the products here; the UI then
/// asks for a family and a size and never learns where either came from.
///
/// OWNERSHIP is the awkward part. A CachedFont disposes its font, atlas and shaper, but for a
/// registered product the font and atlas belong to the PRODUCT, and only the shaper is ours. The
/// Beef nulled those two fields before deleting the CachedFont; here they are get-only, so a base
/// entry disposes its SHAPER alone and a synthesized entry, whose font and atlas really are
/// wrappers this service made, disposes the whole thing.
public sealed class ResourceFontService : IFontService, IDisposable
{
    private readonly List<ServiceEntry> m_entries = [];

    /// What keeps the fonts' products loaded while this service points into them, one hold each
    /// and this service's own.
    private readonly List<ResourceHold> m_holds = [];

    private string m_defaultFamily = string.Empty;

    public int EntryCount => m_entries.Count;

    public string DefaultFontFamily => m_defaultFamily;

    /// Keeps `hold` for as long as this service lives: its entries point into the product's
    /// tables, and a service retired while labels still hold its fonts lives on.
    ///
    /// The Beef took a reference on a shared hold. C#'s ResourceHold has ONE owner, so the
    /// caller hands one over and this disposes it; a second owner makes a second hold.
    public void Hold(ResourceHold? hold)
    {
        if (hold is null)
        {
            return;
        }

        m_holds.Add(hold);
    }

    public void Clear()
    {
        foreach (ServiceEntry entry in m_entries)
        {
            if (entry.Cached is null)
            {
                continue;
            }

            if (entry.OwnsViews)
            {
                // The views and the shaper are ours.
                entry.Cached.Dispose();
            }
            else
            {
                // Product owned: the shaper alone is ours to let go.
                (entry.Cached.Shaper as IDisposable)?.Dispose();
            }
        }

        m_entries.Clear();
        m_defaultFamily = string.Empty;
    }

    /// Registers a bound product, one service entry per baked size.
    ///
    /// The product is NOT owned here: the resource manager keeps it alive, and it has to outlive
    /// this service's entries because they point into its tables.
    public void AddFont(Font? font) => AddFont(font, font?.Family ?? string.Empty);

    /// As AddFont, under `family` rather than the product's own: a face a sheet declares, which
    /// text chooses by the family, weight and style the sheet gave it ("Brand SemiBold").
    public void AddFont(Font? font, string family)
    {
        if (font is null)
        {
            return;
        }

        for (int i = 0; i < font.EntryCount; i++)
        {
            FontEntry productEntry = font.EntryAt(i);
            if ((productEntry.Font is null) || (productEntry.Atlas is null))
            {
                continue;
            }

            m_entries.Add(new ServiceEntry
            {
                Family = family,
                PixelHeight = productEntry.PixelHeight,

                // The basic shaper reads only metrics and glyph info, so it serves a baked font
                // perfectly well; a fuller one reads the file the font lends.
                Cached = new CachedFont(productEntry.Font, productEntry.Atlas, MakeShaper()),
                Image = productEntry.AtlasImage,
            });
        }

        if (string.IsNullOrEmpty(m_defaultFamily) && (font.EntryCount > 0))
        {
            m_defaultFamily = family;
        }
    }

    public void SetDefaultFamily(string family) => m_defaultFamily = family;

    public CachedFont? GetFont(float pixelHeight) => GetFont(m_defaultFamily, pixelHeight);

    public CachedFont? GetFont(string familyName, float pixelHeight)
    {
        // A family with no bake is drawn in the default, so it is looked up as the default: a
        // view made for it is cached under the default's name, and found there the next time.
        string family = HasBase(familyName) ? familyName : m_defaultFamily;
        ServiceEntry? exact = FindExact(family, pixelHeight);
        if (exact is not null)
        {
            return exact.Cached;
        }

        ServiceEntry? entry = FindClosest(family, pixelHeight);
        if (entry is null)
        {
            return null;
        }

        if ((entry.Cached?.Atlas is null) || (entry.PixelHeight == pixelHeight))
        {
            return entry.Cached;
        }

        // A distance field serves every size from ONE bake, so rather than hand back the
        // bake-size tables, synthesize a scaled view for the size actually asked for.
        if (entry.Cached.Atlas.Mode == AtlasMode.DistanceField)
        {
            return SynthesizeScaled(entry, pixelHeight);
        }

        // A coverage atlas is sharp only near the sizes it was baked at, so a size within its
        // ramp takes the nearest bake as it is. A size past the largest is drawn scaled up from
        // it: softer, but the size asked for, where the largest bake drew a title far too small.
        if (!HasBakeAtLeast(entry.Family, pixelHeight))
        {
            GlobalLogger.Log(LogLevel.Information,
                $"Fonts: '{entry.Family}' has no bake as large as {pixelHeight} px, so its text there is scaled up from {entry.PixelHeight} px and drawn softer; a distance-field bake is sharp at every size");
            return SynthesizeScaled(entry, pixelHeight);
        }

        return entry.Cached;
    }

    public ImageData? GetAtlasTexture(CachedFont? font)
    {
        foreach (ServiceEntry entry in m_entries)
        {
            if (ReferenceEquals(entry.Cached, font))
            {
                return entry.Image;
            }
        }

        return null;
    }

    public ImageData? GetAtlasTexture(string familyName, float pixelHeight)
    {
        ServiceEntry? entry = FindClosest(familyName, pixelHeight)
            ?? FindClosest(m_defaultFamily, pixelHeight);
        return entry?.Image;
    }

    /// Nothing to do: the products own the payloads, and the service owns the wrappers for as
    /// long as it lives.
    public void ReleaseFont(CachedFont? font)
    {
    }

    public bool HasFamily(string familyName)
    {
        foreach (ServiceEntry entry in m_entries)
        {
            if (string.Equals(entry.Family, familyName, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    public void Dispose()
    {
        Clear();
        foreach (ResourceHold hold in m_holds)
        {
            hold.Dispose();
        }

        m_holds.Clear();
    }

    /// The shaper a font gets: the registered backend's (HarfBuzz, when installed), else the
    /// basic one. Ours to make and ours to let go.
    private static ITextShaper MakeShaper()
        => TextShaperFactory.Create() ?? new TrueTypeTextShaper();

    private ServiceEntry? FindExact(string family, float pixelHeight)
    {
        foreach (ServiceEntry entry in m_entries)
        {
            if (string.Equals(entry.Family, family, StringComparison.Ordinal)
                && (Math.Abs(entry.PixelHeight - pixelHeight) < 0.001f))
            {
                return entry;
            }
        }

        return null;
    }

    /// The nearest BASE entry. Synthesized ones are skipped: they are results of an earlier
    /// request, and letting one be the base for the next would scale a scaled view.
    ///
    /// The numbers would survive that, since scaling composes and a view of a view lands on the
    /// same advance. What it would build is a CHAIN: every new size wrapping whichever happened
    /// to be nearest, each holding the last. The skip keeps every view one hop from a real bake,
    /// so no test can see the difference and the structure stays flat.
    private ServiceEntry? FindClosest(string family, float pixelHeight)
    {
        ServiceEntry? best = null;
        float bestDistance = 0;
        foreach (ServiceEntry entry in m_entries)
        {
            if (entry.OwnsViews
                || !string.Equals(entry.Family, family, StringComparison.Ordinal))
            {
                continue;
            }

            float distance = Math.Abs(entry.PixelHeight - pixelHeight);
            if ((best is null) || (distance < bestDistance))
            {
                best = entry;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// Whether `family` has a base bake.
    private bool HasBase(string family)
    {
        foreach (ServiceEntry entry in m_entries)
        {
            if (!entry.OwnsViews && string.Equals(entry.Family, family, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// Whether `family` has a base bake at least `pixelHeight` tall: a size below one is within
    /// its ramp.
    private bool HasBakeAtLeast(string family, float pixelHeight)
    {
        foreach (ServiceEntry entry in m_entries)
        {
            if (!entry.OwnsViews && string.Equals(entry.Family, family, StringComparison.Ordinal)
                && (entry.PixelHeight >= pixelHeight))
            {
                return true;
            }
        }

        return false;
    }

    /// A per-size view over a base bake (a distance field's, or a coverage ramp's largest), CACHED
    /// so the next request for this size finds it exactly rather than building another.
    ///
    /// The views borrow the base's product-owned font and atlas; the CachedFont owns the two
    /// wrappers and the shaper, which is what OwnsViews records.
    private CachedFont SynthesizeScaled(ServiceEntry baseEntry, float pixelHeight)
    {
        ScaledFontView fontView = new ScaledFontView(baseEntry.Cached!.Font, pixelHeight);
        ScaledFontAtlasView atlasView =
            new ScaledFontAtlasView(baseEntry.Cached.Atlas, fontView.Scale);

        ServiceEntry entry = new ServiceEntry
        {
            Family = baseEntry.Family,
            PixelHeight = pixelHeight,
            Image = baseEntry.Image, // the same atlas texture, at a different scale
            OwnsViews = true,
            Cached = new CachedFont(fontView, atlasView, MakeShaper()),
        };

        m_entries.Add(entry);
        return entry.Cached;
    }
}
