using System;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.GUI;
using Xunit;
using static Diligent.GUI.CodeTests.CodeFixtures;

namespace Diligent.GUI.CodeTests;

/// Editing, with the sandbox's AngelScript, Luau and XML definitions: brackets and quotes closed as
/// typed and typed over, a selection surrounded, an empty pair or an indent's spaces deleted back;
/// Return indenting after what opens a block and a closing word outdenting; comments toggled by
/// line or by block; lines indented, moved, copied and deleted; the next occurrence added and all
/// of them; a caret added below; a column by Alt+drag; brackets matched past strings and comments;
/// the document's search; the find bar. The keys are VS Code's. An editor 400 by 240.
public class CodeEditingTests
{
    [Fact]
    public void BracketsAndQuotesCloseAsTypedTheCloseTypedOverNotInAStringNotAQuoteAfterAName()
    {
        using CodeBed bed = new CodeBed("angelscript", string.Empty);
        bed.Type("f(");
        bed.CheckText("f()");
        Assert.Equal(At(0, 2), bed.Caret);
        bed.Type("x)");

        // The close typed over the one put.
        bed.CheckText("f(x)");
        Assert.Equal(At(0, 4), bed.Caret);
        bed.Type(" = \"");
        bed.CheckText("f(x) = \"\"");
        bed.Type("a(b");

        // In a string: no pair.
        bed.CheckText("f(x) = \"a(b\"");
        bed.Editor.SetText("it");
        bed.Editor.SetCaret(At(0, 2));
        bed.Type("'");

        // A quote after a name.
        bed.CheckText("it'");

        // A selection and an open: surrounded.
        bed.Editor.SetText("value");
        CodeSelection[] word = [new CodeSelection(At(0, 0), At(0, 5))];
        bed.Editor.SetSelections(word);
        bed.Type("[");
        bed.CheckText("[value]");
    }

    [Fact]
    public void BackspaceTakesAnEmptyPairAndAnIndentsSpacesBackToTheStopBefore()
    {
        using CodeBed bed = new CodeBed("angelscript", string.Empty);
        bed.Type("(");
        bed.Key(KeyCode.Backspace);
        bed.CheckText(string.Empty);
        bed.Editor.SetText("      x");
        bed.Editor.SetCaret(At(0, 6));
        bed.Key(KeyCode.Backspace);
        bed.CheckText("    x");
        bed.Key(KeyCode.Backspace);
        bed.CheckText("x");
    }

    [Fact]
    public void ReturnIndentsAfterWhatOpensABlockTheCloseBelowAClosingWordOrMarkOutdentsItsLine()
    {
        using CodeBed bed = new CodeBed("angelscript", "void f()");
        bed.Editor.SetCaret(At(0, 8));
        bed.Type(" {");
        bed.CheckText("void f() {}");
        bed.Key(KeyCode.Return);
        bed.CheckText("void f() {\n    \n}");
        Assert.Equal(At(1, 4), bed.Caret);
        bed.Type("x;");
        bed.Key(KeyCode.Return);
        bed.CheckText("void f() {\n    x;\n    \n}");
        bed.Editor.SetText("if (a) {\n    b;\n    ");
        bed.Editor.SetCaret(At(2, 4));
        bed.Type("}");
        bed.CheckText("if (a) {\n    b;\n}");

        using CodeBed luau = new CodeBed("luau", "if x then");
        luau.Editor.SetCaret(At(0, 9));
        luau.Key(KeyCode.Return);
        luau.CheckText("if x then\n    ");
        luau.Type("y()");
        luau.Key(KeyCode.Return);
        luau.Type("end");
        luau.CheckText("if x then\n    y()\nend");
    }

    [Fact]
    public void CtrlSlashCommentsLinesAtTheirLeastIndentAndBackMarkupByABlock()
    {
        using CodeBed bed = new CodeBed("angelscript", "    a;\n        b;\n\n    c;");
        CodeSelection[] all = [new CodeSelection(At(0, 0), At(3, 6))];
        bed.Editor.SetSelections(all);
        bed.Key(KeyCode.Slash, Events.KeyModCtrl);
        bed.CheckText("    // a;\n    //     b;\n\n    // c;");
        bed.Key(KeyCode.Slash, Events.KeyModCtrl);
        bed.CheckText("    a;\n        b;\n\n    c;");

        using CodeBed markup = new CodeBed("xml", "  <Panel/>");
        markup.Editor.SetCaret(At(0, 3));
        markup.Key(KeyCode.Slash, Events.KeyModCtrl);
        markup.CheckText("  <!-- <Panel/> -->");
        markup.Key(KeyCode.Slash, Events.KeyModCtrl);
        markup.CheckText("  <Panel/>");
    }

