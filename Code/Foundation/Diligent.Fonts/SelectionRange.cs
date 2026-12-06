using Diligent.Core;

namespace Diligent.Fonts;

/// A selected range of text, half open as [Start, End).
///
/// NORMALISED on construction, so Start is never past End. A selection dragged backwards carries
/// its direction in the caller's anchor and caret, not here: this type answers "what is
/// selected", which is the same either way round, and normalising once means every consumer is
/// spared the comparison.
[NoAlloc]
public struct SelectionRange
{
    public int Start;
    public int End;

    public SelectionRange(int start, int end)
    {
        Start = (start < end) ? start : end;
        End = (start < end) ? end : start;
    }

    public readonly bool IsEmpty => Start == End;

    public readonly int Length => End - Start;

    /// From a drag: where it started and where the caret is now, in either order.
    public static SelectionRange FromAnchorActive(int anchor, int active) =>
        new SelectionRange(anchor, active);

    /// Half open, so the character AT End is not selected. That is what makes an empty selection
    /// at a caret contain nothing.
    public readonly bool Contains(int index) => (index >= Start) && (index < End);
}
