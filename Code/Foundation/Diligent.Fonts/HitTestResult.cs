using Diligent.Core;

namespace Diligent.Fonts;

/// Where a point landed in laid out text: the cluster it hit (its first character) and which
/// half, so the caret goes before the cluster or after it (ClusterEnd).
[NoAlloc]
public struct HitTestResult
{
    /// The first character of the cluster the point is on.
    public int CharacterIndex;

    /// Whether it landed on the TRAILING half of that character.
    public bool IsTrailingHit;

    /// Whether the point was within the text at all, as opposed to clamped to it.
    public bool IsInside;

    public int LineIndex;

    /// The character after the hit cluster.
    public int ClusterEnd;

    /// A cluster of one, as the Beef's field initialisers said. See
    /// <see cref="GlyphPosition.GlyphPosition"/> for why that is stated in a constructor here.
    public HitTestResult() => ClusterEnd = 1;

    public HitTestResult(int characterIndex, bool trailing, bool inside, int lineIndex = 0)
    {
        CharacterIndex = characterIndex;
        IsTrailingHit = trailing;
        IsInside = inside;
        LineIndex = lineIndex;
        ClusterEnd = characterIndex + 1;
    }

    /// Where a caret goes for this hit: after the whole cluster when the click was on its trailing
    /// half, before it otherwise. Clicking the right half of a letter puts the caret past it,
    /// which is what makes click-to-place feel right; on a ligature it goes past every character
    /// the glyph covers.
    public readonly int InsertionIndex => IsTrailingHit ? ClusterEnd : CharacterIndex;

    /// A hit on `glyph`'s cluster.
    public static HitTestResult OnCluster(GlyphPosition glyph, bool trailing, bool inside,
        int lineIndex = 0)
    {
        HitTestResult result = new HitTestResult(glyph.Cluster, trailing, inside, lineIndex)
        {
            ClusterEnd = glyph.ClusterEnd,
        };

        return result;
    }
}
