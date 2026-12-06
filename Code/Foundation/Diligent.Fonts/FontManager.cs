using System;
using System.Collections.Generic;
using System.Threading;
using Diligent.Core;

namespace Diligent.Fonts;

/// A cache of loaded fonts keyed by path and size, safe to use from several threads.
///
/// A font load is expensive (parse, then bake a whole atlas) and the same font at the same size is
/// asked for every frame, so the cache is not an optimisation but the normal path.
public sealed class FontManager : IDisposable
{
    private readonly Lock m_lock = new Lock();
    private readonly Dictionary<FontCacheKey, CachedFont> m_cache = [];
    private readonly FontLoadOptions m_defaultOptions;
    private Func<ITextShaper>? m_shaperFactory;

    public FontManager()
        : this(FontLoadOptions.Default())
    {
    }

    public FontManager(FontLoadOptions defaultOptions) => m_defaultOptions = defaultOptions;

    public int CacheCount
    {
        get
        {
            lock (m_lock)
            {
                return m_cache.Count;
            }
        }
    }

    /// Sets what makes a shaper for each loaded font, replacing any previous one.
    public void SetShaperFactory(Func<ITextShaper>? factory) => m_shaperFactory = factory;

    /// The cached font for this path and size, loading it if it is not there yet.
    ///
    /// The load happens OUTSIDE the lock, because a bake is slow and holding the lock across it
    /// would stall every other thread asking for any font at all. The cost is that two threads can
    /// load the same font at once, which the insert below resolves.
    public CachedFont? GetFont(string path, float pixelHeight)
    {
        FontCacheKey lookupKey = new FontCacheKey(path, pixelHeight);

        lock (m_lock)
        {
            if (m_cache.TryGetValue(lookupKey, out CachedFont? cached))
            {
                cached.RefCount++;
                return cached;
            }
        }

        FontLoadOptions options = m_defaultOptions;
        options.PixelHeight = pixelHeight;

        Result<IFont, FontLoadResult> parsed = FontParserFactory.ParseFromFile(path, options);
        if (!parsed.TryGetValue(out IFont? font))
        {
            return null;
        }

        Result<IFontAtlas, FontLoadResult> baked = FontAtlasBakerFactory.Bake(font, options);
        if (!baked.TryGetValue(out IFontAtlas? atlas))
        {
            (font as IDisposable)?.Dispose();
            return null;
        }

        CachedFont entry = new CachedFont(font, atlas,
            (m_shaperFactory is not null) ? m_shaperFactory() : null);

        lock (m_lock)
        {
            // Another thread may have loaded the same font while this one was working. Theirs is
            // already handed out, so this one is the duplicate and it goes.
            if (m_cache.TryGetValue(lookupKey, out CachedFont? existing))
            {
                entry.Dispose(); // Releases its font, atlas and shaper too.
                existing.RefCount++;
                return existing;
            }

            m_cache[lookupKey] = entry;
            return entry;
        }
    }

    public CachedFont? GetFont(string path) => GetFont(path, m_defaultOptions.PixelHeight);

    /// Gives a reference back. The font stays cached, because whatever wanted it once will very
    /// likely want it again; ClearUnused is what actually frees.
    public void ReleaseFont(CachedFont? font)
    {
        if (font is null)
        {
            return;
        }

        lock (m_lock)
        {
            font.RefCount--;
        }
    }

    /// Disposes every cached font nothing holds a reference to.
    public void ClearUnused()
    {
        lock (m_lock)
        {
            List<FontCacheKey> toRemove = [];
            foreach (KeyValuePair<FontCacheKey, CachedFont> pair in m_cache)
            {
                if (pair.Value.RefCount <= 0)
                {
                    toRemove.Add(pair.Key);
                }
            }

            foreach (FontCacheKey key in toRemove)
            {
                if (m_cache.Remove(key, out CachedFont? removed))
                {
                    removed.Dispose();
                }
            }
        }
    }

    /// Disposes everything, references outstanding or not. Only for a teardown that knows nothing
    /// is still drawing.
    public void ClearAll()
    {
        lock (m_lock)
        {
            DisposeCache();
        }
    }

    public bool IsCached(string path, float pixelHeight)
    {
        FontCacheKey key = new FontCacheKey(path, pixelHeight);
        lock (m_lock)
        {
            return m_cache.ContainsKey(key);
        }
    }

    /// What the Beef's destructor did: a parsed font and a baked atlas hold native rasteriser
    /// memory and a texture, so the manager that owns them releases them when it goes.
    public void Dispose() => ClearAll();

    private void DisposeCache()
    {
        foreach (KeyValuePair<FontCacheKey, CachedFont> pair in m_cache)
        {
            pair.Value.Dispose();
        }

        m_cache.Clear();
    }
}
