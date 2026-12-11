using System;
using System.Text;
using Diligent.Core;
using Diligent.GUI;
using Diligent.VG;
using Xunit;
using static Diligent.GUI.CodeTests.CodeFixtures;

namespace Diligent.GUI.CodeTests;

/// Folding and soft wrap, with the sandbox's definitions: ranges from brackets past strings, by
/// indentation where the language folds so, from regions, or the host's; a folded range's lines
/// hide, one row in the map the carets and the scroll share; folding moves carets out, and a caret
/// going in unfolds; folds go with their lines through edits and go when their bracket does; the
/// gutter's chevron and the placeholder; VS Code's keys. Wrapping, a long line's rows join the
/// same map, so Down, the pointer and folds go by them. Whitespace drawn by VS Code's choices.
public class CodeFoldingTests
{
    private const string Script =
        "void f()\n{\n    if (x)\n    {\n        y();\n    }\n    string s = \"{\";\n}\nint z;";

    [Fact]
    public void RangesFromBracketsACloseFirstOnItsLineLeftOutPastStrings()
    {
        using CodeBed bed = new CodeBed("angelscript", Script);
        Assert.Equal(2, bed.Editor.FoldRanges.Count);

        // The body, its close's line shown.
        Assert.True(HasRange(bed.Editor, 1, 6));
        Assert.True(HasRange(bed.Editor, 3, 4));
    }

    [Fact]
    public void ByIndentationWhereTheLanguageSaysTrailingBlankLinesLeftOutAndRegions()
    {
        using CodeBed bed = new CodeBed(
            "luau",
            "function f()\n  if x then\n    y()\n  end\n\nend\n--#region setup\n"
                + "local z = 1\n--#endregion");
        Assert.True(HasRange(bed.Editor, 0, 3));
        Assert.True(HasRange(bed.Editor, 1, 2));

        // Through its end's line.
        Assert.True(HasRange(bed.Editor, 6, 8));
        Assert.Equal(3, bed.Editor.FoldRanges.Count);
        using CodeBed hlsl = new CodeBed(
            "hlsl", "#pragma region lights\nfloat3 a;\n#pragma endregion");
        Assert.True(HasRange(hlsl.Editor, 0, 2));
    }

    [Fact]
    public void AFoldedRangesLinesHideTheRowsCloseUpUnderItDownStepsOverIt()
    {
        using CodeBed bed = new CodeBed("angelscript", Script);
        Assert.Equal(9u, bed.Editor.RowCount);
        Assert.True(bed.Editor.Fold(1));
        Assert.True(bed.Editor.IsFolded(1));

        // 2 to 6 hidden.
        Assert.Equal(4u, bed.Editor.RowCount);
        Assert.True(bed.Editor.IsLineHidden(2));
        Assert.True(bed.Editor.IsLineHidden(6));
        Assert.False(bed.Editor.IsLineHidden(7));
        float lh = bed.Editor.LineHeight;
        Assert.True(Near(
            bed.Editor.CaretRect(At(7, 0)).Y - bed.Editor.CaretRect(At(0, 0)).Y,
            lh * 2.0f));
        bed.Editor.SetCaret(At(1, 1));
        bed.Key(KeyCode.Down);
        Assert.Equal(7u, bed.Caret.Line);
        bed.Key(KeyCode.Up);
        Assert.Equal(1u, bed.Caret.Line);

        // The line under a point below the fold is the one after it.
        bed.Frame();
        Rect row = bed.Editor.CaretRect(At(7, 0));
        Assert.Equal(
            7u,
            bed.Editor.PositionAt(
                new Float2(bed.Editor.TextLeft + 1.0f, row.Y + (lh * 0.5f))).Line);
    }

