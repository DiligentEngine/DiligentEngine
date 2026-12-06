using Diligent.Imaging;

namespace Diligent.Fonts;

/// A font service that has no fonts.
///
/// For headless runs and for tests of code that merely has to hold a service. Every lookup answers
/// null, which is the same answer a real service gives for a font it cannot load, so a caller that
/// handles this handles the real failure too.
public sealed class NullFontService : IFontService
{
    public string DefaultFontFamily => string.Empty;

    public CachedFont? GetFont(float pixelHeight) => null;

    public CachedFont? GetFont(string familyName, float pixelHeight) => null;

    public ImageData? GetAtlasTexture(CachedFont? font) => null;

    public ImageData? GetAtlasTexture(string familyName, float pixelHeight) => null;

    public void ReleaseFont(CachedFont? font)
    {
    }

    public bool HasFamily(string familyName) => false;
}
