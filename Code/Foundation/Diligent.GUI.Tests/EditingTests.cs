using Xunit;

namespace Diligent.GUI.Tests;

/// The input filter and the undo stack. The undo stack's offsets are code units here, where the
/// Beef said bytes.
///
/// Ported from the Beef's EditingTests, all nine of its cases.
public class EditingTests
{
    [Fact]
    public void NoneAcceptsAll()
    {
        InputFilter filter = new InputFilter();
        Assert.True(filter.Accept('a'));
        Assert.True(filter.Accept('Z'));
        Assert.True(filter.Accept('5'));
        Assert.True(filter.Accept(' '));
        Assert.True(filter.Accept('!'));
    }

    [Fact]
    public void DigitsAcceptsOnlyDigits()
    {
        InputFilter filter = InputFilter.Digits();
        Assert.True(filter.Accept('0'));
        Assert.True(filter.Accept('5'));
        Assert.True(filter.Accept('9'));
        Assert.False(filter.Accept('a'));
        Assert.False(filter.Accept(' '));
        Assert.False(filter.Accept('.'));
    }

    [Fact]
    public void HexDigitsAcceptsHexChars()
    {
        InputFilter filter = InputFilter.HexDigits();
        Assert.True(filter.Accept('0'));
        Assert.True(filter.Accept('9'));
        Assert.True(filter.Accept('a'));
        Assert.True(filter.Accept('f'));
        Assert.True(filter.Accept('A'));
        Assert.True(filter.Accept('F'));
        Assert.False(filter.Accept('g'));
        Assert.False(filter.Accept('G'));
        Assert.False(filter.Accept(' '));
    }

    [Fact]
    public void CustomUsesDelegate()
    {
        InputFilter filter = new InputFilter();
        filter.SetCustomFilter(c => (c == 'x') || (c == 'y'));
        Assert.True(filter.Accept('x'));
        Assert.True(filter.Accept('y'));
        Assert.False(filter.Accept('z'));
        Assert.False(filter.Accept('a'));
    }

    [Fact]
    public void PushThenUndoRestoresThePushedSnapshot()
    {
        UndoStack stack = new UndoStack();
        Assert.False(stack.CanUndo);
        Assert.False(stack.CanRedo);

        stack.Push("a", 1, 1);
        Assert.True(stack.CanUndo);
        Assert.Equal(1, stack.UndoCount);

        UndoEntry entry = new UndoEntry();
        Assert.True(stack.Undo(new UndoEntry("ab", 2, 2), entry));
        Assert.Equal("a", entry.Text);
        Assert.Equal(1, entry.Caret);
        Assert.Equal(1, entry.Anchor);
        Assert.False(stack.CanUndo);

        // The "ab" state went onto redo.
        Assert.True(stack.CanRedo);
    }

    [Fact]
    public void RedoRestoresTheStateUndoneAway()
    {
        UndoStack stack = new UndoStack();
        stack.Push("a", 1, 1);
        UndoEntry undone = new UndoEntry();
        stack.Undo(new UndoEntry("ab", 2, 2), undone);

        UndoEntry redone = new UndoEntry();
        Assert.True(stack.Redo(undone, redone));
        Assert.Equal("ab", redone.Text);
        Assert.Equal(2, redone.Caret);
        Assert.Equal(2, redone.Anchor);
        Assert.True(stack.CanUndo);
        Assert.False(stack.CanRedo);
    }

    [Fact]
    public void PushClearsTheRedoStack()
    {
        UndoStack stack = new UndoStack();
        stack.Push("a", 1, 1);
        UndoEntry entry = new UndoEntry();
        stack.Undo(new UndoEntry("ab", 2, 2), entry);
        Assert.True(stack.CanRedo);

        stack.Push("new", 3, 3);

        // Redo cleared by the new push.
        Assert.False(stack.CanRedo);
    }

    [Fact]
    public void CapacityDropsTheOldestEntry()
    {
        UndoStack stack = new UndoStack
        {
            MaxEntries = 2,
        };
        Assert.Equal(2, stack.MaxEntries);

        stack.Push("one", 0, 0);
        stack.Push("two", 0, 0);

        // Drops "one".
        stack.Push("three", 0, 0);
        Assert.Equal(2, stack.UndoCount);

        UndoEntry entry = new UndoEntry();
        stack.Undo(new UndoEntry("cur", 0, 0), entry);
        Assert.Equal("three", entry.Text);

        UndoEntry again = new UndoEntry();
        stack.Undo(entry, again);

        // "one" is gone.
        Assert.Equal("two", again.Text);
        Assert.False(stack.CanUndo);
    }

    [Fact]
    public void UndoAndRedoOnEmptyStacksReturnFalse()
    {
        UndoStack stack = new UndoStack();
        UndoEntry entry = new UndoEntry();
        Assert.False(stack.Undo(new UndoEntry("x", 0, 0), entry));
        Assert.False(stack.Redo(new UndoEntry("x", 0, 0), entry));

        stack.Push("a", 0, 0);
        stack.Clear();
        Assert.False(stack.CanUndo);
        Assert.False(stack.CanRedo);
    }
}
