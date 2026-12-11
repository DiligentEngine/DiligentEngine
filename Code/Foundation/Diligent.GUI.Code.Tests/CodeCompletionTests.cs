using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.GUI;
using Xunit;
using static Diligent.GUI.CodeTests.CodeFixtures;

namespace Diligent.GUI.CodeTests;

/// The language service, with a service of the test's own over the sandbox's AngelScript: the fuzzy
/// match and its order; a name typed opens the list, more letters filter it, Up and Down go round
/// it, Return and Tab put the pick in place of the word at each caret as one undo step, Escape or
/// the caret leaving the word closes it; a trigger opens it on no word; not by typing in a comment,
/// though Ctrl+Space opens it there; a click picks a row, the focus kept in the editor; the list
/// sits below the word, its label lined up with it; the service's word under the pointer joins the
/// tooltip.
public class CodeCompletionTests
{
    [Fact]
    public void TheFuzzyMatchTakesTheLettersInOrderFromAWordsStartScoringTheStartRunsAndCase()
    {
        List<uint> at = [];
        Assert.True(Coding.CodeFuzzyMatch("gpos", "GetPosition", at) >= 0);
        Assert.Equal(4, at.Count);
        Assert.Equal(0u, at[0]);

        // The P of Position, a word's start.
        Assert.Equal(3u, at[1]);
        Assert.Equal(5u, at[3]);
        Assert.True(Coding.CodeFuzzyMatch("xyz", "GetPosition") < 0);

        // Its first letter inside a word.
        Assert.True(Coding.CodeFuzzyMatch("et", "GetPosition") < 0);

        // After an underscore.
        Assert.True(Coding.CodeFuzzyMatch("pos", "get_position") >= 0);
        Assert.True(
            Coding.CodeFuzzyMatch("pos", "position")
                > Coding.CodeFuzzyMatch("pos", "getPosition"));
        Assert.True(
            Coding.CodeFuzzyMatch("pos", "position")
                > Coding.CodeFuzzyMatch("pos", "pOrderSet"));
        Assert.True(
            Coding.CodeFuzzyMatch("Pos", "Position")
                > Coding.CodeFuzzyMatch("Pos", "position"));
        Assert.Equal(0, Coding.CodeFuzzyMatch(string.Empty, "anything"));
    }

    [Fact]
    public void ANameTypedOpensTheListMoreLettersFilterItUpAndDownGoRoundReturnPutsThePickInOneUndoStep()
    {
        using CompletionBed bed = new CompletionBed();
        bed.Type("p");
        Assert.True(bed.Editor.IsCompleting);
        Assert.Equal(1, bed.Service.Asked);
        Assert.Equal(At(0, 0), bed.Service.Last.WordStart);
        Assert.False(bed.Service.Last.Invoked);

        // Player's P too, case aside.
        Assert.Equal(4, bed.List.ShownCount);
        bed.Type("o");

        // Filtered, not asked again.
        Assert.Equal(1, bed.Service.Asked);
        Assert.Equal(2, bed.List.ShownCount);

        // As good a match, and shorter.
        Assert.Equal("pow", bed.Shown(0));
        Assert.Equal("position", bed.Shown(1));
        Assert.Equal("pow", bed.Selected);
        bed.Key(KeyCode.Down);
        Assert.Equal("position", bed.Selected);

        // The caret stays.
        Assert.Equal(At(0, 2), bed.Caret);
        bed.Key(KeyCode.Down);

        // Round.
        Assert.Equal("pow", bed.Selected);
        bed.Key(KeyCode.Up);
        Assert.Equal("position", bed.Selected);
        bed.Key(KeyCode.Return);
        bed.CheckText("position");
        Assert.Equal(At(0, 8), bed.Caret);
        Assert.False(bed.Editor.IsCompleting);

        // The editor's own again.
        bed.Key(KeyCode.Return);
        bed.CheckText("position\n");
        bed.Key(KeyCode.Z, Events.KeyModCtrl);
        bed.Key(KeyCode.Z, Events.KeyModCtrl);

        // The pick, one step.
        bed.CheckText("po");
    }

    [Fact]
    public void EscapeTheCaretLeavingTheWordOrNoMatchClosesItANumberNeverOpensIt()
    {
        using CompletionBed bed = new CompletionBed("x = ");
        bed.Editor.SetCaret(At(0, 4));
        bed.Type("pr");
        Assert.True(bed.Editor.IsCompleting);
        bed.Key(KeyCode.Escape);
        Assert.False(bed.Editor.IsCompleting);
        bed.CheckText("x = pr");
        bed.Editor.SetCaret(At(0, 6));
        Assert.True(bed.Editor.TriggerCompletion(true));
        bed.Key(KeyCode.Left);

        // Still in the word: "p".
        Assert.True(bed.Editor.IsCompleting);
        bed.Key(KeyCode.Left);

        // Before it.
        Assert.False(bed.Editor.IsCompleting);
        bed.Editor.SetCaret(At(0, 6));
        bed.Type("i");
        Assert.True(bed.Editor.IsCompleting);
        bed.Type("q");

        // "priq" matches nothing.
        Assert.False(bed.Editor.IsCompleting);
        bed.Editor.SetText(string.Empty);
        bed.Type("1");
        Assert.False(bed.Editor.IsCompleting);
    }

