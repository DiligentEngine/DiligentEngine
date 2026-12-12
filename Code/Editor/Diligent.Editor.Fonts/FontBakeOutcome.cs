using Diligent.Imaging;

namespace Diligent.Editor.Fonts;

/// What a preview bake produced: the atlas as displayable RGBA8, or null when the source was
/// missing, unparseable, or the atlas too small.
public sealed class FontBakeOutcome
{
    public OwnedImageData? Image;
    public int Glyphs;
    public float Size;
    public ulong Generation;
}
