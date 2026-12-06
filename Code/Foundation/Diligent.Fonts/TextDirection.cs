namespace Diligent.Fonts;

/// The direction a run of text reads in. Auto: from its script (Arabic and Hebrew right to left,
/// the rest left to right).
public enum TextDirection : byte
{
    Auto,
    LeftToRight,
    RightToLeft,
}
