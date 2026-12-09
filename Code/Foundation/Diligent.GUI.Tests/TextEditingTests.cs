using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Fonts;
using Xunit;

namespace Diligent.GUI.Tests;

/// A view's lines for the model, recording what it was asked: every line is offsets 2 to 6, a move
/// goes ten a line, and a goal not yet set becomes 5.
internal sealed class FakeTextLines : ITextLines
{
    public int LastLines { get; set; }

    public float LastGoal { get; set; }

    public int LinesPerPage => 3;

    public TextRange LineAt(int offset) => new TextRange(2, 6);

    public int OffsetByLines(int offset, int lines, ref float goalX)
    {
        LastLines = lines;
        if (goalX < 0.0f)
        {
            goalX = 5.0f;
        }

        LastGoal = goalX;
        return offset + (lines * 10);
    }
}

/// What the text slice does that its other ported tests leave unchecked: mnemonics and the case
/// folding type-ahead matches by, a font-family list's families, runs merging and collapsing across
/// runs, a mnemonic's underline and a rich text's link through Text, a font without a shaper taking
/// no ellipsis, a view's lines driving the model, and the model's version and the undo stack's
/// floor.
///
/// Ported from the Beef's TextEditingTests, all nine of its cases.
public class TextEditingTests
{
    private static CachedFont Mock() => new CachedFont(new MockFont(), null!);

    [Fact]
    public void AMnemonicMarksItsFirstLetterAndADoubledAmpersandIsOne()
    {
        Mnemonic m = new Mnemonic();
        Mnemonics.Parse("&File", m);
        Assert.Equal("File", m.Shown);
        Assert.Equal('f', (char)m.Key);
        Assert.Equal(0, m.Start);
        Assert.Equal(1, m.End);

        Mnemonics.Parse("Fish && &Chips", m);
        Assert.Equal("Fish & Chips", m.Shown);
        Assert.Equal('c', (char)m.Key);
        Assert.Equal(7, m.Start);
        Assert.Equal(8, m.End);

        // Only the first marks; the second ampersand is shown.
        Mnemonics.Parse("&A&B", m);
        Assert.Equal("A&B", m.Shown);
        Assert.Equal('a', (char)m.Key);

        // A trailing ampersand marks nothing.
        Mnemonics.Parse("x&", m);
        Assert.Equal("x&", m.Shown);
        Assert.Equal(0u, m.Key);
    }

    [Fact]
    public void TypeAheadFoldsLatinGreekAndCyrillicCase()
    {
        // A with diaeresis.
        Assert.Equal(0xE4u, Mnemonics.SimpleLowerCase(0xC4));

        // The multiplication sign is no letter.
        Assert.Equal(0xD7u, Mnemonics.SimpleLowerCase(0xD7));

        // Omega, then Zhe and Io.
        Assert.Equal(0x3C9u, Mnemonics.SimpleLowerCase(0x3A9));
        Assert.Equal(0x436u, Mnemonics.SimpleLowerCase(0x416));
        Assert.Equal(0x451u, Mnemonics.SimpleLowerCase(0x401));

        // A with macron, upper case even.
        Assert.Equal(0x101u, Mnemonics.SimpleLowerCase(0x100));

        // L with acute, upper case odd.
        Assert.Equal(0x13Au, Mnemonics.SimpleLowerCase(0x139));

        // I with dot above stays, and Y with diaeresis folds out of the block.
        Assert.Equal(0x130u, Mnemonics.SimpleLowerCase(0x130));
        Assert.Equal(0xFFu, Mnemonics.SimpleLowerCase(0x178));

        Assert.True(Mnemonics.StartsWithIgnoringCase("Ärger", "äR"));
        Assert.False(Mnemonics.StartsWithIgnoringCase("ab", "abc"));
        Assert.True(Mnemonics.StartsWithIgnoringCase("anything", string.Empty));
    }