    [Fact]
    public void CtrlShiftBracketFoldsTheInnermostRangeOpenAtTheCaretMovingItOutUnfoldsACaretGoingInUnfolds()
    {
        using CodeBed bed = new CodeBed("angelscript", Script);
        bed.Editor.SetCaret(At(4, 3));
        bed.Key(KeyCode.LeftBracket, Events.KeyModCtrl | Events.KeyModShift);
        Assert.True(bed.Editor.IsFolded(3));

        // The end of the line it folds onto.
        Assert.Equal(At(3, 5), bed.Caret);
        bed.Key(KeyCode.LeftBracket, Events.KeyModCtrl | Events.KeyModShift);

        // The next one out.
        Assert.True(bed.Editor.IsFolded(1));
        Assert.Equal(At(1, 1), bed.Caret);
        bed.Key(KeyCode.RightBracket, Events.KeyModCtrl | Events.KeyModShift);
        Assert.False(bed.Editor.IsFolded(1));

        // Only what held the caret.
        Assert.True(bed.Editor.IsFolded(3));

        // A match found, a line gone to.
        bed.Editor.SetCaret(At(4, 0));
        Assert.False(bed.Editor.IsFolded(3));
        Assert.Equal(At(4, 0), bed.Caret);
    }

    [Fact]
    public void FoldsGoWithTheirLinesThroughEditsAndGoWhenTheirBracketDoes()
    {
        using CodeBed bed = new CodeBed("angelscript", Script);
        Assert.True(bed.Editor.Fold(3));
        bed.Editor.SetCaret(At(0, 0));
        bed.Type("\n");
        Assert.True(bed.Editor.IsFolded(4));
        Assert.False(bed.Editor.IsFolded(3));

        // The open bracket deleted: no range, no fold.
        CodeSelection[] brace = [new CodeSelection(At(4, 4), At(4, 5))];
        bed.Editor.SetSelections(brace);
        bed.Key(KeyCode.Delete);
        Assert.False(bed.Editor.IsFolded(4));
        Assert.False(bed.Editor.IsLineHidden(5));
    }

    [Fact]
    public void TheGuttersChevronFoldsAndUnfoldsThePlaceholderUnfolds()
    {
        using CodeBed bed = new CodeBed("angelscript", Script);
        float lh = bed.Editor.LineHeight;

        // The fold column, before the text's gap.
        float chevron = bed.Editor.TextLeft - 15.0f;
        ClickAt(
            bed,
            new Float2(chevron, bed.Editor.CaretRect(At(1, 0)).Y + (lh * 0.5f)));
        Assert.True(bed.Editor.IsFolded(1));
        ClickAt(
            bed,
            new Float2(chevron, bed.Editor.CaretRect(At(1, 0)).Y + (lh * 0.5f)));
        Assert.False(bed.Editor.IsFolded(1));

        // No range there.
        ClickAt(
            bed,
            new Float2(chevron, bed.Editor.CaretRect(At(0, 0)).Y + (lh * 0.5f)));
        Assert.Equal(2, bed.Editor.FoldRanges.Count);
        Assert.True(bed.Editor.Fold(1));
        Rect end = bed.Editor.CaretRect(At(1, 1));

        // On the dots after the brace.
        ClickAt(bed, new Float2(end.X + 12.0f, end.Y + (lh * 0.5f)));
        Assert.False(bed.Editor.IsFolded(1));
    }

    [Fact]
    public void CtrlKCtrl0FoldsEverythingCtrlKCtrlJUnfoldsEverything()
    {
        using CodeBed bed = new CodeBed("angelscript", Script);
        bed.Editor.SetCaret(At(4, 0));
        bed.Key(KeyCode.K, Events.KeyModCtrl);
        bed.Key(KeyCode.Num0, Events.KeyModCtrl);
        Assert.True(bed.Editor.IsFolded(1));
        Assert.True(bed.Editor.IsFolded(3));

        // Out of them all.
        Assert.Equal(At(1, 1), bed.Caret);
        Assert.Equal(4u, bed.Editor.RowCount);
        bed.Key(KeyCode.K, Events.KeyModCtrl);
        bed.Key(KeyCode.J, Events.KeyModCtrl);
        Assert.False(bed.Editor.IsFolded(1));
        Assert.False(bed.Editor.IsFolded(3));
        Assert.Equal(9u, bed.Editor.RowCount);
    }

