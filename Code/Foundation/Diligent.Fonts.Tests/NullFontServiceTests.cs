using Xunit;

namespace Diligent.Fonts.Tests;

/// The service that has no fonts.
public class NullFontServiceTests
{
    /// Every answer is null, which is exactly what a real service returns for a font it cannot
    /// load: code that survives this survives the real failure.
    [Fact]
    public void EveryLookupAnswersNothing()
    {
        NullFontService service = new NullFontService();

        Assert.Null(service.GetFont(16.0f));
        Assert.Null(service.GetFont("Roboto", 16.0f));
        Assert.Null(service.GetAtlasTexture((CachedFont?)null));
        Assert.Null(service.GetAtlasTexture("Roboto", 16.0f));

        service.ReleaseFont(null); // Must not throw.

        Assert.Equal(string.Empty, service.DefaultFontFamily);
        Assert.False(service.HasFamily("Roboto"));
    }
}
