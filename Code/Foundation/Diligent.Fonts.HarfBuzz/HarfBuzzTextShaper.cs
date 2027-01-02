namespace Diligent.Fonts.HarfBuzz;

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Core;
using Diligent.Fonts.TrueType;
using global::HarfBuzz;
using static global::HarfBuzz.HarfBuzzNative;

/// The HarfBuzz shaper.
///
/// Shapes UTF-32 codepoints, so HarfBuzz's clusters come back in characters, the unit
/// GlyphPosition clusters count, at the monotone-characters cluster level: a ligature is one
/// cluster over its characters, and a base and its marks share one. Positions arrive in font
/// units and scale to pixels by the font's Metrics.Scale; y offsets flip to y-down. A line's runs
/// come from the installed bidi resolver and are laid out in visual order. Wrapping measures each
/// paragraph in logical runs and breaks after spaces, so a ligature or a joined form never splits
/// across a break it would not have split at, and right-to-left text reorders by line.
public sealed unsafe class HarfBuzzTextShaper : ClusterTextShaper, IDisposable
{
    /// The features shaping turns on by default whose substitutions bring in glyphs: ligatures,
    /// contextual and positional forms, the Indic and Arabic ones.
    private static readonly string[] ClosureFeatures =
    [
        "ccmp", "locl", "rlig", "liga", "clig", "calt", "rclt", "isol", "init", "medi", "med2",
        "fina", "fin2", "fin3", "nukt", "akhn", "rphf", "rkrf", "pref", "blwf", "abvf", "half",
        "pstf", "vatu", "cjct", "pres", "abvs", "blws", "psts", "haln", "ljmo", "vjmo", "tjmo",
    ];

    /// For a font without its file, which HarfBuzz has nothing to read in.
    private readonly TrueTypeTextShaper m_fallback = new TrueTypeTextShaper();

    /// Its own font, and any a request falls back to.
    private readonly List<HbFontEntry> m_fonts = [];

    private bool m_disposed;

    public override Result<float, FontLoadResult> ShapeText(IFont font, ReadOnlySpan<char> text,
        List<GlyphPosition> outPositions)
        => ShapeText(font, text, 0, 0, outPositions);

    public override Result<float, FontLoadResult> ShapeText(IFont font, ReadOnlySpan<char> text,
        float startX, float startY, List<GlyphPosition> outPositions)
    {
        if (font is null)
        {
            // What the basic shaper answers for a null font, said here rather than forwarded,
            // since the seam's parameter is not nullable.
            return Result<float, FontLoadResult>.Fail(FontLoadResult.Unknown);
        }

        IFont[] fonts = [font];
        ShapeRequest request = new ShapeRequest(text, fonts)
        {
            StartX = startX,
            StartY = startY,
        };
        return Shape(request, outPositions);
    }