    [Fact]
    public void TabAndShiftTabIndentASelectionsLinesAltUpAndDownMoveThemShiftAltDownCopiesCtrlShiftKDeletes()
    {
        using CodeBed bed = new CodeBed("angelscript", "a\nb\nc\nd");
        CodeSelection[] two = [new CodeSelection(At(1, 0), At(2, 1))];
        bed.Editor.SetSelections(two);
        bed.Key(KeyCode.Tab);
        bed.CheckText("a\n    b\n    c\nd");
        bed.Key(KeyCode.Tab, Events.KeyModShift);
        bed.CheckText("a\nb\nc\nd");
        bed.Key(KeyCode.Up, Events.KeyModAlt);
        bed.CheckText("b\nc\na\nd");
        Assert.Equal(new CodeRange(At(0, 0), At(1, 1)), bed.Editor.Primary.Range);
        bed.Key(KeyCode.Down, Events.KeyModAlt);
        bed.Key(KeyCode.Down, Events.KeyModAlt);
        bed.CheckText("a\nd\nb\nc");

        // Back: a b c d with b, c selected.
        bed.Key(KeyCode.Up, Events.KeyModAlt);
        bed.Editor.SetCaret(At(0, 0));
        bed.Key(KeyCode.Down, Events.KeyModShift | Events.KeyModAlt);
        bed.CheckText("a\na\nb\nc\nd");

        // With the copy.
        Assert.Equal(At(1, 0), bed.Caret);
        bed.Key(KeyCode.K, Events.KeyModCtrl | Events.KeyModShift);
        bed.CheckText("a\nb\nc\nd");
    }

    [Fact]
    public void CtrlDSelectsTheWordThenAddsTheNextMatchRoundToTheStartCtrlShiftLAllCtrlAltDownACaretBelow()
    {
        using CodeBed bed = new CodeBed("angelscript", "int x = x + 1;\nx++;");
        bed.Editor.SetCaret(At(0, 4));
        bed.Key(KeyCode.D, Events.KeyModCtrl);
        Assert.Equal(new CodeRange(At(0, 4), At(0, 5)), bed.Editor.Primary.Range);
        bed.Key(KeyCode.D, Events.KeyModCtrl);
        Assert.Equal(2, bed.Editor.Selections.Count);
        Assert.Equal(new CodeRange(At(0, 8), At(0, 9)), bed.Editor.Selections[1].Range);
        bed.Key(KeyCode.D, Events.KeyModCtrl);

        // None further.
        bed.Key(KeyCode.D, Events.KeyModCtrl);
        Assert.Equal(3, bed.Editor.Selections.Count);
        bed.Type("y");
        bed.CheckText("int y = y + 1;\ny++;");
        bed.Editor.SetCaret(At(1, 0));
        bed.Key(KeyCode.L, Events.KeyModCtrl | Events.KeyModShift);
        Assert.Equal(3, bed.Editor.Selections.Count);
        bed.Editor.SetCaret(At(0, 3));
        bed.Key(KeyCode.Down, Events.KeyModCtrl | Events.KeyModAlt);
        Assert.Equal(2, bed.Editor.Selections.Count);
        Assert.Equal(At(1, 3), bed.Editor.Selections[1].Head);
    }

    [Fact]
    public void AltDragAcrossLinesSelectsAColumn()
    {
        using CodeBed bed = new CodeBed("angelscript", "alpha\nbeta\ngamma\ndelta");
        Float2 from = bed.Over(At(0, 1));
        Float2 to = bed.Over(At(2, 3));
        _ = bed.D.InjectMouseMove(from, Events.KeyModAlt);
        _ = bed.D.InjectMouseDown(from, MouseButton.Left, Events.KeyModAlt);
        _ = bed.D.InjectMouseMove(to, Events.KeyModAlt);
        _ = bed.D.InjectMouseUp(to, MouseButton.Left, Events.KeyModAlt);
        Assert.Equal(3, bed.Editor.Selections.Count);
        Assert.Equal(new CodeRange(At(0, 1), At(0, 3)), bed.Editor.Selections[0].Range);
        Assert.Equal(new CodeRange(At(1, 1), At(1, 3)), bed.Editor.Selections[1].Range);
        Assert.Equal(new CodeRange(At(2, 1), At(2, 3)), bed.Editor.Selections[2].Range);
    }

