using System;
using System.Collections.Generic;
using Diligent.GUI;
using Xunit;
using static Diligent.GUI.CodeTests.CodeFixtures;

namespace Diligent.GUI.CodeTests;

/// The document: lines from a text and back, positions on characters' boundaries, edits across
/// lines told as the lines they replaced, anchors carried through edits by their bias, and undo as
/// transactions that put the selections back, typing within 300 ms merged into one step.
public class CodeDocumentTests
{
    [Fact]
    public void LinesFromATextAndBackAnEmptyTextOneEmptyLine()
    {
        CodeDocument doc = new CodeDocument();
        Assert.Equal(1u, doc.LineCount);
        Assert.Equal(0, doc.LineText(0).Length);
        doc.SetText("int a;\r\nint b;\n\nend");
        Assert.Equal(4u, doc.LineCount);

        // The carriage return dropped.
        Assert.Equal("int a;", doc.LineText(0));
        Assert.Equal(0, doc.LineText(2).Length);
        Assert.Equal("int a;\nint b;\n\nend", doc.GetText());
        Assert.Equal(At(3, 3), doc.End());
        Assert.Equal("a;\nint", doc.TextIn(new CodeRange(At(0, 4), At(1, 3))));

        // A hash per line.
        Assert.NotEqual(doc.LineHash(0), doc.LineHash(1));
        doc.SetText("x\n");

        // A text ending in a line feed ends in an empty line.
        Assert.Equal(2u, doc.LineCount);
    }

    /// The Beef wrote this with `é`, two UTF-8 bytes; columns here are UTF-16 code units, so it is
    /// an emoji that takes two of them (a surrogate pair). The boundaries it checks are the same.
    [Fact]
    public void PositionsStayOnCharactersAStepIsAGraphemeAcrossLinesAtTheirEnds()
    {
        CodeDocument doc = new CodeDocument();
        doc.SetText("a\U0001F600 b\ncd");

        // Inside the pair: back to its start.
        Assert.Equal(At(0, 1), doc.Clamp(At(0, 2)));

        // Past the line's end.
        Assert.Equal(At(0, 5), doc.Clamp(At(0, 99)));

        // Past the last line.
        Assert.Equal(doc.End(), doc.Clamp(At(7, 0)));

        // Over the pair.
        Assert.Equal(At(0, 3), doc.NextCharacter(At(0, 1)));
        Assert.Equal(At(0, 1), doc.PreviousCharacter(At(0, 3)));

        // A line's end to the next's start.
        Assert.Equal(At(1, 0), doc.NextCharacter(At(0, 5)));
        Assert.Equal(At(0, 5), doc.PreviousCharacter(At(1, 0)));
        Assert.Equal(doc.End(), doc.NextCharacter(doc.End()));
        Assert.Equal(At(0, 0), doc.PreviousCharacter(At(0, 0)));
    }

    [Fact]
    public void AnEditAcrossLinesReplacesThemToldAsTheLinesItReplaced()
    {
        CodeDocument doc = new CodeDocument();
        doc.SetText("one\ntwo\nthree");
        List<CodeChange> changes = [];
        uint token = doc.AddChangeListener(changes.Add);
        List<CodeChange> others = [];
        uint second = doc.AddChangeListener(others.Add);
        ulong version = doc.Version;
        ulong hash = doc.LineHash(1);
        CodeRange put = doc.Replace(new CodeRange(At(0, 2), At(2, 2)), "X\r\nYY");
        Assert.Equal("onX\nYYree", doc.GetText());
        Assert.Equal(new CodeRange(At(0, 2), At(1, 2)), put);
        Assert.Single(changes);
        Assert.Equal(0u, changes[0].FirstLine);
        Assert.Equal(3u, changes[0].RemovedLines);
        Assert.Equal(2u, changes[0].InsertedLines);
        Assert.True(doc.Version > version);
        Assert.NotEqual(hash, doc.LineHash(1));

        // Every listener told.
        Assert.Single(others);
        doc.RemoveChangeListener(second);
        doc.RemoveChangeListener(token);

        // Given backwards, the same; removed listeners hear no more.
        doc.Erase(new CodeRange(At(1, 2), At(0, 2)));
        Assert.Single(changes);
        Assert.Single(others);
        Assert.Equal("onree", doc.GetText());
        _ = doc.Insert(At(0, 5), "\n");
        Assert.Equal(2u, doc.LineCount);
        Assert.Equal(0, doc.LineText(1).Length);
    }

