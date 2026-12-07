
namespace Diligent.Fonts.TrueType;

/// Brings the backend up and takes it back down.
///
/// The two slots are what make this pair honest. Initialize is IDEMPOTENT, so a host bringing the
/// backend up twice does not end up consulted twice; and Shutdown removes only THIS backend's
/// entries, so a process running several font backends does not lose the others when one of them
/// goes down.
public static class TrueTypeFonts
{
    private static TrueTypeFontParser? s_parser;
    private static TrueTypeFontAtlasBaker? s_baker;

    /// Whether the backend is currently registered.
    public static bool IsInitialized => s_parser is not null;

    /// Registers the parser and the baker, so a load of a .ttf routes here without anything
    /// naming this library.
    public static void Initialize()
    {
        if (s_parser is null)
        {
            s_parser = new TrueTypeFontParser();
            FontParserFactory.RegisterParser(s_parser);
        }

        if (s_baker is null)
        {
            s_baker = new TrueTypeFontAtlasBaker();
            FontAtlasBakerFactory.RegisterBaker(s_baker);
        }
    }

    /// Takes both back out, leaving anything else registered alone.
    ///
    /// The Beef used the unregister return to decide whether to free what it had handed over,
    /// since somebody may have emptied the registry wholesale and already deleted it. Nothing is
    /// freed here, so the return is not needed: dropping the reference is the whole of it.
    public static void Shutdown()
    {
        if (s_parser is not null)
        {
            FontParserFactory.UnregisterParser(s_parser);
            s_parser = null;
        }

        if (s_baker is not null)
        {
            FontAtlasBakerFactory.UnregisterBaker(s_baker);
            s_baker = null;
        }
    }
}
