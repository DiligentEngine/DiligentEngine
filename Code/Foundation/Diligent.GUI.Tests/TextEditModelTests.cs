using System.Text;
using Xunit;

namespace Diligent.GUI.Tests;

/// The editing model: graphemes and words, each command on multi-byte and combining text, undo
/// folding, the filter and the length limit, read-only and password rules, and the editing keys
/// bound in the text contexts.
///
/// ALL THIRTEEN CASES OF THE BEEF SUITE. OFFSETS ARE CODE UNITS where the Beef counted UTF-8 bytes,
/// which is the module's UTF-16 rule, so every number a case carries is in code units; the
/// behaviour under test (whole graphemes, words, lines) is unchanged.
public class TextEditModelTests
{
    private static TextEditModel Model(string text)
    {
        TextEditModel model = new TextEditModel
        {
            Text = text,
        };

        return model;
    }

    private static KeymapMatch Match(Keymap keymap, string keys, KeyContextLayer layer,
        StringBuilder command)
    {
        Keystroke[] stroke = [Keys.ParseKeystroke(keys)!.Value];
        KeyContextLayer[] stack = [layer];
        return keymap.Match(stroke, stack, command);
    }

    [Fact]
    public void ACombiningMarkAnEmojisJoinedPartsAndAFlagAreOneGraphemeEach()
    {
        // e + combining acute, then x.
        string accent = "éx";
        Assert.Equal(2, TextSegmentation.NextGrapheme(accent, 0));
        Assert.Equal(0, TextSegmentation.PrevGrapheme(accent, 2));
        Assert.False(TextSegmentation.IsGraphemeBoundary(accent, 1));
        Assert.Equal(2, TextSegmentation.GraphemeCount(accent));

        // Woman ZWJ girl, then !.
        string family = "\U0001F469‍\U0001F467!";
        Assert.Equal(family.Length - 1, TextSegmentation.NextGrapheme(family, 0));

        // Two flags.
        string flags = "\U0001F1EF\U0001F1F5\U0001F1EB\U0001F1F7";
        Assert.Equal(4, TextSegmentation.NextGrapheme(flags, 0));
        Assert.Equal(2, TextSegmentation.GraphemeCount(flags));
        string crlf = "a\r\nb";
        Assert.Equal(3, TextSegmentation.NextGrapheme(crlf, 1));

        // Thumbs up, medium skin tone.
        string thumbs = "\U0001F44D\U0001F3FD.";
        Assert.Equal(4, TextSegmentation.NextGrapheme(thumbs, 0));
    }

    [Fact]
    public void WordsMoveOverAWordAndTheGapAfterItNeverAcrossALineBreak()
    {
        string text = "one two,  three\nfour";

        // "one " to before "two"; "two,  " to before "three"; then the break.
        Assert.Equal(4, TextSegmentation.NextWordBoundary(text, 0));
        Assert.Equal(10, TextSegmentation.NextWordBoundary(text, 4));
        Assert.Equal(15, TextSegmentation.NextWordBoundary(text, 10));
        Assert.Equal(16, TextSegmentation.NextWordBoundary(text, 15));
        Assert.Equal(16, TextSegmentation.PrevWordBoundary(text, 20));
        Assert.Equal(15, TextSegmentation.PrevWordBoundary(text, 16));
        Assert.Equal(10, TextSegmentation.PrevWordBoundary(text, 15));
        Assert.Equal(4, TextSegmentation.PrevWordBoundary(text, 10));
        Assert.Equal(new TextRange(4, 7), TextSegmentation.WordRangeAt(text, 5));

        // The spaces.
        Assert.Equal(new TextRange(8, 10), TextSegmentation.WordRangeAt(text, 8));
        string accented = "café crème";

        // The e acute counts as a letter.
        Assert.Equal(new TextRange(0, 4), TextSegmentation.WordRangeAt(accented, 1));
        Assert.Equal(new TextRange(16, 20), TextSegmentation.LineRangeAt(text, 17));
    }

    [Fact]
    public void CaretMovesStepByGraphemeCollapseASelectionAndExtendOne()
    {
        TextEditModel m = Model("aéz");
        Assert.Equal(4, m.Caret);
        _ = m.Run(TextEditCommand.MoveLeft);

        // Before z.
        Assert.Equal(3, m.Caret);
        _ = m.Run(TextEditCommand.MoveLeft);

        // Over e + acute at once.
        Assert.Equal(1, m.Caret);
        _ = m.Run(TextEditCommand.SelectRight);
        Assert.Equal("é", m.SelectedText);
        _ = m.Run(TextEditCommand.MoveLeft);

        // Collapsed to the selection's start.
        Assert.Equal(1, m.Caret);
        Assert.False(m.HasSelection);
        _ = m.Run(TextEditCommand.SelectDocumentEnd);
        Assert.Equal("éz", m.SelectedText);
        _ = m.Run(TextEditCommand.MoveRight);
        Assert.Equal(4, m.Caret);

        // Inside the grapheme: snapped back to its start.
        m.SetCaret(2);
        Assert.Equal(1, m.Caret);
    }

