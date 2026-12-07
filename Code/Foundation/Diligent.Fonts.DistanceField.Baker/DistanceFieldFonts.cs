namespace Diligent.Fonts.DistanceField.Baker;

/// Registers the distance-field baker, and takes only it back out.
///
/// Only a BAKER, no parser: a distance field is produced from a TrueType font that the TrueType
/// backend parsed, so this rides alongside TrueTypeFonts rather than replacing it. Bring both up,
/// and a .ttf loaded with AtlasMode.DistanceField routes here while the same file loaded for
/// coverage still routes to the raster baker.
public static class DistanceFieldFonts
{
    /// Serialises Initialize and Shutdown against each other. The font asset builder calls
    /// Initialize per build and the cook runs builds on job workers, so the null check alone let
    /// two of them each construct a baker and register it twice.
    private static readonly object Gate = new object();

    private static DistanceFieldFontAtlasBaker? s_baker;

    public static bool IsInitialized => s_baker is not null;

    public static void Initialize()
    {
        lock (Gate)
        {
            if (s_baker is not null)
            {
                return;
            }

            s_baker = new DistanceFieldFontAtlasBaker();
            FontAtlasBakerFactory.RegisterBaker(s_baker);
        }
    }

    /// The Beef used the unregister return to guard a delete, since somebody may have emptied
    /// the registry wholesale and already freed what it handed over. Nothing is freed here, so
    /// dropping the slot is the whole of it.
    public static void Shutdown()
    {
        lock (Gate)
        {
            if (s_baker is null)
            {
                return;
            }

            FontAtlasBakerFactory.UnregisterBaker(s_baker);
            s_baker = null;
        }
    }
}
