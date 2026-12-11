using System;
using System.Collections.Generic;
using System.Text;
using Diligent.GUI;
using Xunit;
using static Diligent.GUI.CodeTests.CodeFixtures;
using static Diligent.GUI.CodeTests.LanguageFixtures;

namespace Diligent.GUI.CodeTests;

/// What the scenario tests reach only on the way: the names of tokens, kinds and severities; how
/// an edit carries a position; an anchor set past the end; a whole text replaced; numbers' shapes;
/// a definition copied; the find bar's count; the editor's reflection and its element; outdenting
/// a tab, copying a line up, deleting the last line; a page through the completion list; the
/// sheet.
public class CodeUnitTests
{
    [Fact]
    public void ATokensNameReadsBackAsItAndAnUnknownNameIsText()
    {
        for (int i = 0; i < (int)CodeToken.Count; i++)
        {
            Assert.Equal(
                (CodeToken)i,
                Coding.CodeTokenNamed(Coding.CodeTokenName((CodeToken)i)));
        }

        Assert.Equal("preprocessor", Coding.CodeTokenName(CodeToken.Preprocessor));
        Assert.Equal("text", Coding.CodeTokenName(CodeToken.Count));
        Assert.Equal(CodeToken.Text, Coding.CodeTokenNamed("nope"));
    }

    [Fact]
    public void ACompletionKindHasItsNameAndItsMarkASeverityItsName()
    {
        Assert.Equal(
            "enum-member", Coding.CodeCompletionKindName(CodeCompletionKind.EnumMember));
        Assert.Equal("text", Coding.CodeCompletionKindName(CodeCompletionKind.Count));
        Assert.Equal("T", Coding.CodeCompletionKindMark(CodeCompletionKind.Type));
        Assert.Equal("d", Coding.CodeCompletionKindMark(CodeCompletionKind.Field));
        Assert.Equal("warning", Coding.CodeSeverityName(CodeSeverity.Warning));
        Assert.Equal("hint", Coding.CodeSeverityName(CodeSeverity.Hint));
    }

    [Fact]
    public void AnEditCarriesAPositionByItsBiasWhereTextIsPutAtIt()
    {
        CodeRange put = new CodeRange(At(0, 2), At(0, 2));

        // Stays before what was put.
        Assert.Equal(
            At(0, 2), CodeDocument.Moved(At(0, 2), CodeBias.Left, put, At(0, 5)));

        // Goes after it.
        Assert.Equal(
            At(0, 5), CodeDocument.Moved(At(0, 2), CodeBias.Right, put, At(0, 5)));

        // Carried along its line.
        Assert.Equal(
            At(0, 7), CodeDocument.Moved(At(0, 4), CodeBias.Left, put, At(0, 5)));

        // A line below, as it was.
        Assert.Equal(
            At(1, 3), CodeDocument.Moved(At(1, 3), CodeBias.Left, put, At(0, 5)));
        CodeRange replaced = new CodeRange(At(0, 1), At(0, 3));

        // Inside: to its start.
        Assert.Equal(
            At(0, 1), CodeDocument.Moved(At(0, 2), CodeBias.Left, replaced, At(0, 2)));

        // Inside: to the new end.
        Assert.Equal(
            At(0, 2), CodeDocument.Moved(At(0, 2), CodeBias.Right, replaced, At(0, 2)));
    }

    [Fact]
    public void AnAnchorSetPastTheEndClampsAndANewTextTakesUndoAndAnchorsToTheStart()
    {
        CodeDocument doc = new CodeDocument();
        doc.SetText("abc");
        CodeAnchorId id = doc.AddAnchor(At(0, 1));
        doc.SetAnchor(id, At(5, 0));
        Assert.Equal(At(0, 3), doc.GetAnchor(id));

        // No such anchor.
        Assert.Equal(At(0, 0), doc.GetAnchor(99));
        _ = doc.Insert(At(0, 0), "x");
        Assert.True(doc.CanUndo);
        doc.SetText("new text");
        Assert.False(doc.CanUndo);
        Assert.Equal(0, doc.UndoCount);
        Assert.Equal(At(0, 0), doc.GetAnchor(id));
    }

    [Fact]
    public void NumbersTakeAFractionAnExponentAndASuffixAnEmptyHexIsNone()
    {
        CodeLanguage lang = CLike();
        CodeLexState state = default;
        CheckRuns(
            lang,
            ".5 0x x 1e+5 2ull",
            ref state,
            "number:.5 text:0x text:x number:1e+5 number:2ull");
    }

    [Fact]
    public void ADefinitionCopiedTokenizesAsTheOriginalAfterItGoes()
    {
        CodeLanguage original = CLike();
        CodeLanguage copy = new CodeLanguage();
        copy.Set(original);

        // The copy holds nothing of it.
        original = null!;
        Assert.Equal("clike", copy.Id);
        Assert.Equal(5, copy.Contexts.Count);
        CodeLexState state = default;
        CheckRuns(
            copy,
            "int x; // c",
            ref state,
            "type:int text:x punctuation:; comment:// c");
    }