    [Fact]
    public void DeleteByGraphemeAndByWordAndToTheLinesEnds()
    {
        TextEditModel m = Model("hello wörld");
        _ = m.Run(TextEditCommand.DeleteWordBackward);
        Assert.Equal("hello ", m.Text);
        m.Text = "x\U0001F469‍\U0001F467";
        _ = m.Run(TextEditCommand.DeleteBackward);

        // The whole family at once.
        Assert.Equal("x", m.Text);
        m.Text = "one two three";
        m.SetCaret(4);
        _ = m.Run(TextEditCommand.DeleteWordForward);
        Assert.Equal("one three", m.Text);
        _ = m.Run(TextEditCommand.DeleteToLineEnd);
        Assert.Equal("one ", m.Text);
        _ = m.Run(TextEditCommand.DeleteToLineStart);
        Assert.Equal("", m.Text);
        m.Text = "ab";
        m.SetCaret(0);
        _ = m.Run(TextEditCommand.DeleteForward);
        Assert.Equal("b", m.Text);
    }

    [Fact]
    public void TypingReplacesTheSelectionTheFilterAndTheLimitCutWhatComesIn()
    {
        TextEditModel m = Model("hello");
        m.Select(new TextRange(1, 4));
        Assert.True(m.Insert("ipp"));
        Assert.Equal("hippo", m.Text);
        Assert.Equal(4, m.Caret);

        TextEditModel digits = new TextEditModel
        {
            Filter = InputFilter.Digits(),
        };

        _ = digits.Insert("a1b2c3");
        Assert.Equal("123", digits.Text);

        TextEditModel limited = new TextEditModel
        {
            MaxLength = 3,
        };

        // Four graphemes, eight code units.
        _ = limited.Insert("éééé");
        Assert.Equal(3, TextSegmentation.GraphemeCount(limited.Text));

        // Full.
        Assert.False(limited.Insert("x"));
        limited.SelectAll();

        // A selection's room counts.
        Assert.True(limited.Insert("ok"));
        Assert.Equal("ok", limited.Text);
    }

    [Fact]
    public void ASingleLineTakesAPastedLineBreakAsASpaceMultilineKeepsIt()
    {
        TestClipboard clipboard = new TestClipboard();
        clipboard.SetText("a\r\nb\nc");
        TextEditModel line = new TextEditModel();
        _ = line.Run(TextEditCommand.Paste, clipboard);
        Assert.Equal("a b c", line.Text);
        Assert.False(line.Run(TextEditCommand.InsertNewline));

        TextEditModel area = new TextEditModel
        {
            Multiline = true,
        };

        _ = area.Run(TextEditCommand.Paste, clipboard);
        Assert.Equal("a\nb\nc", area.Text);
        _ = area.Run(TextEditCommand.InsertNewline);
        Assert.Equal("a\nb\nc\n", area.Text);
    }

    [Fact]
    public void CutCopyAndPasteThroughAClipboard()
    {
        TestClipboard clipboard = new TestClipboard();
        TextEditModel m = Model("copy me");
        m.Select(new TextRange(5, 7));
        _ = m.Run(TextEditCommand.Copy, clipboard);
        Assert.Equal("me", clipboard.Text);
        _ = m.Run(TextEditCommand.Cut, clipboard);
        Assert.Equal("copy ", m.Text);
        m.SetCaret(0);
        _ = m.Run(TextEditCommand.Paste, clipboard);
        Assert.Equal("mecopy ", m.Text);
    }

    [Fact]
    public void ReadOnlyTakesMovesAndCopiesNotEditsAPasswordLetsNothingOut()
    {
        TestClipboard clipboard = new TestClipboard();
        TextEditModel m = Model("fixed");
        m.ReadOnly = true;
        m.SelectAll();
        Assert.False(m.Insert("x"));
        Assert.False(m.Run(TextEditCommand.DeleteBackward));

        // A copy.
        Assert.True(m.Run(TextEditCommand.Cut, clipboard));
        Assert.Equal("fixed", clipboard.Text);
        Assert.Equal("fixed", m.Text);
        Assert.True(m.Run(TextEditCommand.MoveLeft));

        TestClipboard other = new TestClipboard();
        TextEditModel secret = Model("hunter2");
        secret.CopyAllowed = false;
        secret.SelectAll();
        _ = secret.Run(TextEditCommand.Copy, other);
        _ = secret.Run(TextEditCommand.Cut, other);
        Assert.False(other.HasText);
        Assert.Equal("hunter2", secret.Text);
    }

