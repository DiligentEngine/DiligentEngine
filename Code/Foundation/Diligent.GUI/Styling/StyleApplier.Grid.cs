using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// A sheet's lengths, track lists, grid placements and aspect ratios as layout takes them.
//
// A PERCENTAGE IS HANDED TO LAYOUT UNRESOLVED, because only layout knows what it is a percentage
// OF. Everything else resolves here, and a calc() carries both: its pixels now, its percent part
// for layout to add. The Beef's comment on ToLayoutLength is the one to keep in mind, since it is
// not obvious: resolving a calc() at a percent base of ZERO is what drops its percent term out and
// leaves only the pixels.
//
// min-content AND max-content ARE READ AS auto for a track, since a track sized by its content is
// what auto already means here.
//
// AN AUTO REPEAT IS ONLY TAKEN WHERE THE CALLER ASKS FOR ONE, and only one per list. The Beef
// passed a pointer that was null when the caller took none; this port says the same thing with two
// overloads, so a caller that cannot place an auto repeat simply has no way to be handed one.
//
// AN AUTO REPEAT NEEDS FIXED SIZES. `repeat(auto-fill, 1fr)` is refused because the count comes
// from dividing the space by the unit's width, and a flexible or auto track has no width to divide
// by.
//
// GRID LINES AND SPANS CLAMP, and this is a safety rule rather than a CSS one: each line is a
// track the layout allocates, and a style sheet is untrusted input, so `grid-column: 999999999`
// must not ask layout for a billion tracks.

internal static partial class StyleApplierDetail
{
    /// Grid lines and spans clamp here. See the file comment.
    public const int MaxGridLine = 1000;

    /// A sheet's length as layout takes it. See the file comment.
    public static LayoutLength ToLayoutLength(LengthValue l, LengthContext lengths)
    {
        if (l.Unit == LengthUnit.Percent)
        {
            return LayoutLength.Percent(l.Value);
        }

        // A calc()'s percent term drops out at base 0.
        float px = CSSValues.ResolveLengthValue(l, lengths, 0.0f);
        return (l.PercentPart != 0.0f)
            ? LayoutLength.Calc(px, l.PercentPart)
            : LayoutLength.Px(px);
    }

    /// One track size: a length or percentage, auto, min-content, max-content, or a number of fr.
    public static LayoutLength? TrackLength(ReadOnlySpan<char> t, LengthContext lengths)
    {
        if (t.Equals("auto", StringComparison.Ordinal))
        {
            return new LayoutLength();
        }

        if (t.Equals("min-content", StringComparison.Ordinal)
            || t.Equals("max-content", StringComparison.Ordinal))
        {
            // Sized by content, as auto is.
            return new LayoutLength();
        }

        LengthValue? l = CSSValues.ParseLengthValue(t);
        return l.HasValue ? ToLayoutLength(l.Value, lengths) : null;
    }

    public static float? Fraction(ReadOnlySpan<char> t)
    {
        if ((t.Length < 3) || !t[^2..].Equals("fr", StringComparison.Ordinal))
        {
            return null;
        }

        return CSSValues.ParseLength(t[..^2]);
    }

    public static GridTrack? ParseTrack(ReadOnlySpan<char> t, LengthContext lengths)
    {
        float? fr = Fraction(t);
        if (fr.HasValue)
        {
            return GridTrack.Flex(fr.Value);
        }

        if ((t.Length > 8) && t[..7].Equals("minmax(", StringComparison.Ordinal)
            && (t[^1] == ')'))
        {
            ReadOnlySpan<char> inner = t[7..^1];
            List<Range> args = [];
            ParseUtil.SplitTopLevel(inner, ',', args);
            if (args.Count != 2)
            {
                return null;
            }

            LayoutLength? lo = TrackLength(ParseUtil.Trim(inner[args[0]]), lengths);
            if (!lo.HasValue)
            {
                return null;
            }

            ReadOnlySpan<char> second = ParseUtil.Trim(inner[args[1]]);
            float? hiFr = Fraction(second);
            if (hiFr.HasValue)
            {
                return new GridTrack(lo.Value, new LayoutLength(), hiFr.Value);
            }

            LayoutLength? hi = TrackLength(second, lengths);
            if (!hi.HasValue)
            {
                return null;
            }

            return new GridTrack(lo.Value, hi.Value, 0.0f);
        }

        LayoutLength? one = TrackLength(t, lengths);
        return one.HasValue ? new GridTrack(one.Value, one.Value, 0.0f) : null;
    }