    [Fact]
    public void ABracketsMatchAcrossLinesPastBracketsInStringsAndComments()
    {
        using CodeBed bed = new CodeBed(
            "angelscript", "void f() {\n    s = \"}\"; // }\n    if (a) { b(); }\n}");
        Assert.True(bed.Editor.FindMatchingBracket(
            At(0, 9), out CodeRange bracket, out CodeRange match));
        Assert.Equal(new CodeRange(At(0, 9), At(0, 10)), bracket);
        Assert.Equal(new CodeRange(At(3, 0), At(3, 1)), match);

        // The one before the caret.
        Assert.True(bed.Editor.FindMatchingBracket(At(3, 1), out bracket, out match));
        Assert.Equal(At(0, 9), match.Start);
        Assert.True(bed.Editor.FindMatchingBracket(At(2, 7), out bracket, out match));
        Assert.Equal(new CodeRange(At(2, 9), At(2, 10)), match);

        // The string's.
        Assert.False(bed.Editor.FindMatchingBracket(At(1, 6), out bracket, out match));
    }

    [Fact]
    public void SearchByCaseAndWholeWordAcrossLinesRoundToTheStart()
    {
        CodeDocument doc = new CodeDocument();
        doc.SetText("Value value\nvalues end\nx");
        Assert.True(doc.Find("value", At(0, 0), false, false, false, out CodeRange found));
        Assert.Equal(new CodeRange(At(0, 0), At(0, 5)), found);
        Assert.True(doc.Find("value", At(0, 0), true, false, false, out found));
        Assert.Equal(new CodeRange(At(0, 6), At(0, 11)), found);
        Assert.False(doc.Find("value", At(0, 7), true, true, false, out found));
        Assert.True(doc.Find("value", At(0, 7), true, false, false, out found));

        // In "values".
        Assert.Equal(At(1, 0), found.Start);
        Assert.True(doc.Find("end\nx", At(0, 0), true, false, false, out found));
        Assert.Equal(new CodeRange(At(1, 7), At(2, 1)), found);
        Assert.True(doc.Find("Value", At(1, 0), true, false, true, out found));

        // Round to the start.
        Assert.Equal(At(0, 0), found.Start);
        Assert.False(doc.Find("Value", At(1, 0), true, false, false, out found));
    }

    [Fact]
    public void CtrlFOpensTheBarWithTheSelectionsTextF3AndShiftF3GoRoundTheMatchesCounted()
    {
        using CodeBed bed = new CodeBed(
            "angelscript", "int count = 0;\ncount += 1; // Count\nreturn count;");
        CodeSelection[] word = [new CodeSelection(At(0, 4), At(0, 9))];
        bed.Editor.SetSelections(word);
        bed.Key(KeyCode.F, Events.KeyModCtrl);
        CodeFindBar bar = bed.Editor.FindBar;
        Assert.True(bar.Displayed);
        Assert.Equal("count", bar.Query);
        Assert.True(bar.QueryField.IsFocused);
        bed.Frame();

        // "Count" too, case folded.
        Assert.Equal(4, bed.Editor.Matches.Count);
        Assert.Equal(1, bed.Editor.CurrentMatch());
        Assert.Equal("1 of 4", bar.CountLabel.Text);
        bed.Key(KeyCode.F3);
        Assert.Equal(new CodeRange(At(1, 0), At(1, 5)), bed.Editor.Primary.Range);
        Assert.Equal("2 of 4", bar.CountLabel.Text);
        bed.Key(KeyCode.F3, Events.KeyModShift);

        // Round to the last.
        bed.Key(KeyCode.F3, Events.KeyModShift);
        Assert.Equal(new CodeRange(At(2, 7), At(2, 12)), bed.Editor.Primary.Range);

        // Matching case: "Count" goes; whole words.
        _ = bar.CaseToggle.HandleActivate();
        Assert.Equal(3, bed.Editor.Matches.Count);
        bar.QueryField.Text = "coun";
        Assert.Equal(3, bed.Editor.Matches.Count);
        _ = bar.WordToggle.HandleActivate();
        Assert.Empty(bed.Editor.Matches);
        Assert.Equal("No results", bar.CountLabel.Text);

        // Return in the field finds the next; Escape closes, the focus back in the editor.
        _ = bar.WordToggle.HandleActivate();
        bed.Key(KeyCode.Return);
        Assert.True(bed.Editor.CurrentMatch() > 0);
        bed.Key(KeyCode.Escape);
        Assert.False(bar.Displayed);
        Assert.True(bed.Editor.IsFocused);
    }

