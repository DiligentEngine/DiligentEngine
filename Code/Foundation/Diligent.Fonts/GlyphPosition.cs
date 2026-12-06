using Diligent.Core;

namespace Diligent.Fonts;

/// A glyph placed by layout.
///
/// A shaper maps a string's characters to glyphs N to M: several glyphs may share a cluster (a
/// base and its mark), one glyph may cover several characters (a ligature), and characters such as
/// a line break may have no glyph at all. Clusters count characters (codepoints) of the source
/// string, the unit text editing works in, not UTF-16 code units. Positions keep logical order.
[NoAlloc]
public struct GlyphPosition
{
    /// The first character of the cluster this glyph belongs to.
    public int Cluster;

    /// What the atlas draws: the font's glyph index (0: none).
    public int GlyphId;

    /// The pen position: the baseline origin, before the offsets.
    public float X;

    public float Y;

    public float Advance;

    public GlyphInfo GlyphInfo;

    /// The characters its cluster covers.
    public int ClusterLength;

    /// A shaper's placement deltas: drawn, never advanced.
    public float XOffset;

    public float YOffset;

    /// Which font of the shape request's list drew it (0: the first, or the only).
    public byte Font;

    /// In a right-to-left run: its cluster's start is on its right.
    public bool RightToLeft;

    /// A cluster of ONE character, which is what a one to one shaper produces and what every
    /// field initialiser in the Beef's version said. `default` runs no constructor in C#, so a
    /// glyph is always made with `new GlyphPosition()`; a zero ClusterLength would put ClusterEnd
    /// on the cluster's own first character and a caret would never advance past it.
    public GlyphPosition() => ClusterLength = 1;

    /// The character after this glyph's cluster.
    public readonly int ClusterEnd => Cluster + ClusterLength;
}