    /// Each paragraph (up to a line break, which draws nothing): its levels resolved, its
    /// characters measured in logical order, lines broken after the last space that fits (or
    /// before the character that overflows when a word alone is too wide), and each line laid out
    /// in visual order, so a ligature is never split and right-to-left text reorders by line.
    public override Result<float, FontLoadResult> ShapeTextWrapped(IFont font,
        ReadOnlySpan<char> text, float maxWidth, List<GlyphPosition> outPositions)
    {
        ArgumentNullException.ThrowIfNull(outPositions);

        if (font is null)
        {
            return Result<float, FontLoadResult>.Fail(FontLoadResult.Unknown);
        }

        if (FontFor(font).IsNull)
        {
            // No file for HarfBuzz to read: a hand built font table shapes with the basic one.
            return m_fallback.ShapeTextWrapped(font, text, maxWidth, outPositions);
        }

        outPositions.Clear();
        float lineHeight = font.Metrics.LineHeight;
        List<uint> codepoints = [];
        List<int> offsets = [];
        DecodeWithOffsets(text, codepoints, offsets);
        IFont[] fonts = [font];
        ShapeRequest request = new ShapeRequest(text, fonts);

        float y = 0;
        int start = 0;
        List<GlyphPosition> measured = [];
        List<float> widths = [];
        BidiLevels levels = new BidiLevels();
        while (start <= codepoints.Count)
        {
            int end = start;
            while ((end < codepoints.Count) && (codepoints[end] != '\n'))
            {
                end++;
            }

            if (end > start)
            {
                bool resolved = ResolveLevels(TextDirection.Auto, codepoints, start, end, levels);

                // Each character's share of the advance, shaped in logical runs of one level.
                widths.Clear();
                CollectionsMarshal.SetCount(widths, end - start);
                CollectionsMarshal.AsSpan(widths).Clear();

                int runStart = start;
                while (runStart < end)
                {
                    int runEnd = end;
                    RunDirection direction = RunDirection.Auto;
                    if (resolved)
                    {
                        byte level = levels.Levels[runStart - start];
                        runEnd = runStart + 1;
                        while ((runEnd < end) && (levels.Levels[runEnd - start] == level))
                        {
                            runEnd++;
                        }

                        direction = ((level & 1) != 0)
                            ? RunDirection.RightToLeft
                            : RunDirection.LeftToRight;
                    }

                    measured.Clear();
                    _ = ShapeRun(request, codepoints, offsets, runStart, runEnd, direction, 0, 0,
                        measured);
                    foreach (GlyphPosition glyph in measured)
                    {
                        if ((glyph.Cluster >= start) && (glyph.Cluster < end))
                        {
                            widths[glyph.Cluster - start] += glyph.Advance;
                        }
                    }

                    runStart = runEnd;
                }

                int lineStart = start;
                while (lineStart < end)
                {
                    float width = 0;
                    int lastSpace = end; // none yet
                    int lineEnd = lineStart;
                    for (; lineEnd < end; lineEnd++)
                    {
                        bool space = codepoints[lineEnd] == ' ';
                        if (((width + widths[lineEnd - start]) > maxWidth)
                            && (lineEnd > lineStart) && !space)
                        {
                            break;
                        }

                        if (space)
                        {
                            lastSpace = lineEnd;
                        }

                        width += widths[lineEnd - start];
                    }

                    int next = lineEnd;
                    if ((lineEnd < end) && (lastSpace < end) && (lastSpace >= lineStart))
                    {
                        next = lastSpace + 1;
                    }

                    _ = ShapeLine(request, codepoints, offsets, lineStart, next,
                        resolved ? levels : null, 0, y, outPositions, start);
                    lineStart = next;
                    if (lineStart < end)
                    {
                        y += lineHeight;
                    }
                }
            }

            if (end >= codepoints.Count)
            {
                break;
            }

            y += lineHeight; // the break starts the next paragraph on a line of its own
            start = end + 1;
        }

        return Result<float, FontLoadResult>.Ok(y + lineHeight);
    }

    /// The GSUB closure of the codepoints' glyphs under those features, less the glyphs the
    /// codepoints map to themselves.
    public override void CollectReachableGlyphs(IFont font, ReadOnlySpan<int> codepoints,
        List<int> outGlyphs)
    {
        ArgumentNullException.ThrowIfNull(outGlyphs);
        outGlyphs.Clear();

        hb_font_t hbFont = FontFor(font);
        if (hbFont.IsNull)
        {
            return;
        }

        hb_face_t face = hb_font_get_face(hbFont);

        hb_set_t nominal = hb_set_create();
        hb_set_t lookups = hb_set_create();
        hb_set_t glyphs = hb_set_create();
        try
        {
            foreach (int codepoint in codepoints)
            {
                uint glyph = 0;
                if ((codepoint > 0)
                    && (hb_font_get_nominal_glyph(hbFont, (uint)codepoint, &glyph) != 0))
                {
                    hb_set_add(nominal, glyph);
                }
            }

            // Ends in HB_TAG_NONE, which is what tells HarfBuzz the list is over.
            uint* features = stackalloc uint[ClosureFeatures.Length + 1];
            for (int i = 0; i < ClosureFeatures.Length; i++)
            {
                string name = ClosureFeatures[i];
                features[i] = HB_TAG(name[0], name[1], name[2], name[3]);
            }

            features[ClosureFeatures.Length] = HB_TAG_NONE;
            hb_ot_layout_collect_lookups(face, HB_OT_TAG_GSUB, null, null, features, lookups);

            hb_set_union(glyphs, nominal);
            hb_ot_layout_lookups_substitute_closure(face, lookups, glyphs);
            hb_set_subtract(glyphs, nominal);

            uint reached = HB_SET_VALUE_INVALID;
            while (hb_set_next(glyphs, &reached) != 0)
            {
                outGlyphs.Add((int)reached);
            }
        }
        finally
        {
            hb_set_destroy(glyphs);
            hb_set_destroy(lookups);
            hb_set_destroy(nominal);
        }
    }

    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;
        foreach (HbFontEntry cached in m_fonts)
        {
            hb_font_destroy(cached.Font);
        }