    [Fact]
    public void CtrlHReplacesThisMatchAndGoesOnAllReplacesEveryOneAsOneUndoStep()
    {
        using CodeBed bed = new CodeBed("angelscript", "a = old; b = old; c = old;");
        bed.Editor.SetCaret(At(0, 0));
        bed.Key(KeyCode.H, Events.KeyModCtrl);
        CodeFindBar bar = bed.Editor.FindBar;
        Assert.Equal(CodeFindBar.FindMode.Replace, bar.GetMode());
        bar.QueryField.Text = "old";
        bar.ReplacementField.Text = "new";

        // On no match yet: finds the first.
        bed.Editor.ReplaceCurrent();
        Assert.Equal(1, bed.Editor.CurrentMatch());
        bed.Editor.ReplaceCurrent();
        bed.CheckText("a = new; b = old; c = old;");

        // The next, now the first left.
        Assert.Equal(1, bed.Editor.CurrentMatch());
        int steps = bed.Editor.Document!.UndoCount;
        bed.Editor.ReplaceAll();
        bed.CheckText("a = new; b = new; c = new;");
        Assert.Equal(steps + 1, bed.Editor.Document.UndoCount);
        Assert.Equal("No results", bar.CountLabel.Text);
    }

    /// Replace All took the highlighted matches, a list that stops at a limit (100,000 by
    /// default), and left the rest as they were without a word. Here the limit is 10 and there are
    /// 20.
    [Fact]
    public void ReplaceAllReplacesEveryMatchPastThoseTheBarHighlights()
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < 20; i++)
        {
            _ = text.Append("x\n");
        }

        using CodeBed bed = new CodeBed("angelscript", text.ToString());
        bed.Editor.HighlightedMatchLimit = 10;
        bed.Key(KeyCode.H, Events.KeyModCtrl);
        CodeFindBar bar = bed.Editor.FindBar;
        bar.QueryField.Text = "x";
        bar.ReplacementField.Text = "y";
        bed.Editor.ReplaceAll();
        CodeDocument doc = bed.Editor.Document!;
        Assert.Equal("y", doc.LineText(0));
        Assert.Equal("y", doc.LineText(19));
    }

    [Fact]
    public void CtrlGGoesToALineOrALineAndColumnTheBarKeepsItsPlaceAsTheCodeScrolls()
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < 80; i++)
        {
            _ = text.Append(string.Create(CultureInfo.InvariantCulture, $"line {i}\n"));
        }

        using CodeBed bed = new CodeBed("angelscript", text.ToString());
        bed.Key(KeyCode.G, Events.KeyModCtrl);
        CodeFindBar bar = bed.Editor.FindBar;
        Assert.Equal(CodeFindBar.FindMode.GoToLine, bar.GetMode());
        Assert.Equal("1", bar.LineField.Text);
        bar.LineField.Model.SelectAll();
        _ = bed.D.InjectText("60:3");
        bed.Key(KeyCode.Return);
        Assert.Equal(At(59, 2), bed.Caret);
        Assert.False(bar.Displayed);
        Assert.True(bed.Editor.IsFocused);
        bed.Frame();
        Assert.True(bed.Editor.ScrollOffset.Y > 0.0f);

        // Open again, scrolled: still at the top of the editor's box.
        bed.Key(KeyCode.F, Events.KeyModCtrl);
        bed.Frame();
        Assert.True(Near(
            bar.ScreenBounds.Y,
            bed.Editor.ScreenBounds.Y + bed.Editor.ContentBounds.Y + 2.0f,
            0.01f));
    }

    [Fact]
    public void GoToLineReadsEveryDigitOfTheLineAndTheColumn()
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < 20; i++)
        {
            _ = text.Append("abcdefghijklmnopqrstuvwxyz\n");
        }

        using CodeBed bed = new CodeBed("angelscript", text.ToString());
        bed.Editor.GoToLine("12:15");
        Assert.Equal(At(11, 14), bed.Caret);
        bed.Editor.GoToLine("3");
        Assert.Equal(At(2, 0), bed.Caret);

        // No line 0: the caret stays.
        bed.Editor.GoToLine("0:4");
        Assert.Equal(At(2, 0), bed.Caret);
    }
}
