namespace Diligent.Fonts.Tests;

/// An atlas cache that records what it was asked and can be told to hit or to decline.
public sealed class CountingAtlasCache : IFontAtlasCache
{
    public int LoadAttempts { get; private set; }

    public int Stores { get; private set; }

    /// When set, TryLoad hands this back and the bake never happens. Ownership goes to the caller,
    /// so it is handed out at most once.
    public IFontAtlas? Preloaded { get; set; }

    public IFontAtlas? TryLoad(IFont font, FontLoadOptions options)
    {
        LoadAttempts++;
        IFontAtlas? result = Preloaded;
        Preloaded = null;
        return result;
    }

    public void Store(IFont font, FontLoadOptions options, IFontAtlas atlas) => Stores++;
}
