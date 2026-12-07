namespace Diligent.Fonts.Coverage.Baker;

/// The pair a bake produces, held together.
///
/// A font is useless without the atlas its regions index into, so the two are handed over as one
/// object. The Beef freed both from this object's destructor and Detach was how a caller moved
/// them into something with a longer life, a FontResource say, without this freeing them
/// underneath it. Neither holds unmanaged memory, so there is nothing to free here and Detach
/// stays only because it says which object owns them next.
public sealed class BakedFontData
{
    public BakedFontData(BakedFont font, BakedFontAtlas atlas)
    {
        Font = font;
        Atlas = atlas;
    }

    public BakedFont? Font { get; private set; }

    public BakedFontAtlas? Atlas { get; private set; }

    /// Hands both out and drops this object's claim on them.
    public void Detach(out BakedFont? font, out BakedFontAtlas? atlas)
    {
        font = Font;
        atlas = Atlas;
        Font = null;
        Atlas = null;
    }
}
