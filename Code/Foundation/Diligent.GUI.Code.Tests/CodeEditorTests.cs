using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.GUI;
using Xunit;
using static Diligent.GUI.CodeTests.CodeFixtures;

namespace Diligent.GUI.CodeTests;

/// The view: typing at every caret, one undo step that puts them back; the keymap's moves (smart
/// Home, a goal across for Up and Down), selections and deletes at each caret; Return keeping the
/// indent, Tab to a stop, tabs shown to their stops and hit by their places; the clipboard (several
/// copied, as many pasted; a line with no selection); the mouse (a click, Shift, a double and a
/// triple click, Alt adding a caret, a drag); scrolling to the caret; Escape leaving one caret;
/// markup. A mock font: 6px a code unit, 12px a line; an editor 400 by 120 (ten lines of 12).
public class CodeEditorTests
{
    [Fact]
    public void TypingAtEveryCaretIsOneUndoStepThatPutsThemBack()
    {
        using CodeBed bed = new CodeBed(
            string.Empty, "int a;\nint b;", 120.0f, true);
        bed.Editor.SetCaret(At(0, 0));
        bed.Editor.AddCaret(At(1, 0));
        Assert.Equal(2, bed.Editor.Selections.Count);
        bed.Editor.Type("/");
        bed.Editor.Type("/");
        bed.CheckText("//int a;\n//int b;");
        Assert.Equal(At(0, 2), bed.Editor.Selections[0].Head);
        Assert.Equal(At(1, 2), bed.Editor.Selections[1].Head);

        // Typing merged.
        Assert.Equal(1, bed.Editor.Document!.UndoCount);
        Assert.True(bed.Run(TextEditCommand.Undo));
        bed.CheckText("int a;\nint b;");
        Assert.Equal(2, bed.Editor.Selections.Count);
        Assert.Equal(At(1, 0), bed.Editor.Selections[1].Head);
        Assert.True(bed.Run(TextEditCommand.Redo));
        bed.CheckText("//int a;\n//int b;");

        // Typing over a selection replaces it; several carets on one line keep their places.
        CodeSelection[] two =
        [
            new CodeSelection(At(0, 2), At(0, 5)),
            new CodeSelection(At(0, 6), At(0, 6)),
        ];

        bed.Editor.SetSelections(two);
        bed.Editor.Type("X");
        Assert.Equal("//X Xa;", bed.Editor.Document.LineText(0));
        Assert.Equal(At(0, 5), bed.Editor.Selections[1].Head);
    }

    [Fact]
    public void TheKeymapsMovesAtEachCaretSmartHomeWordsAGoalAcrossForUpAndDown()
    {
        using CodeBed bed = new CodeBed(
            string.Empty, "    long line here\nab\nanother long line", 120.0f, true);
        bed.Editor.SetCaret(At(0, 10));
        _ = bed.Run(TextEditCommand.MoveLineStart);

        // Past the indent.
        Assert.Equal(At(0, 4), bed.Caret);
        _ = bed.Run(TextEditCommand.MoveLineStart);

        // Then the line's start.
        Assert.Equal(At(0, 0), bed.Caret);
        _ = bed.Run(TextEditCommand.MoveLineEnd);
        Assert.Equal(At(0, 18), bed.Caret);
        _ = bed.Run(TextEditCommand.MoveWordLeft);
        Assert.Equal(At(0, 14), bed.Caret);
        _ = bed.Run(TextEditCommand.MoveRight);
        Assert.Equal(At(0, 15), bed.Caret);

        // Down through a short line keeps the column it set out from.
        bed.Editor.SetCaret(At(0, 12));
        _ = bed.Run(TextEditCommand.MoveDown);
        Assert.Equal(At(1, 2), bed.Caret);
        _ = bed.Run(TextEditCommand.MoveDown);
        Assert.Equal(At(2, 12), bed.Caret);

        // Past the last line: its end.
        _ = bed.Run(TextEditCommand.MoveDown);
        Assert.Equal(At(2, 17), bed.Caret);

        // Selecting extends; a move without collapses to the side it goes.
        bed.Editor.SetCaret(At(1, 0));
        _ = bed.Run(TextEditCommand.SelectRight);
        _ = bed.Run(TextEditCommand.SelectRight);
        Assert.Equal(new CodeRange(At(1, 0), At(1, 2)), bed.Editor.Primary.Range);
        _ = bed.Run(TextEditCommand.MoveLeft);
        Assert.Equal(At(1, 0), bed.Caret);
        _ = bed.Run(TextEditCommand.SelectAll);
        Assert.Equal(new CodeRange(At(0, 0), At(2, 17)), bed.Editor.Primary.Range);
        _ = bed.Run(TextEditCommand.MoveDocumentStart);
        Assert.Equal(At(0, 0), bed.Caret);
    }