    [Fact]
    public void AFontFamilyListSplitsAtCommasItsQuotesAndSpacesTakenOff()
    {
        // EachFamily fills a list where the Beef called a delegate per family: the same families,
        // in the same order, without a closure per call.
        List<string> families = [];
        TextLayout.EachFamily("\"Roboto\", 'Noto Sans Arabic', sans-serif, , ", families);

        Assert.Equal(3, families.Count);
        Assert.Equal("Roboto", families[0]);
        Assert.Equal("Noto Sans Arabic", families[1]);
        Assert.Equal("sans-serif", families[2]);
    }

    [Fact]
    public void AlikeRunsMergeAndSpacesCollapseAcrossRuns()
    {
        TextDocument doc = new TextDocument();
        TextMarkup.Parse("[b]a[/b][b]b[/b]", doc);

        // The same style: one run.
        TextRun merged = Assert.Single(doc.Runs);
        Assert.Equal("ab", merged.Text);
        Assert.True(merged.Bold);
        Assert.False(merged.IsPlain);

        TextMarkup.Parse("plain", doc);
        Assert.True(doc.Runs[0].IsPlain);

        Text t = new Text(string.Empty, Mock());
        t.SetMarkup("a [b] b[/b]  ");
        Assert.True(t.IsRich);

        // The bold run's leading space joins the one before it; the ones at the end go.
        Assert.Equal("a b", t.PlainText);
        Assert.Equal(2, t.Document.Runs.Count);
        Assert.Equal("b", t.Document.Runs[1].Text);
    }

    [Fact]
    public void AMnemonicsUnderlineIsARunOfItsOwnUnderTheLetter()
    {
        // Six pixels a code unit, ascent 10 at pixel height 10.
        Text t = new Text("File", Mock());
        t.SetUnderline(0, 1);

        Assert.Equal(2, t.Document.Runs.Count);
        Assert.True(t.Document.Runs[0].Underline);
        Assert.Equal("F", t.Document.Runs[0].Text);
        Assert.False(t.Document.Runs[1].Underline);
        Assert.Equal("File", t.PlainText);

        Rect bounds = new Rect(0.0f, 0.0f, 100.0f, 20.0f);
        TextLayout layout = t.LayoutFor(bounds);
        LaidOutBox underline = Assert.Single(layout.Underlines);
        Rectangle line = underline.Rect;
        Assert.True(TextFixtures.Near(line.X, 0.0f));
        Assert.True(TextFixtures.Near(line.Width, 6.0f));

        // The derived decoration: 0.12 of the pixel height below the baseline, a pixel thick.
        Assert.True(TextFixtures.Near(line.Y, 10.0f + 1.2f));
        Assert.True(TextFixtures.Near(line.Height, 1.0f));
        Assert.True(TextFixtures.Near(t.FirstBaseline(bounds), 10.0f));
    }

    [Fact]
    public void ARichTextReportsTheLinkUnderAPoint()
    {
        Text t = new Text(string.Empty, Mock());
        t.SetMarkup("go [link=door]open[/link]");
        Rect bounds = new Rect(10.0f, 0.0f, 400.0f, 40.0f);

        // "go " is 18px from the bounds' left, "open" the 24px after it, the line 12px tall.
        Assert.Equal("door", t.LinkAt(bounds, new Float2(10.0f + 20.0f, 5.0f)));
        Assert.Empty(t.LinkAt(bounds, new Float2(10.0f + 1.0f, 5.0f)));

        // Past its end.
        Assert.Empty(t.LinkAt(bounds, new Float2(10.0f + 43.0f, 5.0f)));

        // Plain text has none.
        t.SetString("go open");
        Assert.Empty(t.LinkAt(bounds, new Float2(10.0f + 20.0f, 5.0f)));
    }

    [Fact]
    public void AFontWithoutAShaperTakesNoEllipsis()
    {
        Text t = new Text("Hello", Mock())
        {
            Overflow = TextOverflow.Ellipsis,
        };

        TextLayout layout = t.LayoutFor(new Rect(0.0f, 0.0f, 12.0f, 20.0f));
        Assert.Single(layout.Lines);
        Assert.False(layout.Lines[0].Ellipsized);
        Assert.True(TextFixtures.Near(layout.Width, 30.0f));
        foreach (LaidOutGlyphs run in layout.GlyphRuns)
        {
            Assert.True(run.Unshaped);
            Assert.True(run.Run >= 0);
        }

        // Its glyphs still place carets, a character each.
        Assert.True(TextFixtures.Near(layout.CaretX(2), 12.0f));
        Assert.Equal(2, layout.OffsetAt(new Float2(13.0f, 5.0f)));
    }