    [Fact]
    public void TheFindBarCountsNothingWithoutAQueryElseNoResultsOrWhichOfHowMany()
    {
        CodeFindBar bar = new CodeFindBar();
        bar.SetCount(1, 2);
        Assert.Equal(0, bar.CountLabel.Text.Length);
        bar.QueryField.Text = "a";
        bar.SetCount(0, 0);
        Assert.Equal("No results", bar.CountLabel.Text);
        bar.SetCount(2, 5);
        Assert.Equal("2 of 5", bar.CountLabel.Text);

        // Made closed.
        Assert.False(bar.Displayed);
    }

    [Fact]
    public void TheEditorReflectsItsSettingsAndTheCurrentLineAndIsAnElement()
    {
        GuiTypeInfo type = CodeEditor.StaticGuiType;
        GuiPropertyInfo? tabSize = type.FindCss("tab-size");
        Assert.NotNull(tabSize);
        Assert.True(tabSize.CanWrite);
        Assert.NotNull(type.FindCss("read-only"));
        Assert.NotNull(type.FindCss("soft-wrap"));
        GuiPropertyInfo? access = type.Find("accessValue");
        Assert.NotNull(access);
        Assert.Equal("value", access.Access);
        Assert.False(access.CanWrite);
        Coding.RegisterCodeElements();

        // Again: nothing.
        Coding.RegisterCodeElements();
        Assert.Equal(type, ElementTypes.Find("CodeEditor"));

        using CodeBed bed = new CodeBed(string.Empty, "one\ntwo");
        bed.Editor.SetCaret(At(1, 1));
        Assert.Equal("two", bed.Editor.AccessValue);
    }

    [Fact]
    public void OutdentingTakesATabAsAStopsWorthAndAnUnindentedLineKeepsIt()
    {
        using CodeBed bed = new CodeBed(string.Empty, "\t\tx");
        bed.Editor.SetCaret(At(0, 2));
        bed.Editor.IndentLines(true);
        bed.CheckText("\tx");
        bed.Editor.IndentLines(true);
        bed.CheckText("x");
        int steps = bed.Editor.Document!.UndoCount;
        bed.Editor.IndentLines(true);
        bed.CheckText("x");

        // Nothing to take: no step.
        Assert.Equal(steps, bed.Editor.Document.UndoCount);
    }

    [Fact]
    public void CopyingALineUpKeepsTheCaretOnTheFirstDeletingTheLastLineTakesItsLineFeed()
    {
        using CodeBed bed = new CodeBed(string.Empty, "a\nb");
        bed.Editor.SetCaret(At(0, 0));
        bed.Editor.DuplicateLines(true);
        bed.CheckText("a\na\nb");
        Assert.Equal(At(0, 0), bed.Caret);
        bed.Editor.SetText("a\nb");
        bed.Editor.SetCaret(At(1, 0));
        bed.Editor.DeleteLines();
        bed.CheckText("a");
        Assert.Equal(At(0, 1), bed.Caret);
    }

    [Fact]
    public void PageDownInTheListStopsAtTheLastPageUpAtTheFirst()
    {
        using CompletionBed bed = new CompletionBed();
        bed.Type("p");
        Assert.True(bed.Editor.IsCompleting);
        Assert.Equal(4, bed.List.ShownCount);

        // The case matched and shortest first.
        Assert.Equal("pow", bed.Selected);
        bed.Key(KeyCode.PageDown);

        // The last: its P not the pattern's case.
        Assert.Equal("Player", bed.Selected);
        bed.Key(KeyCode.PageUp);
        Assert.Equal("pow", bed.Selected);
    }

    [Fact]
    public void ALabelTooLongToWeighMatchesAsAPrefixCaseAside()
    {
        StringBuilder label = new StringBuilder("ABC");
        for (int i = 0; i < 127; i++)
        {
            _ = label.Append('x');
        }

        List<uint> at = [];
        Assert.Equal(3, Coding.CodeFuzzyMatch("abc", label.ToString(), at));
        Assert.Equal(3, at.Count);
        Assert.Equal(2u, at[2]);
        label[0] = 'X';
        Assert.True(Coding.CodeFuzzyMatch("abc", label.ToString()) < 0);
    }

    [Fact]
    public void TheSheetColoursTokensThroughTheThemesTokens()
    {
        string css = Coding.CodeSheetCSS();
        Assert.Contains(
            "codeeditor::keyword { color: var(--code-keyword); }",
            css,
            StringComparison.Ordinal);
        Assert.Contains(
            "@media (prefers-color-scheme: light)", css, StringComparison.Ordinal);
    }
}
