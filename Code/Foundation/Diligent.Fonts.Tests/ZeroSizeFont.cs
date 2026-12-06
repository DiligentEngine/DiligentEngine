namespace Diligent.Fonts.Tests;

/// A font that reports no pixel height, for the degenerate case a scaled view has to survive
/// rather than divide by.
public sealed class ZeroSizeFont : StubFont
{
    public override float PixelHeight => 0.0f;
}