        m_fonts.Clear();
    }

    /// Characters [start, end) as runs by font, then by script; each shaped in the run's
    /// direction (or its script's), with the request's script and language. In a right-to-left
    /// run the pieces are laid right to left. A font without its file is shaped by the basic
    /// shaper.
    protected override Result<float, FontLoadResult> ShapeRun(ShapeRequest request,
        List<uint> codepoints, List<int> offsets, int start, int end, RunDirection direction,
        float x, float y, List<GlyphPosition> outPositions)
    {
        ArgumentNullException.ThrowIfNull(codepoints);
        ArgumentNullException.ThrowIfNull(offsets);
        ArgumentNullException.ThrowIfNull(outPositions);

        hb_language_t language = default;
        if (!request.Language.IsEmpty)
        {
            // HarfBuzz interns language tags from BYTES, so the span is encoded rather than
            // handed over: a C# char span is UTF-16 and a BCP 47 tag is ASCII.
            byte[] tag = Encoding.ASCII.GetBytes(request.Language.ToString());
            fixed (byte* text = tag)
            {
                language = hb_language_from_string(text, tag.Length);
            }
        }

        // The pieces, in logical order.
        List<uint> sub = [];
        List<int> subOffsets = [];
        for (int i = start; i < end; i++)
        {
            sub.Add(codepoints[i]);
            subOffsets.Add(offsets[i]);
        }

        subOffsets.Add(offsets[end]);

        List<FontRun> runs = [];
        ItemizeByFont(request.Fonts, sub, subOffsets, runs);

        List<Piece> pieces = [];
        foreach (FontRun fontRun in runs)
        {
            int at = start + fontRun.Start;
            int runEnd = start + fontRun.End;
            while (at < runEnd)
            {
                Piece piece = default;
                piece.Start = at;
                piece.Font = fontRun.Font;
                if (request.Script != 0)
                {
                    piece.End = runEnd;
                    piece.Script = hb_script_from_iso15924_tag(request.Script);
                }
                else
                {
                    piece.End = ScriptRunEnd(codepoints, at, runEnd, out uint script);
                    piece.Script = script;
                }

                pieces.Add(piece);
                at = piece.End;
            }
        }

        bool reversed = direction == RunDirection.RightToLeft;
        hb_direction_t hbDirection = direction switch
        {
            RunDirection.LeftToRight => hb_direction_t.HB_DIRECTION_LTR,
            RunDirection.RightToLeft => hb_direction_t.HB_DIRECTION_RTL,
            _ => hb_direction_t.HB_DIRECTION_INVALID,
        };

        float startX = x;
        List<GlyphPosition> fallback = [];
        List<uint> run = [];
        for (int k = 0; k < pieces.Count; k++)
        {
            Piece piece = pieces[reversed ? (pieces.Count - 1 - k) : k];
            IFont font = request.Fonts[piece.Font];
            if (font is null)
            {
                continue;
            }

            int first = outPositions.Count;
            hb_font_t hbFont = FontFor(font);
            if (hbFont.IsNull)
            {
                ReadOnlySpan<char> text = request.Text.Slice(offsets[piece.Start],
                    offsets[piece.End] - offsets[piece.Start]);
                Result<float, FontLoadResult> advance =
                    m_fallback.ShapeText(font, text, x, y, fallback);
                if (advance.IsOk)
                {
                    foreach (GlyphPosition glyph in fallback)
                    {
                        GlyphPosition moved = glyph;
                        moved.Cluster += piece.Start;
                        outPositions.Add(moved);
                    }

                    x += advance.Value;
                }
            }
            else
            {
                run.Clear();
                for (int i = piece.Start; i < piece.End; i++)
                {
                    run.Add(codepoints[i]);
                }

                x += ShapeCodepoints(font, hbFont, run, piece.Start, x, y, outPositions,
                    piece.Script, hbDirection, language);
            }

            Span<GlyphPosition> placed = CollectionsMarshal.AsSpan(outPositions);
            for (int i = first; i < placed.Length; i++)
            {
                placed[i].Font = piece.Font;
                if (reversed)
                {
                    placed[i].RightToLeft = true;
                }
            }
        }

        return Result<float, FontLoadResult>.Ok(x - startX);
    }

    /// The end of the script run starting at `start` (within [start, end)), and its script. A
    /// character of no particular script (common, inherited) belongs to the run it is in.
    private static int ScriptRunEnd(List<uint> codepoints, int start, int end, out uint outScript)
    {
        hb_unicode_funcs_t unicode = hb_unicode_funcs_get_default();
        outScript = HB_SCRIPT_INVALID;
        for (int i = start; i < end; i++)
        {
            uint script = hb_unicode_script(unicode, codepoints[i]);
            if ((script == HB_SCRIPT_COMMON) || (script == HB_SCRIPT_INHERITED)
                || (script == HB_SCRIPT_UNKNOWN))
            {
                continue;
            }

            if (outScript == HB_SCRIPT_INVALID)
            {
                outScript = script;
            }
            else if (script != outScript)
            {
                return i; // the new script starts a run; spaces before it stay behind
            }
        }

        return end;
    }

    /// Shapes `codepoints` (the characters from `clusterBase` on) and appends their glyphs at
    /// (startX, startY). Returns the advance. A script, direction or language left invalid is
    /// guessed from the characters.
    private static float ShapeCodepoints(IFont font, hb_font_t hbFont, List<uint> codepoints,
        int clusterBase, float startX, float startY, List<GlyphPosition> outPositions,
        uint script, hb_direction_t direction, hb_language_t language)
    {
        if (codepoints.Count == 0)
        {
            return 0;
        }

        hb_buffer_t buffer = hb_buffer_create();
        try
        {
            hb_buffer_set_cluster_level(buffer,
                hb_buffer_cluster_level_t.HB_BUFFER_CLUSTER_LEVEL_MONOTONE_CHARACTERS);
            fixed (uint* text = CollectionsMarshal.AsSpan(codepoints))
            {
                hb_buffer_add_utf32(buffer, text, codepoints.Count, 0, codepoints.Count);
            }

            if (script != HB_SCRIPT_INVALID)
            {
                hb_buffer_set_script(buffer, script);
            }

            if ((direction == hb_direction_t.HB_DIRECTION_INVALID)
                && (script != HB_SCRIPT_INVALID))
            {
                direction = hb_script_get_horizontal_direction(script);
            }

            if (direction != hb_direction_t.HB_DIRECTION_INVALID)
            {
                hb_buffer_set_direction(buffer, direction);
            }

            if (!language.IsNull)
            {
                hb_buffer_set_language(buffer, language);
            }

            hb_buffer_guess_segment_properties(buffer); // fills only what is still unset
            hb_shape(hbFont, buffer, null, 0);

            uint count = 0;
            hb_glyph_info_t* infos = hb_buffer_get_glyph_infos(buffer, &count);
            hb_glyph_position_t* positions = hb_buffer_get_glyph_positions(buffer, &count);

            // A cluster runs to the next cluster that starts after it, in characters.
            List<uint> starts = [];
            for (uint i = 0; i < count; i++)
            {
                starts.Add(infos[i].cluster);
            }

            starts.Sort();

            float scale = font.Metrics.Scale;
            float x = startX;
            for (uint i = 0; i < count; i++)
            {
                uint cluster = infos[i].cluster;
                uint clusterEnd = (uint)codepoints.Count;
                foreach (uint candidate in starts)
                {
                    if (candidate > cluster)
                    {
                        clusterEnd = candidate;
                        break;
                    }
                }

                GlyphPosition glyph = new GlyphPosition
                {
                    Cluster = clusterBase + (int)cluster,
                    ClusterLength = (int)(clusterEnd - cluster),
                    GlyphId = (int)infos[i].codepoint,
                    X = x,
                    Y = startY,
                    Advance = positions[i].x_advance * scale,
                    XOffset = positions[i].x_offset * scale,
                    YOffset = -positions[i].y_offset * scale, // y-up to y-down
                };
                glyph.GlyphInfo.Codepoint = (int)codepoints[(int)cluster];
                glyph.GlyphInfo.GlyphIndex = glyph.GlyphId;
                glyph.GlyphInfo.AdvanceWidth = glyph.Advance;
                outPositions.Add(glyph);
                x += glyph.Advance;
            }

            return x - startX;
        }
        finally
        {
            hb_buffer_destroy(buffer);
        }
    }

    /// The HarfBuzz font for `font`, made once per font file; null when the font has no file to
    /// read.
    ///
    /// The blob is DUPLICATE, not READONLY as the Beef made it. HarfBuzz holds a blob's pointer
    /// for the blob's whole life and reads through it on every shape, and an `IFont` hands its
    /// file over as a span whose storage this cannot see: the engine's own font keeps it in
    /// unmanaged memory, but a font with a `byte[]` behind it would be free to move and HarfBuzz
    /// would read where it used to be. One copy per distinct font file is the price of not
    /// depending on that.
    private hb_font_t FontFor(IFont font)
    {
        Span<byte> data = font.SourceData;
        if (data.IsEmpty)
        {
            return default;
        }

        fixed (byte* bytes = data)
        {
            // Keyed by the file's address and length, so a font and the scaled views over it
            // share one HarfBuzz font rather than one copy of the file each. The pointer is
            // only ever COMPARED, never read through: what HarfBuzz reads is its own copy.
            foreach (HbFontEntry cached in m_fonts)
            {
                if ((cached.Data == bytes) && (cached.Size == data.Length))
                {
                    return cached.Font;
                }
            }

            hb_blob_t blob = hb_blob_create(bytes, (uint)data.Length,
                hb_memory_mode_t.HB_MEMORY_MODE_DUPLICATE, null, null);
            hb_face_t face = hb_face_create(blob, 0);
            hb_blob_destroy(blob); // the face holds it

            // The scale is units per em, so positions come back in font units.
            hb_font_t made = hb_font_create(face);
            hb_face_destroy(face); // the font holds it

            m_fonts.Add(new HbFontEntry
            {
                Font = made,
                Data = bytes,
                Size = data.Length,
            });
            return made;
        }
    }

    /// A piece of a run: characters in one font and one script.
    private struct Piece
    {
        public int Start;
        public int End;
        public byte Font;
        public uint Script;
    }

    /// A HarfBuzz font for one font file this shaper has shaped with.
    ///
    /// Named HbFontEntry rather than the Beef's CachedFont, which would shadow
    /// `Diligent.Fonts.CachedFont` inside this file and read as the wrong thing entirely.
    private struct HbFontEntry
    {
        public hb_font_t Font;

        /// Which file it reads, compared and never dereferenced.
        public byte* Data;

        public int Size;
    }
}
