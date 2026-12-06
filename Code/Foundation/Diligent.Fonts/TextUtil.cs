using System;
using System.Buffers;
using System.Text;

namespace Diligent.Fonts;

/// Walking text a codepoint at a time, and fitting text into a box.
///
/// The Beef's strings are UTF-8 and shaping needed the BYTE index alongside the codepoint, so it
/// wrote its own decoder. C# strings are UTF-16, the index is in chars, and `Rune` is the
/// framework's decoder for exactly this: a codepoint and how many code units it took. Hit testing
/// and caret placement still answer in CLUSTERS, which count codepoints, so nothing above this
/// changes unit.
///
/// The Beef wrote these as free functions in a namespace scope static block, so a consumer says
/// `using static Diligent.Fonts.TextUtil;` and the call sites read as the Beef's do.
public static class TextUtil
{
    /// Decodes the codepoint starting at `index`, advancing `index` past what it consumed.
    ///
    /// Malformed or unpaired input decodes to U+FFFD rather than throwing, and always consumes at
    /// least one code unit, so a caller looping to the end of the string always terminates. The
    /// caller guarantees `index &lt; text.Length`.
    ///
    /// The Beef's version also refused an overlong form, a surrogate half spelt in UTF-8 and a
    /// value past U+10FFFF, which is a class of problem a `string` cannot hold: what is left in
    /// UTF-16 is the unpaired surrogate, which this refuses the same way.
    public static uint DecodeCodepoint(ReadOnlySpan<char> text, ref int index)
    {
        OperationStatus status = Rune.DecodeFromUtf16(text[index..], out Rune rune,
            out int consumed);

        // Invalid or truncated input consumes one code unit and answers the replacement
        // character; an empty remainder consumes nothing, which would not terminate.
        index += (consumed > 0) ? consumed : 1;

        return (status == OperationStatus.Done) ? (uint)rune.Value : 0xFFFD;
    }

    /// The text if it fits, otherwise the longest prefix that fits WITH the ellipsis, plus the
    /// ellipsis.
    ///
    /// Each candidate prefix is measured whole rather than by summing per glyph advances, because
    /// kerning makes the sum wrong: the pair that spans the cut contributes an adjustment that a
    /// running total already counted.
    public static string TruncateToWidth(IFont font, ReadOnlySpan<char> text, float maxWidth,
        string ellipsis = "...")
    {
        float textWidth = font.MeasureString(text);

        // A pixel of slack. A control sized to exactly fit its own text can measure a fraction
        // short after layout rounding, and without this a snug button turns its label into an
        // ellipsis: "OK" becomes "...".
        if ((text.Length == 0) || (textWidth <= maxWidth + 1.0f))
        {
            return text.ToString();
        }

        float ellipsisWidth = font.MeasureString(ellipsis);

        // Text no wider than the ellipsis cannot be narrowed by becoming one, and usually gets
        // WIDER: a "+" or "x" button is the case that matters.
        if (textWidth <= ellipsisWidth)
        {
            return text.ToString();
        }

        float available = maxWidth - ellipsisWidth;

        int fitChars = 0;
        int i = 0;

        // A non positive `available` means the ellipsis alone does not fit, so nothing of the text
        // can be kept and the result is just the ellipsis.
        while ((available > 0.0f) && (i < text.Length))
        {
            int probe = i;
            DecodeCodepoint(text, ref probe); // Only the advanced index matters here.
            if (font.MeasureString(text[..probe]) > available)
            {
                break;
            }

            fitChars = probe;
            i = probe;
        }

        return string.Concat(text[..fitChars], ellipsis);
    }
}