    [Fact]
    public void ARunOfTypingUndoesAsOneStepAPauseAMoveOrAnotherEditEndsIt()
    {
        TextEditModel m = new TextEditModel
        {
            Time = 0.0,
        };

        _ = m.Insert("a");
        m.Time = 0.2;
        _ = m.Insert("b");
        m.Time = 0.4;
        _ = m.Insert("c");

        // A pause.
        m.Time = 3.0;
        _ = m.Insert("d");
        Assert.Equal("abcd", m.Text);
        _ = m.Run(TextEditCommand.Undo);
        Assert.Equal("abc", m.Text);
        _ = m.Run(TextEditCommand.Undo);
        Assert.Equal("", m.Text);
        _ = m.Run(TextEditCommand.Redo);
        Assert.Equal("abc", m.Text);
        Assert.Equal(3, m.Caret);

        // A move ends the run.
        _ = m.Run(TextEditCommand.MoveLeft);
        _ = m.Insert("x");
        _ = m.Insert("y");

        // Another kind of edit; deleting folds with itself.
        _ = m.Run(TextEditCommand.DeleteBackward);
        _ = m.Run(TextEditCommand.DeleteBackward);
        Assert.Equal("abc", m.Text);
        _ = m.Run(TextEditCommand.Undo);
        Assert.Equal("abxyc", m.Text);
        _ = m.Run(TextEditCommand.Undo);
        Assert.Equal("abc", m.Text);
    }

    [Fact]
    public void UpAndDownKeepTheirColumnAcrossTheTextsLines()
    {
        TextEditModel m = Model("long line\nab\nanother");
        m.Multiline = true;

        // "long li|ne".
        m.SetCaret(7);
        _ = m.Run(TextEditCommand.MoveDown);

        // The end of "ab".
        Assert.Equal(12, m.Caret);
        _ = m.Run(TextEditCommand.MoveDown);

        // Column 7 of "another".
        Assert.Equal(20, m.Caret);
        _ = m.Run(TextEditCommand.MoveUp);
        _ = m.Run(TextEditCommand.MoveUp);
        Assert.Equal(7, m.Caret);
        _ = m.Run(TextEditCommand.MoveUp);

        // Past the first line.
        Assert.Equal(0, m.Caret);

        // The column kept from before.
        _ = m.Run(TextEditCommand.SelectDown);
        Assert.Equal("long line\nab", m.SelectedText);
        m.SetCaret(14);
        _ = m.Run(TextEditCommand.MoveLineStart);
        Assert.Equal(13, m.Caret);
        _ = m.Run(TextEditCommand.MoveLineEnd);
        Assert.Equal(20, m.Caret);
    }

    [Fact]
    public void EveryCommandHasANameTheKeymapBindsFoundAgainFromIt()
    {
        for (int i = 0; i < (int)TextEditCommand.Count; i++)
        {
            Assert.True(TextEditModel.FindCommand(
                TextEditModel.CommandName((TextEditCommand)i), out TextEditCommand found));

            Assert.Equal(i, (int)found);
        }

        Assert.False(TextEditModel.FindCommand("text.nonesuch", out TextEditCommand _));
    }

    [Fact]
    public void TextEditingKeysAreBoundInTheTextContextsMultilineKeysOnlyInATextArea()
    {
        Keymap keymap = new Keymap();
        TextEditingKeys.BindTextEditingKeys(keymap);
        KeyContextLayer field = new KeyContextLayer();
        field.Declare("textinput");
        KeyContextLayer area = new KeyContextLayer();
        area.Declare("textinput multiline");
        StringBuilder command = new StringBuilder();
        Assert.Equal(KeymapMatch.Matched, Match(keymap, "ctrl-shift-left", field, command));
        Assert.Equal(
            TextEditModel.CommandName(TextEditCommand.SelectWordLeft), command.ToString());

        _ = command.Clear();
        Assert.Equal(KeymapMatch.Matched, Match(keymap, "enter", field, command));
        Assert.Equal(TextEditingKeys.TextSubmitCommand, command.ToString());
        _ = command.Clear();
        Assert.Equal(KeymapMatch.Matched, Match(keymap, "enter", area, command));
        Assert.Equal(
            TextEditModel.CommandName(TextEditCommand.InsertNewline), command.ToString());

        // A field's up is navigation's.
        _ = command.Clear();
        Assert.Equal(KeymapMatch.None, Match(keymap, "up", field, command));
        Assert.Equal(KeymapMatch.Matched, Match(keymap, "up", area, command));
        KeyContextLayer elsewhere = new KeyContextLayer();
        elsewhere.Declare("menu");
        _ = command.Clear();
        Assert.Equal(KeymapMatch.None, Match(keymap, "left", elsewhere, command));
    }

    [Fact]
    public void TypingTheFilterRefusesWholeLeavesTheSelectionAsItWas()
    {
        TextEditModel digits = new TextEditModel
        {
            Filter = InputFilter.Digits(),
            Text = "12345",
        };

        digits.Select(new TextRange(1, 3));

        // Letters: none let in.
        Assert.False(digits.Insert("ab"));
        Assert.Equal("12345", digits.Text);
        Assert.Equal(1, digits.Selection.Start);
        Assert.Equal(3, digits.Selection.End);

        // Some let in: they replace it.
        Assert.True(digits.Insert("a9"));
        Assert.Equal("1945", digits.Text);
    }
}