    [Fact]
    public void DeletesAtEachCaretCaretsThatMeetBecomingOne()
    {
        using CodeBed bed = new CodeBed(string.Empty, "abc\ndef", 120.0f, true);
        bed.Editor.SetCaret(At(0, 2));
        bed.Editor.AddCaret(At(1, 2));
        _ = bed.Run(TextEditCommand.DeleteBackward);
        bed.CheckText("ac\ndf");
        _ = bed.Run(TextEditCommand.DeleteBackward);
        bed.CheckText("c\nf");

        // The second caret joins the lines.
        _ = bed.Run(TextEditCommand.DeleteBackward);
        bed.CheckText("cf");
        Assert.Equal(2, bed.Editor.Selections.Count);
        bed.Editor.SetText("one two");
        bed.Editor.SetCaret(At(0, 7));
        _ = bed.Run(TextEditCommand.DeleteWordBackward);
        bed.CheckText("one ");

        // Two carets on one place are one.
        bed.Editor.SetCaret(At(0, 1));
        bed.Editor.AddCaret(At(0, 1));
        Assert.Single(bed.Editor.Selections);
    }

    [Fact]
    public void ReturnKeepsTheIndentTabToTheNextStopTabsShownAtTheirStopsAndHitThere()
    {
        using CodeBed bed = new CodeBed(string.Empty, "    if (x)", 120.0f, true);
        bed.Editor.SetCaret(At(0, 10));
        _ = bed.Run(TextEditCommand.InsertNewline);
        bed.CheckText("    if (x)\n    ");
        Assert.Equal(At(1, 4), bed.Caret);
        bed.Editor.SetText("ab");
        bed.Editor.SetCaret(At(0, 2));
        _ = bed.D.InjectKeyDown((uint)KeyCode.Tab);

        // To column 4.
        bed.CheckText("ab  ");

        bed.Editor.SetText("\tx\ta");
        bed.Frame();
        float left = bed.Editor.TextLeft;

        // After the tab: column 4.
        Assert.True(Near(bed.Editor.CaretRect(At(0, 1)).X, left + (4.0f * 6.0f)));

        // x then a tab to 8.
        Assert.True(Near(bed.Editor.CaretRect(At(0, 3)).X, left + (8.0f * 6.0f)));

        // A point inside a tab's spaces goes to its nearer side.
        float y = bed.Editor.CaretRect(At(0, 0)).Y + 6.0f;
        Assert.Equal(At(0, 0), bed.Editor.PositionAt(new Float2(left + 6.0f, y)));
        Assert.Equal(At(0, 1), bed.Editor.PositionAt(new Float2(left + 20.0f, y)));
    }