    [Fact]
    public void AViewsLinesDriveVerticalMovesAndHomeAndEnd()
    {
        FakeTextLines lines = new FakeTextLines();
        TextEditModel m = new TextEditModel
        {
            Text = "0123456789012345678901234567890123456789",
        };
        m.SetCaret(0);
        m.SetLines(lines);

        // A single line has no vertical moves.
        Assert.False(m.Run(TextEditCommand.MoveDown));

        m.Multiline = true;
        Assert.True(m.Run(TextEditCommand.MovePageDown));

        // A page is the view's.
        Assert.Equal(3, lines.LastLines);
        Assert.Equal(30, m.Caret);
        Assert.True(TextFixtures.Near(lines.LastGoal, 5.0f));

        Assert.True(m.Run(TextEditCommand.SelectUp));
        Assert.Equal(-1, lines.LastLines);

        // The goal kept from the move before.
        Assert.True(TextFixtures.Near(lines.LastGoal, 5.0f));
        Assert.Equal(20, m.Caret);
        Assert.Equal(30, m.Anchor);

        Assert.True(m.Run(TextEditCommand.MoveLineStart));

        // The view's line, not the text's.
        Assert.Equal(2, m.Caret);

        Assert.True(m.Run(TextEditCommand.SelectLineEnd));
        Assert.Equal(2, m.Anchor);
        Assert.Equal(6, m.Caret);

        // With a selection: the selection goes.
        Assert.True(m.Run(TextEditCommand.DeleteToLineStart));
        Assert.Equal("016789012345678901234567890123456789", m.Text);
        Assert.Equal(2, m.Caret);
    }

    [Fact]
    public void TheVersionCountsChangesAndTheUndoStackKeepsOneEntryAtLeast()
    {
        TextEditModel m = new TextEditModel();
        ulong start = m.Version;
        m.Text = "ab";
        Assert.Equal(start + 1, m.Version);

        // A move changes nothing.
        m.Run(TextEditCommand.MoveLeft);
        Assert.Equal(start + 1, m.Version);

        m.Insert("x");
        Assert.Equal(start + 2, m.Version);

        m.ReadOnly = true;
        Assert.False(m.Insert("y"));

        // Read-only: no history either.
        Assert.False(m.Run(TextEditCommand.Undo));
        Assert.False(m.Run(TextEditCommand.Paste, new TestClipboard()));
        Assert.Equal(start + 2, m.Version);

        UndoStack stack = new UndoStack
        {
            MaxEntries = 0,
        };
        Assert.Equal(1, stack.MaxEntries);
        stack.Push("one", 0, 0);
        stack.Push("two", 0, 0);
        Assert.Equal(1, stack.UndoCount);
    }

    /// Not the Beef's. Its name table was sized by the command count, so ITS COMPILER refused a
    /// command without a name; a C# collection expression carries no such bound, and a command
    /// added without one would read past the end instead. This is that check moved from the
    /// compiler to the tests, as the style slot table's was: every command names itself, no two
    /// share a name, and every name finds its way back.
    [Fact]
    public void EveryCommandHasAName()
    {
        HashSet<string> seen = [];
        for (int i = 0; i < (int)TextEditCommand.Count; i++)
        {
            TextEditCommand command = (TextEditCommand)i;
            string name = TextEditModel.CommandName(command);

            Assert.False(string.IsNullOrEmpty(name));
            Assert.StartsWith("text.", name, StringComparison.Ordinal);
            Assert.True(seen.Add(name), $"two commands share the name {name}");

            Assert.True(TextEditModel.FindCommand(name, out TextEditCommand found));
            Assert.Equal(command, found);
        }

        Assert.Equal((int)TextEditCommand.Count, seen.Count);
        Assert.False(TextEditModel.FindCommand("text.not-a-command", out _));
    }
}