    /// aspect-ratio: `auto`, meaning none, a number, or a width over a height. Nothing for a
    /// ratio that is not positive.
    public static float? ParseAspectRatio(ReadOnlySpan<char> value)
    {
        ReadOnlySpan<char> text = ParseUtil.Trim(value);
        if (text.Equals("auto", StringComparison.Ordinal))
        {
            return 0.0f;
        }

        List<Range> parts = [];
        ParseUtil.SplitTopLevel(text, '/', parts);
        if ((parts.Count == 0) || (parts.Count > 2))
        {
            return null;
        }

        float? w = CSSValues.ParseLength(ParseUtil.Trim(text[parts[0]]));
        float? h = (parts.Count == 2)
            ? CSSValues.ParseLength(ParseUtil.Trim(text[parts[1]]))
            : 1.0f;
        if (!w.HasValue || !h.HasValue || (w.Value <= 0.0f) || (h.Value <= 0.0f))
        {
            return null;
        }

        return w.Value / h.Value;
    }

    /// A track list with no auto repeat taken: `repeat(auto-fill, ...)` is refused. See the file
    /// comment on the two overloads.
    public static bool ParseGridTracks(ReadOnlySpan<char> text, LengthContext lengths,
        List<GridTrack> outTracks) =>
        ParseGridTracks(text, lengths, outTracks, false, out _);

    /// A track list, one `repeat(auto-fill, ...)` of fixed or minmax sizes allowed, where it
    /// sits reported in `autoRepeat`.
    public static bool ParseGridTracks(ReadOnlySpan<char> text, LengthContext lengths,
        List<GridTrack> outTracks, out GridAutoRepeat autoRepeat) =>
        ParseGridTracks(text, lengths, outTracks, true, out autoRepeat);

    /// grid-column and grid-row: `2`, `1 / 3`, `span 2`, `2 / span 3`, `auto`.
    public static GridPlacement? ParseGridPlacement(ReadOnlySpan<char> text)
    {
        ReadOnlySpan<char> all = ParseUtil.Trim(text);
        List<Range> sides = [];
        ParseUtil.SplitTopLevel(all, '/', sides);
        if ((sides.Count == 0) || (sides.Count > 2))
        {
            return null;
        }

        GridPlacement placement = new GridPlacement();

        int? firstSpan = SpanOf(all[sides[0]]);
        if (firstSpan.HasValue)
        {
            placement.Span = firstSpan.Value;
        }
        else
        {
            int? line = LineOf(all[sides[0]]);
            if (!line.HasValue)
            {
                return null;
            }

            placement.Start = line.Value;
        }

        if (sides.Count == 2)
        {
            int? span = SpanOf(all[sides[1]]);
            if (span.HasValue)
            {
                placement.Span = span.Value;
            }
            else
            {
                int? end = LineOf(all[sides[1]]);
                if (!end.HasValue || (placement.Start <= 0)
                    || (end.Value <= placement.Start))
                {
                    return null;
                }

                placement.Span = end.Value - placement.Start;
            }
        }

        return placement;
    }

    public static float PixelsOf(StyleValue? v, LengthContext lengths, float percentBase,
        float fallback) =>
        ((v != null) && (v.Kind == StyleValueKind.Length))
            ? CSSValues.ResolveLengthValue(v.Length, lengths, percentBase)
            : fallback;