    [Fact]
    public void TheClipboardSeveralCopiedAsManyPastedWithNoSelectionTheCaretsLine()
    {
        using CodeBed bed = new CodeBed(
            string.Empty, "alpha\nbeta\ngamma", 120.0f, true);
        CodeSelection[] words =
        [
            new CodeSelection(At(0, 0), At(0, 5)),
            new CodeSelection(At(1, 0), At(1, 4)),
        ];

        bed.Editor.SetSelections(words);
        _ = bed.Run(TextEditCommand.Copy);
        Assert.Equal("alpha\nbeta", bed.Clipboard.Text);

        // Two carets, two lines: one each.
        bed.Editor.SetCaret(At(2, 0));
        bed.Editor.AddCaret(At(2, 5));
        _ = bed.Run(TextEditCommand.Paste);
        Assert.Equal("alphagammabeta", bed.Editor.Document!.LineText(2));

        // One caret: the whole text there.
        bed.Editor.SetCaret(At(0, 0));
        _ = bed.Run(TextEditCommand.Paste);
        Assert.Equal("alpha", bed.Editor.Document.LineText(0));
        Assert.Equal("betaalpha", bed.Editor.Document.LineText(1));

        // No selection: copy and cut the caret's line.
        bed.Editor.SetText("one\ntwo\nthree");
        bed.Editor.SetCaret(At(1, 1));
        _ = bed.Run(TextEditCommand.Cut);
        Assert.Equal("two\n", bed.Clipboard.Text);
        bed.CheckText("one\nthree");
    }

    [Fact]
    public void TheMouseAClickShiftADoubleAndATripleClickAltAddingACaretADrag()
    {
        using CodeBed bed = new CodeBed(
            string.Empty, "int value = 42;\nreturn value;", 120.0f, true);
        bed.Click(bed.Over(At(0, 6)));
        Assert.Equal(At(0, 6), bed.Caret);
        Assert.True(bed.Editor.IsFocused);
        bed.Pause();
        bed.Click(bed.Over(At(1, 3)), Events.KeyModShift);
        Assert.Equal(new CodeRange(At(0, 6), At(1, 3)), bed.Editor.Primary.Range);
        bed.Pause();
        bed.Click(bed.Over(At(0, 6)));

        // The second of a double.
        bed.Click(bed.Over(At(0, 6)));
        Assert.Equal(new CodeRange(At(0, 4), At(0, 9)), bed.Editor.Primary.Range);

        // The third.
        bed.Click(bed.Over(At(0, 6)));
        Assert.Equal(new CodeRange(At(0, 0), At(1, 0)), bed.Editor.Primary.Range);
        bed.Pause();
        bed.Click(bed.Over(At(0, 2)));
        bed.Pause();
        bed.Click(bed.Over(At(1, 2)), Events.KeyModAlt);
        Assert.Equal(2, bed.Editor.Selections.Count);
        Assert.Equal(At(1, 2), bed.Editor.Primary.Head);

        // Escape leaves the primary caret alone.
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        Assert.Single(bed.Editor.Selections);
        Assert.Equal(At(1, 2), bed.Caret);

        // A drag selects from the press to the pointer.
        bed.Pause();
        Float2 from = bed.Over(At(0, 1));
        Float2 to = bed.Over(At(0, 8));
        _ = bed.D.InjectMouseMove(from);
        _ = bed.D.InjectMouseDown(from, MouseButton.Left);
        _ = bed.D.InjectMouseMove(to);
        _ = bed.D.InjectMouseUp(to, MouseButton.Left);
        Assert.Equal(new CodeRange(At(0, 1), At(0, 8)), bed.Editor.Primary.Range);
    }