    [Fact]
    public void TheHostsRangesInPlaceOfTheLanguagesCarriedThroughEdits()
    {
        using CodeBed bed = new CodeBed("angelscript", Script);
        CodeFoldRange[] mine = [new CodeFoldRange(0, 2)];
        bed.Editor.SetFoldRanges(mine);
        Assert.Single(bed.Editor.FoldRanges);
        Assert.True(HasRange(bed.Editor, 0, 2));
        bed.Editor.SetCaret(At(0, 0));
        bed.Type("\n");
        Assert.True(HasRange(bed.Editor, 1, 3));
        bed.Editor.UseLanguageFolds();
        Assert.True(HasRange(bed.Editor, 2, 7));
    }

    [Fact]
    public void ALongLinesRowsAreRowsOfTheMapDownGoesByThemNothingScrollsAcross()
    {
        StringBuilder words = new StringBuilder();
        for (int i = 0; i < 30; i++)
        {
            _ = words.Append("abcd ");
        }

        _ = words.Append("\nend");
        using CodeBed bed = new CodeBed("angelscript", string.Empty);
        bed.Editor.SetText(words.ToString());
        bed.Frame();
        Assert.Equal(2u, bed.Editor.RowCount);
        bed.Key(KeyCode.Z, Events.KeyModAlt);
        Assert.True(bed.Editor.SoftWrap);
        bed.Frame();

        // The long line's.
        uint rows = bed.Editor.RowCount - 1;
        Assert.True(rows >= 3);
        float lh = bed.Editor.LineHeight;
        Rect top = bed.Editor.CaretRect(At(0, 0));
        Assert.True(Near(
            bed.Editor.CaretRect(At(1, 0)).Y - top.Y, lh * rows));

        // Down from near the start: the line's second row, as far across.
        bed.Editor.SetCaret(At(0, 2));
        bed.Key(KeyCode.Down);
        Assert.Equal(0u, bed.Caret.Line);
        Rect second = bed.Editor.CaretRect(bed.Caret);
        Assert.True(Near(second.Y - top.Y, lh));
        Assert.True(Near(second.X, bed.Editor.CaretRect(At(0, 2)).X, 0.03f));

        // The pointer on the second row finds the line's place there.
        CodePosition hit = bed.Editor.PositionAt(
            new Float2(bed.Editor.TextLeft + 1.0f, top.Y + (lh * 1.5f)));
        Assert.Equal(0u, hit.Line);
        Assert.True(hit.Column > 0);
        Assert.True(Near(bed.Editor.CaretRect(hit).Y - top.Y, lh));
        bed.Key(KeyCode.End);
        bed.Frame();

        // Never across.
        Assert.True(Near(bed.Editor.ScrollOffset.X, 0.0f));

        // Narrower: more rows.
        bed.Editor.EditLayoutStyle(s => s.Width = LayoutLength.Px(200.0f));
        bed.Frame();
        Assert.True(bed.Editor.RowCount - 1 > rows);
    }

    [Fact]
    public void AWordLongerThanARowBreaksAFoldHidesEveryRowOfWhatItHolds()
    {
        StringBuilder text = new StringBuilder("{\n");
        for (int i = 0; i < 100; i++)
        {
            _ = text.Append('x');
        }

        _ = text.Append("\n}");
        using CodeBed bed = new CodeBed("angelscript", string.Empty);
        bed.Editor.SetText(text.ToString());
        bed.Editor.SoftWrap = true;
        bed.Frame();

        // The hundred in two rows.
        Assert.Equal(4u, bed.Editor.RowCount);
        Assert.True(bed.Editor.Fold(0));
        Assert.Equal(2u, bed.Editor.RowCount);
        bed.Editor.SoftWrap = false;
        bed.Frame();
        Assert.Equal(2u, bed.Editor.RowCount);
        bed.Editor.UnfoldAll();
        Assert.Equal(3u, bed.Editor.RowCount);
    }

