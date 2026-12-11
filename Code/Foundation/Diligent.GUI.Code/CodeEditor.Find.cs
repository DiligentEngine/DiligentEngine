using System;
using System.Collections.Generic;
using System.Globalization;

namespace Diligent.GUI;

// The code editor's find bar, its matches, the gutter's markers and the host's diagnostics.
public partial class CodeEditor
{
    public CodeFindBar FindBar => m_findBar;

    /// The most matches the find bar highlights and counts (100,000 by default: what is worth
    /// drawing). Replace All is not bound by it.
    public int HighlightedMatchLimit
    {
        get => m_highlightedMatchLimit;
        set => m_highlightedMatchLimit = System.Math.Max(value, 1);
    }

    /// The matches of the bar's text now, in order.
    public IReadOnlyList<CodeRange> Matches
    {
        get
        {
            RefreshMatches();
            return m_matches;
        }
    }

    /// The context menu, once a right click has made it.
    public Menu? ContextMenu => m_contextMenu;

    /// On hover: the diagnostics under the pointer, else its own tooltip.
    public override string TooltipText =>
        (m_hoverTip.Length != 0) ? m_hoverTip : base.TooltipText;

    /// Shows the bar to find (or replace), holding the primary selection's text when it is on one
    /// line.
    public void OpenFind(bool replace)
    {
        CodeRange r = Primary.Range;
        string text = (!r.IsEmpty && (r.Start.Line == r.End.Line))
            ? m_doc.TextIn(r)
            : string.Empty;
        m_findBar.Show(
            replace ? CodeFindBar.FindMode.Replace : CodeFindBar.FindMode.Find, text);
        RequestLayout();
    }

    public void OpenGoToLine()
    {
        m_findBar.Show(
            CodeFindBar.FindMode.GoToLine,
            string.Create(CultureInfo.InvariantCulture, $"{Primary.Head.Line + 1}"));
        RequestLayout();
    }

    /// Selects the next match of the bar's text after the primary selection (the previous before
    /// it), round the document; false when there is none.
    public bool FindNext(bool backwards)
    {
        RefreshMatches();
        if (m_matches.Count == 0)
        {
            UpdateCount();
            return false;
        }

        CodeRange from = Primary.Range;
        int pick;
        if (!backwards)
        {
            // Round to the first when none follows.
            pick = 0;
            for (int i = 0; i < m_matches.Count; i++)
            {
                if ((from.End <= m_matches[i].Start) && (m_matches[i] != from))
                {
                    pick = i;
                    break;
                }
            }
        }
        else
        {
            // Round to the last when none comes before.
            pick = m_matches.Count - 1;
            for (int i = m_matches.Count - 1; i >= 0; i--)
            {
                if ((m_matches[i].End <= from.Start) && (m_matches[i] != from))
                {
                    pick = i;
                    break;
                }
            }
        }

        SetOnly(new CodeSelection(m_matches[pick].Start, m_matches[pick].End));
        UpdateCount();
        return true;
    }

    /// Replaces the match the primary selection is on and finds the next; finds one first if it is
    /// on none.
    public void ReplaceCurrent()
    {
        if (m_readOnly || (CurrentMatch() == 0))
        {
            _ = FindNext(false);
            return;
        }

        List<Planned> edits = [new Planned(Primary.Range, m_findBar.Replacement)];
        ApplyPlanned(edits);
        _ = FindNext(false);
    }

    /// Replaces every match, one undo step.
    public void ReplaceAll()
    {
        RefreshMatches();
        if (m_readOnly || (m_matches.Count == 0))
        {
            return;
        }

        List<Planned> edits = [];

        // Every match in the document, found here: the highlighted list stops at a limit (what is
        // worth drawing), and Replace All taken from it left the rest unreplaced without a word.
        string query = m_matchesQuery;
        CodePosition from = new CodePosition(0, 0);
        while (m_doc.Find(
            query,
            from,
            m_findBar.MatchCase,
            m_findBar.WholeWord,
            false,
            out CodeRange found))
        {
            edits.Add(new Planned(found, m_findBar.Replacement));

            // No wrap, and a match is never empty: this ends at the last one.
            from = found.End;
            if (found.End == m_doc.End())
            {
                break;
            }
        }

        ApplyPlanned(edits);
        UpdateCount();
    }