    [Fact]
    public void ItScrollsToTheCaretDrawingTheLinesInView()
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < 100; i++)
        {
            _ = text.Append(string.Create(CultureInfo.InvariantCulture, $"line {i}\n"));
        }

        using CodeBed bed = new CodeBed(string.Empty, text.ToString(), 120.0f, true);
        bed.Editor.VisibleLines(out uint first, out uint last);
        Assert.Equal(0u, first);
        Assert.True(last <= 10);
        _ = bed.Run(TextEditCommand.MoveDocumentEnd);
        bed.Frame();
        Assert.Equal(At(100, 0), bed.Caret);
        bed.Editor.VisibleLines(out first, out last);
        Assert.Equal(100u, last);
        Assert.True(first >= 90);
        Rect caret = bed.Editor.CaretRect(bed.Caret);
        Assert.True(caret.Y + caret.Height <= bed.Editor.ContentBounds.Bottom + 0.5f);
        Assert.True(bed.Editor.ScrollOffset.Y > 0.0f);

        // Typing there lays it out again: it stays where it was scrolled.
        float scrolled = bed.Editor.ScrollOffset.Y;
        bed.Editor.Type("x");
        bed.Frame();
        Assert.True(Near(bed.Editor.ScrollOffset.Y, scrolled));
    }

    [Fact]
    public void ItsKeysComeThroughTheKeymapTypedTextGoesInReadOnlyNothingChanges()
    {
        using CodeBed bed = new CodeBed(string.Empty, "abc", 120.0f, true);
        bed.Editor.SetCaret(At(0, 0));
        _ = bed.D.InjectKeyDown((uint)KeyCode.End);
        Assert.Equal(At(0, 3), bed.Caret);
        _ = bed.D.InjectText("d");
        bed.CheckText("abcd");
        _ = bed.D.InjectKeyDown((uint)KeyCode.Backspace);
        bed.CheckText("abc");
        bed.Editor.IsReadOnly = true;
        _ = bed.D.InjectText("x");
        _ = bed.D.InjectKeyDown((uint)KeyCode.Backspace);
        bed.CheckText("abc");
    }

    /// A caret another caret's edit swallowed ends where that edit left it: from 5 a word deleted
    /// backward takes "abcde", carrying the caret at 3 to 0, where its own delete has nothing to
    /// take; it kept its place from before the edit, a caret at 3 in "fgh".
    [Fact]
    public void ACaretAnotherCaretsEditSwallowedEndsWhereThatEditLeftIt()
    {
        using CodeBed bed = new CodeBed(string.Empty, "abcdefgh", 120.0f, true);
        CodeSelection[] two =
        [
            new CodeSelection(At(0, 3), At(0, 3)),
            new CodeSelection(At(0, 5), At(0, 5)),
        ];

        bed.Editor.SetSelections(two);
        Assert.True(bed.Run(TextEditCommand.DeleteWordBackward));
        bed.CheckText("fgh");
        Assert.Single(bed.Editor.Selections);
        Assert.Equal(At(0, 0), bed.Caret);

        // Carets that do not overlap still each make their edit.
        using CodeBed apart = new CodeBed(string.Empty, "ab cd ef", 120.0f, true);
        CodeSelection[] three =
        [
            new CodeSelection(At(0, 2), At(0, 2)),
            new CodeSelection(At(0, 5), At(0, 5)),
            new CodeSelection(At(0, 8), At(0, 8)),
        ];

        apart.Editor.SetSelections(three);
        Assert.True(apart.Run(TextEditCommand.DeleteBackward));
        apart.CheckText("a c e");
    }

    /// Read only holds for undo, redo and the line commands, which edit the document without the
    /// planned edits' check.
    [Fact]
    public void ReadOnlyUndoRedoAndTheLineCommandsChangeNothing()
    {
        using CodeBed bed = new CodeBed(
            string.Empty, "one\ntwo\nthree", 120.0f, true);
        bed.Editor.SetCaret(At(0, 3));
        bed.Editor.Type("!");
        bed.CheckText("one!\ntwo\nthree");
        bed.Editor.IsReadOnly = true;
        bed.Editor.SetCaret(At(1, 0));
        Assert.False(bed.Run(TextEditCommand.Undo));
        bed.CheckText("one!\ntwo\nthree");
        bed.Editor.MoveLines(true);
        bed.Editor.MoveLines(false);
        bed.Editor.DuplicateLines(true);
        bed.Editor.DuplicateLines(false);
        bed.Editor.DeleteLines();
        bed.Editor.IndentLines(false);
        bed.Editor.IndentLines(true);
        bed.CheckText("one!\ntwo\nthree");
        bed.Editor.IsReadOnly = false;
        Assert.True(bed.Run(TextEditCommand.Undo), "writable again, the edit undoes");
        bed.CheckText("one\ntwo\nthree");
    }

    [Fact]
    public void TwoEditorsOverOneDocumentSeeEachOthersEdits()
    {
        using CodeBed bed = new CodeBed(string.Empty, "shared", 120.0f, true);
        CodeEditor other = new CodeEditor();
        CodeDocument doc = new CodeDocument();
        doc.SetText("one");
        bed.Editor.Document = doc;
        other.Document = doc;
        bed.Editor.SetCaret(At(0, 3));
        bed.Editor.Type("!");
        Assert.Equal("one!", other.GetText());

        // Both hear it: the other's caret, after where the text went, moved along with it.
        other.SetCaret(At(0, 3));
        bed.Editor.SetCaret(At(0, 0));
        bed.Editor.Type(">");
        Assert.Equal(">one!", other.GetText());
        Assert.Equal(At(0, 4), other.Primary.Head);

        // Back to its own.
        bed.Editor.Document = null;
        other.Document = null;

        // Its own, as it was.
        bed.CheckText("shared");
    }

    [Fact]
    public void TheGuttersMarksStayWithTheirLinesAClickInTheirColumnIsTheHosts()
    {
        using CodeBed bed = new CodeBed(
            string.Empty, "zero\none\ntwo\nthree", 120.0f, true);
        uint breakpoint = bed.Editor.AddMarker(2, "breakpoint");
        uint bookmark = bed.Editor.AddMarker(3, "bookmark");
        Assert.True(bed.Editor.HasMarker(2, "breakpoint"));
        _ = bed.Editor.Document!.Insert(At(0, 0), "new\n");
        Assert.Equal(3u, bed.Editor.MarkerLine(breakpoint));

        // Return at its line's start: the mark goes down with the text.
        bed.Editor.SetCaret(At(3, 0));
        _ = bed.Run(TextEditCommand.InsertNewline);
        Assert.Equal(4u, bed.Editor.MarkerLine(breakpoint));
        bed.Editor.RemoveMarker(breakpoint);
        Assert.False(bed.Editor.HasMarker(4, "breakpoint"));
        Assert.Equal(5u, bed.Editor.MarkerLine(bookmark));
        bed.Editor.ClearMarkers("bookmark");
        Assert.Equal(uint.MaxValue, bed.Editor.MarkerLine(bookmark));

        // A click in the marker column: told its line, the caret staying.
        List<uint> clicked = [];
        bed.Editor.SetOnGutterClick(clicked.Add);
        bed.Editor.SetCaret(At(0, 1));
        Rect row = bed.Editor.CaretRect(At(2, 0));
        bed.Click(new Float2(
            bed.Editor.ContentBounds.X + 4.0f, row.Y + (row.Height * 0.5f)));
        Assert.Single(clicked);
        Assert.Equal(2u, clicked[0]);
        Assert.Equal(At(0, 1), bed.Caret);
    }

    [Fact]
    public void DiagnosticsKeepTheirPlacesThroughEditsTheWorstOnALineTheirMessagesOnHover()
    {
        using CodeBed bed = new CodeBed(
            string.Empty, "int a = b;\nfloat c;", 120.0f, true);
        CodeDiagnostic[] set =
        [
            new CodeDiagnostic(
                new CodeRange(At(0, 8), At(0, 9)),
                CodeSeverity.Error,
                "'b' is not declared"),
            new CodeDiagnostic(
                new CodeRange(At(1, 6), At(1, 6)),
                CodeSeverity.Warning,
                "'c' is never used"),
        ];

        bed.Editor.SetDiagnostics(set);
        Assert.True(bed.Editor.WorstOn(0, out CodeSeverity worst));
        Assert.Equal(CodeSeverity.Error, worst);
        Assert.True(bed.Editor.WorstOn(1, out worst));
        Assert.Equal(CodeSeverity.Warning, worst);
        Assert.False(bed.Editor.WorstOn(2, out worst));

        // An edit before them moves them.
        _ = bed.Editor.Document!.Insert(At(0, 0), "// x\n");
        List<CodeDiagnostic> moved = [];
        bed.Editor.GetDiagnostics(moved);
        Assert.Equal(2, moved.Count);
        Assert.Equal(new CodeRange(At(1, 8), At(1, 9)), moved[0].Range);
        Assert.Equal(At(2, 6), moved[1].Range.Start);

        // An empty one marks its word.
        Assert.Equal("'c' is never used", bed.Editor.DiagnosticsAt(At(2, 7)));
        Assert.Equal("'b' is not declared", bed.Editor.DiagnosticsAt(At(1, 8)));
        Assert.Equal(0, bed.Editor.DiagnosticsAt(At(1, 2)).Length);

        // The pointer over one: its message for the tooltip; in the gutter, its line's.
        bed.Frame();
        Rect at = bed.Editor.CaretRect(At(1, 8));
        _ = bed.D.InjectMouseMove(
            new Float2(at.X + 3.0f, at.Y + (at.Height * 0.5f)));
        Assert.Equal("'b' is not declared", bed.Editor.TooltipText);
        _ = bed.D.InjectMouseMove(new Float2(
            bed.Editor.ContentBounds.X + 4.0f,
            bed.Editor.CaretRect(At(2, 0)).Y + 6.0f));
        Assert.Equal("'c' is never used", bed.Editor.TooltipText);

        // A new set replaces them.
        bed.Editor.SetDiagnostics(default);
        List<CodeDiagnostic> none = [];
        bed.Editor.GetDiagnostics(none);
        Assert.Empty(none);
    }

    [Fact]
    public void AnElementMarkupPlaces()
    {
        ElementTypes.RegisterGuiElements();
        Coding.RegisterCodeElements();
        ElementSet elements = ElementSet.All();
        MarkupLoader loader = new MarkupLoader(elements);
        Node? made = loader.LoadFromString(
            "<Panel><CodeEditor tab-size=\"2\" read-only=\"true\"/></Panel>");
        Assert.NotNull(made);
        CodeEditor? editor = made.GetChildAt(0) as CodeEditor;
        Assert.NotNull(editor);
        Assert.Equal(2u, editor.TabSize);
        Assert.True(editor.IsReadOnly);
    }

    /// A right click in the code did nothing.
    [Fact]
    public void ARightClickOpensItsEditMenuWithEachCommandsKeysAtTheClick()
    {
        using CodeBed bed = new CodeBed(
            string.Empty, "int a;\nint b;", 240.0f, true);
        bed.Editor.SetCaret(At(0, 0));
        RightClick(bed, bed.Over(At(1, 2)));
        Menu? menu = bed.Editor.ContextMenu;
        Assert.NotNull(menu);
        Assert.True(menu.IsOpen);

        // Outside any selection: the caret moves to the click.
        Assert.Equal(At(1, 2), bed.Caret);

        MenuItem? undo = ItemNamed(menu, "Undo");
        MenuItem? copy = ItemNamed(menu, "Copy");
        MenuItem? paste = ItemNamed(menu, "Paste");
        MenuItem? comment = ItemNamed(menu, "Toggle comment");
        Assert.NotNull(undo);
        Assert.NotNull(copy);
        Assert.NotNull(paste);
        Assert.NotNull(comment);
        Assert.NotNull(ItemNamed(menu, "Redo"));
        Assert.NotNull(ItemNamed(menu, "Cut"));
        Assert.NotNull(ItemNamed(menu, "Select all"));

        // Nothing edited yet.
        Assert.False(undo.Enabled);

        // With no selection, the caret's line.
        Assert.True(copy.Enabled);

        // The clipboard is empty.
        Assert.False(paste.Enabled);

        // No language, so no comment syntax.
        Assert.False(comment.Enabled);
        Assert.NotEqual(0, copy.Shortcut.Length);

        _ = copy.HandleActivate();
        Assert.Equal("int b;\n", bed.Clipboard.Text);
    }

    [Fact]
    public void ARightClickInsideTheSelectionKeepsIt()
    {
        using CodeBed bed = new CodeBed(string.Empty, "int alpha;", 240.0f, true);
        CodeSelection[] word = [new CodeSelection(At(0, 4), At(0, 9))];
        bed.Editor.SetSelections(word);
        RightClick(bed, bed.Over(At(0, 6)));
        Assert.NotNull(bed.Editor.ContextMenu);
        Assert.Equal(word[0], bed.Editor.Primary);
        MenuItem? cut = ItemNamed(bed.Editor.ContextMenu, "Cut");
        Assert.NotNull(cut);
        _ = cut.HandleActivate();
        bed.CheckText("int ;");
        Assert.Equal("alpha", bed.Clipboard.Text);
    }

    [Fact]
    public void TheHostAddsItsItemsToTheContextMenuForTheClickedLine()
    {
        using CodeBed bed = new CodeBed(string.Empty, "a\nb\nc", 240.0f, true);
        uint toggled = 99;
        bed.Editor.SetOnContextMenu((menu, line) =>
            _ = menu.AddItem("Toggle breakpoint", () => toggled = line));
        RightClick(bed, bed.Over(At(2, 0)));
        Assert.NotNull(bed.Editor.ContextMenu);
        MenuItem? item = ItemNamed(bed.Editor.ContextMenu, "Toggle breakpoint");
        Assert.NotNull(item);
        _ = item.HandleActivate();
        Assert.Equal(2u, toggled);

        // Opened again, the host's item is there once.
        RightClick(bed, bed.Over(At(1, 0)));
        Menu menu = bed.Editor.ContextMenu!;
        int count = 0;
        for (int i = 0; i < menu.ChildCount; i++)
        {
            if ((menu.GetChildAt(i) is MenuItem named)
                && string.Equals(named.Text, "Toggle breakpoint", StringComparison.Ordinal))
            {
                count++;
            }
        }

        Assert.Equal(1, count);
    }

    /// The clipboard's lines were split at the line feed alone, so text copied on Windows put a CR
    /// at the end of each line pasted into a caret.
    [Fact]
    public void LinesPastedOneToACaretFromACrLfClipboardCarryNoCr()
    {
        using CodeBed bed = new CodeBed(string.Empty, "x\ny", 120.0f, true);
        bed.Clipboard.SetText("one\r\ntwo");
        bed.Editor.SetCaret(At(0, 1));
        bed.Editor.AddCaret(At(1, 1));
        _ = bed.Run(TextEditCommand.Paste);
        Assert.Equal("xone", bed.Editor.Document!.LineText(0));
        Assert.Equal("ytwo", bed.Editor.Document.LineText(1));
    }

    /// With no selection each caret cut its whole line, and two carets on one line both did: the
    /// second cut removed the line, the first caret moved to the next line, and that went too.
    [Fact]
    public void TwoCaretsOnOneLineCutThatLineOnceAndNoOther()
    {
        using CodeBed bed = new CodeBed(
            string.Empty, "one\ntwo\nthree", 120.0f, true);
        bed.Editor.SetCaret(At(0, 1));
        bed.Editor.AddCaret(At(0, 2));
        _ = bed.Run(TextEditCommand.Cut);
        Assert.Equal("two\nthree", bed.Text());
        Assert.Equal("one\n", bed.Clipboard.Text);
    }

    private static MenuItem? ItemNamed(Menu menu, string text)
    {
        for (int i = 0; i < menu.ChildCount; i++)
        {
            if ((menu.GetChildAt(i) is MenuItem item)
                && string.Equals(item.Text, text, StringComparison.Ordinal))
            {
                return item;
            }
        }

        return null;
    }

    private static void RightClick(CodeBed bed, Float2 at)
    {
        _ = bed.D.InjectMouseMove(at);
        _ = bed.D.InjectMouseDown(at, MouseButton.Right);
        _ = bed.D.InjectMouseUp(at, MouseButton.Right);
    }
}