    [Fact]
    public void ATriggerOpensItOnNoWordInTheServicesOrderTypingInACommentDoesNotCtrlSpaceDoes()
    {
        using CompletionBed bed = new CompletionBed();
        bed.Type("a.");
        Assert.True(bed.Editor.IsCompleting);
        Assert.Equal('.', bed.Service.Last.Trigger);
        Assert.Equal(At(0, 2), bed.Service.Last.WordStart);
        Assert.Equal(4, bed.List.ShownCount);
        Assert.Equal("position", bed.Shown(0));
        Assert.Equal("Player", bed.Shown(3));
        bed.Key(KeyCode.Escape);
        bed.Editor.SetText("// ");
        bed.Editor.SetCaret(At(0, 3));
        bed.Type("po");
        Assert.False(bed.Editor.IsCompleting);
        bed.Key(KeyCode.Space, Events.KeyModCtrl);
        Assert.True(bed.Editor.IsCompleting);
        Assert.True(bed.Service.Last.Invoked);
    }

    [Fact]
    public void TabAcceptsTooAtEveryCaretOnTheSameWord()
    {
        using CompletionBed bed = new CompletionBed("a\nb");
        bed.Editor.SetCaret(At(0, 1));
        bed.Editor.AddCaret(At(1, 1));
        bed.Type(" pri");
        Assert.True(bed.Editor.IsCompleting);
        Assert.Equal("print", bed.Selected);
        bed.Key(KeyCode.Tab);
        bed.CheckText("a print\nb print");
        Assert.False(bed.Editor.IsCompleting);
    }

    [Fact]
    public void TheListSitsBelowTheWordItsLabelLinedUpAClickPicksARowAndTheEditorKeepsTheFocus()
    {
        using CompletionBed bed = new CompletionBed("  ");
        bed.Editor.SetCaret(At(0, 2));
        bed.Type("p");
        Assert.True(bed.Editor.IsCompleting);
        bed.Frame();
        CodeCompletionList list = bed.List;
        Assert.True(bed.D.IsPopupOpen(list));
        Rect word = bed.Editor.CaretRect(At(0, 2));
        Float2 wordAt = bed.Editor.ConvertToRootSpace(
            new Float2(word.X, word.Y + word.Height));
        Float2 listAt = list.ConvertToRootSpace(default);
        Assert.True(Near(listAt.X + list.LabelInset, wordAt.X));
        Assert.True(listAt.Y >= wordAt.Y);

        // The second row: print.
        float y = listAt.Y + list.ContentBounds.Y + (list.RowHeight * 1.5f);
        _ = bed.D.InjectMouseDown(
            new Float2(listAt.X + 20.0f, y), MouseButton.Left);
        _ = bed.D.InjectMouseUp(new Float2(listAt.X + 20.0f, y), MouseButton.Left);
        bed.CheckText("  print");
        Assert.False(bed.Editor.IsCompleting);
        Assert.True(bed.Editor.IsFocused);

        // A press in the code closes it, and places the caret as ever.
        bed.Type("\np");
        Assert.True(bed.Editor.IsCompleting);
        _ = bed.D.InjectMouseDown(
            bed.Editor.ConvertToRootSpace(new Float2(
                bed.Editor.TextLeft + 1.0f, bed.Editor.CaretRect(At(0, 0)).Y + 2.0f)),
            MouseButton.Left);
        Assert.False(bed.Editor.IsCompleting);
        Assert.Equal(At(0, 0), bed.Caret);
    }

    [Fact]
    public void WhatTheServiceSaysOfTheWordUnderThePointerJoinsItsTooltipAskedOncePerWord()
    {
        using CompletionBed bed = new CompletionBed("position = 1;");
        void Over(uint column)
        {
            Rect caret = bed.Editor.CaretRect(At(0, column));
            _ = bed.D.InjectMouseMove(bed.Editor.ConvertToRootSpace(
                new Float2(caret.X + 3.0f, caret.Y + 4.0f)));
        }

        Over(2);
        Assert.Equal("Float3 position", bed.Editor.TooltipText);
        Over(4);
        Assert.Equal("Float3 position", bed.Editor.TooltipText);

        // The same word.
        Assert.Equal(1, bed.Service.Hovered);

        // The semicolon: no word.
        Over(12);
        Assert.Equal(0, bed.Editor.TooltipText.Length);
        Rect end = bed.Editor.CaretRect(At(0, 13));
        _ = bed.D.InjectMouseMove(bed.Editor.ConvertToRootSpace(
            new Float2(end.X + 60.0f, end.Y + 4.0f)));

        // Past the line's end.
        Assert.Equal(0, bed.Editor.TooltipText.Length);
    }
}