    /// Puts the caret at `line` or `line:column` (from 1), and closes the bar.
    public void GoToLine(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // `line` or `line:column`, from 1.
        uint line = 0;
        uint column = 0;
        int at = 0;
        while ((at < text.Length) && (text[at] >= '0') && (text[at] <= '9'))
        {
            line = (line * 10u) + (uint)(text[at] - '0');
            at++;
        }

        if ((at < text.Length) && (text[at] == ':'))
        {
            at++;
            for (; (at < text.Length) && (text[at] >= '0') && (text[at] <= '9'); at++)
            {
                column = (column * 10u) + (uint)(text[at] - '0');
            }
        }

        if (line == 0)
        {
            return;
        }

        m_findBar.Close();
        SetCaret(new CodePosition(line - 1, (column > 0) ? (column - 1) : 0u));
        RequestFocus();
    }

    /// Which match the primary selection is on (from 1; 0: none).
    public int CurrentMatch()
    {
        RefreshMatches();
        for (int i = 0; i < m_matches.Count; i++)
        {
            if (m_matches[i] == Primary.Range)
            {
                return i + 1;
            }
        }

        return 0;
    }

    // === The gutter's markers, diagnostics ===

    /// Marks `line` as `kind` ("breakpoint", "execution", "bookmark", or a host's own, drawn by
    /// the `marker` part); the mark stays with its line through edits. An id for RemoveMarker.
    public uint AddMarker(uint line, string kind)
    {
        m_markers.Add(new Marker
        {
            Id = ++m_lastMarker,
            Anchor = m_doc.AddAnchor(new CodePosition(line, 0), CodeBias.Right),
            Kind = kind,
        });

        Invalidate();
        return m_lastMarker;
    }

    public void RemoveMarker(uint id)
    {
        for (int i = 0; i < m_markers.Count; i++)
        {
            if (m_markers[i].Id == id)
            {
                m_doc.RemoveAnchor(m_markers[i].Anchor);
                m_markers.RemoveAt(i);
                Invalidate();
                return;
            }
        }
    }

    /// Takes away every mark of `kind` (empty: every mark).
    public void ClearMarkers(ReadOnlySpan<char> kind = default)
    {
        for (int i = m_markers.Count - 1; i >= 0; i--)
        {
            if ((kind.Length == 0) || kind.Equals(m_markers[i].Kind, StringComparison.Ordinal))
            {
                m_doc.RemoveAnchor(m_markers[i].Anchor);
                m_markers.RemoveAt(i);
            }
        }

        Invalidate();
    }

    /// The line a mark is on now.
    public uint MarkerLine(uint id)
    {
        foreach (Marker marker in m_markers)
        {
            if (marker.Id == id)
            {
                return m_doc.GetAnchor(marker.Anchor).Line;
            }
        }

        return uint.MaxValue;
    }

    public bool HasMarker(uint line, ReadOnlySpan<char> kind)
    {
        foreach (Marker marker in m_markers)
        {
            if (kind.Equals(marker.Kind, StringComparison.Ordinal)
                && (m_doc.GetAnchor(marker.Anchor).Line == line))
            {
                return true;
            }
        }

        return false;
    }

    /// Told a click in the gutter's marker column, with its line (a host toggles a breakpoint
    /// there).
    public void SetOnGutterClick(System.Action<uint>? callback) => m_onGutterClick = callback;

    /// Adds the host's items to the context menu, after the editor's own, each time it opens:
    /// `line` is the 0-based line the right click landed on.
    public void SetOnContextMenu(System.Action<Menu, uint>? callback) =>
        m_onContextMenu = callback;

    /// Sets the diagnostics (a host's whole set, each time it has one); they keep their places
    /// through edits until the next set. The caller keeps `diagnostics`.
    public void SetDiagnostics(ReadOnlySpan<CodeDiagnostic> diagnostics)
    {
        ClearDiagnosticAnchors();
        foreach (CodeDiagnostic d in diagnostics)
        {
            CodeRange r = CodeRange.Ordered(
                m_doc.Clamp(d.Range.Start), m_doc.Clamp(d.Range.End));
            m_diagnostics.Add(new Diagnostic
            {
                Start = m_doc.AddAnchor(r.Start, CodeBias.Left),
                End = m_doc.AddAnchor(r.End, CodeBias.Right),
                Severity = d.Severity,
                Message = d.Message,
            });
        }

        Invalidate();
    }

