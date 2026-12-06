using System;

namespace Diligent.Fonts;

/// A loaded font with its atlas, and optionally a shaper: everything needed to draw text, owned as
/// one unit.
///
/// One unit because the three are useless apart. An atlas belongs to the font it was baked from,
/// at the size it was baked at, and freeing either separately leaves the other pointing at a bake
/// that no longer matches.
public sealed class CachedFont : IDisposable
{
    public CachedFont(IFont font, IFontAtlas atlas, ITextShaper? shaper = null)
    {
        Font = font;
        Atlas = atlas;
        Shaper = shaper;
    }

    public IFont Font { get; }

    public IFontAtlas Atlas { get; }

    /// Optional: a font can be measured and drawn without one.
    public ITextShaper? Shaper { get; }

    /// Starts at one, for the caller that caused the load.
    public int RefCount { get; internal set; } = 1;

    public bool IsDisposed { get; private set; }

    /// What the Beef's destructor did, at a time somebody chooses rather than whenever a collection
    /// happens: a parsed font and a baked atlas hold native rasteriser memory and a texture, and
    /// those are released when the cache lets the entry go.
    ///
    /// Shaper first, then atlas, then font: the reverse of how they were built, since a shaper may
    /// hold the font and an atlas was baked from it.
    public void Dispose()
    {
        if (IsDisposed)
        {
            return;
        }

        IsDisposed = true;
        (Shaper as IDisposable)?.Dispose();
        (Atlas as IDisposable)?.Dispose();
        (Font as IDisposable)?.Dispose();
    }
}