    [Fact]
    public void WhitespaceDrawnByTheChoiceAllALinesEndAllButASingleSpaceBetweenWordsTheSelections()
    {
        using CodeBed bed = new CodeBed("angelscript", "  a b  c\t\nx y  ");
        bool Shows(uint line, uint column) =>
            bed.Editor.ShowsWhitespaceAt(At(line, column));

        // None by default.
        Assert.False(Shows(0, 0));
        bed.Editor.ShowWhitespace = CodeWhitespace.All;
        Assert.True(Shows(0, 0));
        Assert.True(Shows(0, 3));

        // The tab.
        Assert.True(Shows(0, 8));

        // A letter.
        Assert.False(Shows(0, 2));
        bed.Editor.ShowWhitespace = CodeWhitespace.Trailing;
        Assert.True(Shows(1, 3));
        Assert.True(Shows(1, 4));
        Assert.False(Shows(1, 1));
        Assert.True(Shows(0, 8));
        Assert.False(Shows(0, 5));
        bed.Editor.ShowWhitespace = CodeWhitespace.Boundary;

        // The indent.
        Assert.True(Shows(0, 0));
        Assert.True(Shows(0, 1));

        // One between words.
        Assert.False(Shows(0, 3));

        // A run.
        Assert.True(Shows(0, 5));
        Assert.True(Shows(0, 6));
        Assert.True(Shows(0, 8));
        bed.Editor.ShowWhitespace = CodeWhitespace.Selection;
        CodeSelection[] some = [new CodeSelection(At(0, 0), At(0, 4))];
        bed.Editor.SetSelections(some);
        Assert.True(Shows(0, 1));
        Assert.True(Shows(0, 3));
        Assert.False(Shows(0, 5));
    }

    [Fact]
    public void ItDrawsWrappedFoldedWithItsWhitespaceASelectionAcrossRowsAndTheChevrons()
    {
        StringBuilder text = new StringBuilder("void f()\n{\n\tint a = 1;   \n");
        for (int i = 0; i < 40; i++)
        {
            _ = text.Append("word ");
        }

        _ = text.Append("\n}\n");
        using CodeBed bed = new CodeBed("angelscript", string.Empty);
        bed.Editor.SetText(text.ToString());
        bed.Editor.SoftWrap = true;
        bed.Editor.ShowWhitespace = CodeWhitespace.All;
        bed.Frame();
        CodeSelection[] across = [new CodeSelection(At(2, 2), At(3, 120))];
        bed.Editor.SetSelections(across);

        // The gutter: chevrons.
        _ = bed.D.InjectMouseMove(
            bed.Editor.ConvertToRootSpace(new Float2(2.0f, 20.0f)));
        bed.Frame();
        VGContext canvas = new VGContext();
        {
            DrawContext ctx = new DrawContext(canvas);
            bed.Root.Draw(ctx);
        }

        Assert.True(bed.Editor.Fold(1));
        bed.Editor.SetCaret(At(0, 4));
        bed.Frame();
        {
            DrawContext ctx = new DrawContext(canvas);
            bed.Root.Draw(ctx);
        }

        // The function's line, the brace's, the close's, the end.
        Assert.Equal(4u, bed.Editor.RowCount);
    }

    private static bool HasRange(CodeEditor editor, uint first, uint last)
    {
        foreach (CodeFoldRange r in editor.FoldRanges)
        {
            if ((r.First == first) && (r.Last == last))
            {
                return true;
            }
        }

        return false;
    }

    // A press and its release at `local` (the editor's space).
    private static void ClickAt(CodeBed bed, Float2 local) =>
        Click(bed.D, bed.Editor.ConvertToRootSpace(local));
}