    /// The diagnostics where they are now, each new, added to `outDiagnostics`.
    public void GetDiagnostics(List<CodeDiagnostic> outDiagnostics)
    {
        ArgumentNullException.ThrowIfNull(outDiagnostics);

        foreach (Diagnostic d in m_diagnostics)
        {
            outDiagnostics.Add(new CodeDiagnostic(
                new CodeRange(m_doc.GetAnchor(d.Start), m_doc.GetAnchor(d.End)),
                d.Severity,
                d.Message));
        }
    }

    /// The worst severity on `line`; false when it has none.
    public bool WorstOn(uint line, out CodeSeverity outSeverity)
    {
        outSeverity = CodeSeverity.Hint;
        bool any = false;
        foreach (Diagnostic d in m_diagnostics)
        {
            CodePosition start = m_doc.GetAnchor(d.Start);
            CodePosition end = m_doc.GetAnchor(d.End);
            if ((start.Line <= line) && (line <= end.Line)
                && (!any || (d.Severity > outSeverity)))
            {
                outSeverity = d.Severity;
                any = true;
            }
        }

        return any;
    }

    /// The messages of the diagnostics over `at` (an empty one's word counting), a line each.
    public string DiagnosticsAt(CodePosition at)
    {
        System.Text.StringBuilder outText = new System.Text.StringBuilder();
        foreach (Diagnostic d in m_diagnostics)
        {
            CodeRange r = MarkedRange(d);
            if ((r.Start <= at) && (at <= r.End))
            {
                if (outText.Length != 0)
                {
                    _ = outText.Append('\n');
                }

                _ = outText.Append(d.Message);
            }
        }

        return outText.ToString();
    }

    private void FindChanged()
    {
        m_matchesVersion = ulong.MaxValue;
        UpdateCount();
        Invalidate();
    }

    private void UpdateCount()
    {
        RefreshMatches();
        m_findBar.SetCount(CurrentMatch(), m_matches.Count);
    }

    // The matches, found again when the text, the bar's text or its toggles changed.
    private void RefreshMatches()
    {
        string query = m_findBar.Query;
        ulong key = (m_doc.Version * 4)
            + (m_findBar.MatchCase ? 1UL : 0UL) + (m_findBar.WholeWord ? 2UL : 0UL);
        if ((m_matchesVersion == key)
            && string.Equals(m_matchesQuery, query, StringComparison.Ordinal))
        {
            return;
        }

        m_matchesVersion = key;
        m_matchesQuery = query;
        m_matches.Clear();
        if (query.Length == 0)
        {
            return;
        }

        CodePosition from = new CodePosition(0, 0);
        while ((m_matches.Count < m_highlightedMatchLimit)
            && m_doc.Find(
                query,
                from,
                m_findBar.MatchCase,
                m_findBar.WholeWord,
                false,
                out CodeRange found))
        {
            m_matches.Add(found);
            from = found.End;
            if (found.End == m_doc.End())
            {
                break;
            }
        }
    }

    private void ClearDiagnosticAnchors()
    {
        foreach (Diagnostic d in m_diagnostics)
        {
            m_doc.RemoveAnchor(d.Start);
            m_doc.RemoveAnchor(d.End);
        }

        m_diagnostics.Clear();
    }

    // A diagnostic's run as marked: an empty one marks the word at it (or a character).
    private CodeRange MarkedRange(Diagnostic d)
    {
        CodeRange r = new CodeRange(m_doc.GetAnchor(d.Start), m_doc.GetAnchor(d.End));
        if (r.IsEmpty)
        {
            string text = m_doc.LineText(r.Start.Line);
            TextRange word = TextSegmentation.WordRangeAt(text, (int)r.Start.Column);
            r = (word.End > word.Start)
                ? new CodeRange(
                    new CodePosition(r.Start.Line, (uint)word.Start),
                    new CodePosition(r.Start.Line, (uint)word.End))
                : new CodeRange(r.Start, m_doc.NextCharacter(r.Start));
        }

        return r;
    }
}