    private static bool ParseGridTracks(ReadOnlySpan<char> text, LengthContext lengths,
        List<GridTrack> outTracks, bool takeAutoRepeat, out GridAutoRepeat autoRepeat)
    {
        ArgumentNullException.ThrowIfNull(outTracks);

        autoRepeat = new GridAutoRepeat();
        if (ParseUtil.Trim(text).Equals("none", StringComparison.Ordinal))
        {
            return true;
        }

        ReadOnlySpan<char> all = ParseUtil.Trim(text);
        List<Range> parts = [];
        ParseUtil.SplitTopLevel(all, ' ', parts);

        foreach (Range r in parts)
        {
            ReadOnlySpan<char> part = all[r];
            if ((part.Length > 8) && part[..7].Equals("repeat(", StringComparison.Ordinal)
                && (part[^1] == ')'))
            {
                if (!ParseRepeat(part[7..^1], lengths, outTracks, takeAutoRepeat,
                    ref autoRepeat))
                {
                    return false;
                }

                continue;
            }

            GridTrack? track = ParseTrack(part, lengths);
            if (!track.HasValue)
            {
                return false;
            }

            outTracks.Add(track.Value);
        }

        return true;
    }

    private static bool ParseRepeat(ReadOnlySpan<char> inner, LengthContext lengths,
        List<GridTrack> outTracks, bool takeAutoRepeat, ref GridAutoRepeat autoRepeat)
    {
        List<Range> args = [];
        ParseUtil.SplitTopLevel(inner, ',', args);
        if (args.Count != 2)
        {
            return false;
        }

        ReadOnlySpan<char> countText = ParseUtil.Trim(inner[args[0]]);
        bool fill = countText.Equals("auto-fill", StringComparison.Ordinal);
        if (fill && (!takeAutoRepeat || (autoRepeat.At >= 0)))
        {
            // One auto repeat, and only where the caller takes one.
            return false;
        }

        float? count = fill ? 1.0f : CSSValues.ParseLength(countText);
        if (!count.HasValue || (count.Value < 1.0f))
        {
            return false;
        }

        if (fill)
        {
            autoRepeat.At = outTracks.Count;
        }

        ReadOnlySpan<char> sizesText = ParseUtil.Trim(inner[args[1]]);
        List<GridTrack> unit = [];
        List<Range> sizes = [];
        ParseUtil.SplitTopLevel(sizesText, ' ', sizes);
        foreach (Range s in sizes)
        {
            GridTrack? track = ParseTrack(sizesText[s], lengths);
            if (!track.HasValue)
            {
                return false;
            }

            if (fill && (track.Value.Min.Kind != LayoutLengthKind.Px))
            {
                // An auto repeat counts with fixed sizes. See the file comment.
                return false;
            }

            unit.Add(track.Value);
        }

        if (fill)
        {
            autoRepeat.Size = unit.Count;
        }

        for (int n = 0; n < (int)count.Value; n++)
        {
            outTracks.AddRange(unit);
        }

        return true;
    }

    private static int? SpanOf(ReadOnlySpan<char> side)
    {
        ReadOnlySpan<char> t = ParseUtil.Trim(side);
        if ((t.Length > 5) && t[..5].Equals("span ", StringComparison.Ordinal))
        {
            float? n = CSSValues.ParseLength(ParseUtil.Trim(t[5..]));
            if (n.HasValue && (n.Value >= 1.0f))
            {
                return (int)Diligent.Core.Math.Min(n.Value, MaxGridLine);
            }
        }

        return null;
    }

    private static int? LineOf(ReadOnlySpan<char> side)
    {
        ReadOnlySpan<char> t = ParseUtil.Trim(side);
        if (t.Equals("auto", StringComparison.Ordinal))
        {
            return 0;
        }

        float? n = CSSValues.ParseLength(t);
        if (n.HasValue && (n.Value >= 1.0f))
        {
            return (int)Diligent.Core.Math.Min(n.Value, MaxGridLine);
        }

        return null;
    }

    /// Where a track list's auto-fill repeat sits: its first track and how many it
    /// repeats. At -1 means none.
    public partial struct GridAutoRepeat
    {
        public GridAutoRepeat()
        {
        }

        public int At { get; set; } = -1;

        public int Size { get; set; }
    }
}