    [Fact]
    public void AnchorsGoWithTheTextByTheirBiasWhereTextIsPutAtThem()
    {
        CodeDocument doc = new CodeDocument();
        doc.SetText("alpha beta\ngamma");
        CodeAnchorId before = doc.AddAnchor(At(0, 2));
        CodeAnchorId left = doc.AddAnchor(At(0, 6), CodeBias.Left);
        CodeAnchorId right = doc.AddAnchor(At(0, 6), CodeBias.Right);
        CodeAnchorId later = doc.AddAnchor(At(0, 8));
        CodeAnchorId below = doc.AddAnchor(At(1, 3));
        _ = doc.Insert(At(0, 6), "new\nline ");
        Assert.Equal(At(0, 2), doc.GetAnchor(before));

        // Stays before what was put.
        Assert.Equal(At(0, 6), doc.GetAnchor(left));

        // Goes after it.
        Assert.Equal(At(1, 5), doc.GetAnchor(right));

        // Carried with "beta".
        Assert.Equal(At(1, 7), doc.GetAnchor(later));

        // A line down.
        Assert.Equal(At(2, 3), doc.GetAnchor(below));

        // Inside what is erased: to its start.
        doc.Erase(new CodeRange(At(0, 1), At(1, 7)));
        Assert.Equal(At(0, 1), doc.GetAnchor(right));
        Assert.Equal(At(0, 1), doc.GetAnchor(later));
        Assert.Equal("ata\ngamma", doc.GetText());
        Assert.Equal(At(1, 3), doc.GetAnchor(below));
        doc.RemoveAnchor(before);

        // Its slot reused.
        Assert.Equal(before, doc.AddAnchor(At(1, 0)));
    }

    [Fact]
    public void UndoAndRedoStepByTransactionsTheSelectionsPutBack()
    {
        CodeDocument doc = new CodeDocument();
        doc.SetText("int x;");
        CodeSelection[] beforeTwo =
        [
            new CodeSelection(At(0, 0), At(0, 0)),
            new CodeSelection(At(0, 4), At(0, 5)),
        ];

        CodeSelection[] afterTwo =
        [
            new CodeSelection(At(0, 2), At(0, 2)),
            new CodeSelection(At(0, 7), At(0, 7)),
        ];

        doc.Begin(beforeTwo);
        _ = doc.Insert(At(0, 4), "yy");
        _ = doc.Insert(At(0, 0), "//");
        doc.End(afterTwo);
        Assert.Equal("//int yyx;", doc.GetText());
        Assert.Equal(1, doc.UndoCount);

        List<CodeSelection> selections = [];
        Assert.True(doc.Undo(selections));
        Assert.Equal("int x;", doc.GetText());
        Assert.Equal(2, selections.Count);
        Assert.Equal(beforeTwo[1], selections[1]);
        Assert.True(doc.CanRedo);
        Assert.True(doc.Redo(selections));
        Assert.Equal("//int yyx;", doc.GetText());
        Assert.Equal(2, selections.Count);
        Assert.Equal(afterTwo[0], selections[0]);

        // An edit after an undo drops what redo had.
        Assert.True(doc.Undo(selections));
        _ = doc.Insert(At(0, 0), "z");
        Assert.False(doc.CanRedo);

        // Nested transactions are one; one with no edits is no step.
        int steps = doc.UndoCount;
        doc.Begin(default);
        doc.Begin(default);
        _ = doc.Insert(At(0, 0), "a");
        doc.End(default);
        _ = doc.Insert(At(0, 0), "b");
        doc.End(default);
        Assert.Equal(steps + 1, doc.UndoCount);
        doc.Begin(default);
        doc.End(default);
        Assert.Equal(steps + 1, doc.UndoCount);
    }

    [Fact]
    public void TypingWithin300MsMergesIntoOneStepAPauseACaretMovedOrAnotherKindBreaksIt()
    {
        CodeDocument doc = new CodeDocument();
        void TypeText(string text)
        {
            _ = doc.Insert(doc.End(), text, CodeEditKind.Typing);
            doc.AdvanceClock(0.1f);
        }

        TypeText("a");
        TypeText("b");
        TypeText("c");
        Assert.Equal(1, doc.UndoCount);

        // A pause.
        doc.AdvanceClock(0.5f);
        TypeText("d");
        Assert.Equal(2, doc.UndoCount);

        // The caret moved.
        doc.BreakMerge();
        TypeText("e");
        Assert.Equal(3, doc.UndoCount);

        // Deleting: a step of its own.
        doc.Erase(new CodeRange(At(0, 4), At(0, 5)));
        Assert.Equal(4, doc.UndoCount);
        List<CodeSelection> selections = [];
        _ = doc.Undo(selections);
        _ = doc.Undo(selections);
        _ = doc.Undo(selections);
        Assert.Equal("abc", doc.GetText());
        _ = doc.Undo(selections);
        Assert.Equal(0, doc.GetText().Length);

        doc.SetUndoLimit(2);
        for (int i = 0; i < 5; i++)
        {
            doc.BreakMerge();
            TypeText("x");
        }

        Assert.Equal(2, doc.UndoCount);
    }
}
