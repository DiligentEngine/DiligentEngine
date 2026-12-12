using Diligent.Core;
using Xunit;

namespace Diligent.Editor.Core.Tests;

/// The undo spine's semantics: execute, undo, redo; a failed execute dropped; the redo tail
/// truncated; same typed merge; groups atomic, coalescing and lockable; the change hook; and the
/// Simulate lock.
///
/// THE BEEF'S COMMANDS HELD AN `int32*` into a local. A C# command holds the Counter whose field it
/// adds to, which is the same aliasing without a pointer and lets a page own one as a field.
public sealed class EditorCommandStackTests
{
    [Fact]
    public void ExecuteUndoRedo()
    {
        EditorCommandStack stack = new EditorCommandStack();
        Counter value = new Counter();
        Assert.False(stack.CanUndo);
        Assert.False(stack.CanRedo);
        Assert.True(stack.Execute(new AddCommand(value, 5)));
        Assert.True(stack.Execute(new AddCommand(value, 3)));
        Assert.Equal(8, value.Value);
        Assert.True(stack.CanUndo);
        stack.Undo();
        Assert.Equal(5, value.Value);
        Assert.True(stack.CanRedo);
        stack.Undo();
        Assert.Equal(0, value.Value);
        Assert.False(stack.CanUndo);
        stack.Redo();
        Assert.Equal(5, value.Value);
        stack.Redo();
        Assert.Equal(8, value.Value);
        Assert.False(stack.CanRedo);
    }

    [Fact]
    public void AFailedExecuteIsDroppedNotPushed()
    {
        EditorCommandStack stack = new EditorCommandStack();
        Counter value = new Counter();
        Assert.True(stack.Execute(new AddCommand(value, 1)));
        Assert.False(stack.Execute(new FailCommand()));

        // Only the add.
        Assert.Equal(1, stack.Count);
        stack.Undo();
        Assert.Equal(0, value.Value);
    }

    [Fact]
    public void ANewCommandTruncatesTheRedoTail()
    {
        EditorCommandStack stack = new EditorCommandStack();
        Counter value = new Counter();
        Assert.True(stack.Execute(new AddCommand(value, 1)));
        Assert.True(stack.Execute(new AddCommand(value, 2)));
        stack.Undo();
        Assert.True(stack.CanRedo);

        // Truncates the +2 redo entry.
        Assert.True(stack.Execute(new AddCommand(value, 10)));
        Assert.Equal(11, value.Value);
        Assert.False(stack.CanRedo);
        stack.Undo();
        stack.Undo();
        Assert.Equal(0, value.Value);
        Assert.False(stack.CanUndo);
    }

    [Fact]
    public void SameTypedMergeCoalescesADragIntoOneEntry()
    {
        EditorCommandStack stack = new EditorCommandStack();
        Counter value = new Counter();
        Assert.True(stack.Execute(new AddCommand(value, 1, true)));
        Assert.True(stack.Execute(new AddCommand(value, 2, true)));
        Assert.True(stack.Execute(new AddCommand(value, 3, true)));

        // The merged command re-applies the newest value.
        Assert.Equal(3, value.Value);
        Assert.Equal(1, stack.Count);
        stack.Undo();
        Assert.Equal(0, value.Value);
        Assert.False(stack.CanUndo);
        stack.Redo();
        Assert.Equal(3, value.Value);
    }

    [Fact]
    public void NonMergeableCommandsDoNotMerge()
    {
        EditorCommandStack stack = new EditorCommandStack();
        Counter value = new Counter();
        Assert.True(stack.Execute(new AddCommand(value, 1)));
        Assert.True(stack.Execute(new AddCommand(value, 2)));
        Assert.Equal(2, stack.Count);
    }

    [Fact]
    public void GroupsUndoAndRedoAtomically()
    {
        EditorCommandStack stack = new EditorCommandStack();
        Counter value = new Counter();
        stack.BeginGroup("spawn");
        Assert.True(stack.Execute(new AddCommand(value, 1)));
        Assert.True(stack.Execute(new AddCommand(value, 2)));

        // Unavailable inside an open group.
        Assert.False(stack.CanUndo);
        stack.EndGroup();
        Assert.Equal(3, value.Value);
        stack.Undo();
        Assert.Equal(0, value.Value);
        Assert.False(stack.CanUndo);
        stack.Redo();
        Assert.Equal(3, value.Value);
        Assert.False(stack.CanRedo);
    }

    [Fact]
    public void ConsecutiveSameTypedGroupsCoalesce()
    {
        EditorCommandStack stack = new EditorCommandStack();
        Counter value = new Counter();
        stack.BeginGroup("move");
        Assert.True(stack.Execute(new AddCommand(value, 1)));
        stack.EndGroup();
        stack.BeginGroup("move");
        Assert.True(stack.Execute(new AddCommand(value, 2)));
        stack.EndGroup();
        Assert.Equal(3, value.Value);
        stack.Undo();

        // ONE undo reverts both.
        Assert.Equal(0, value.Value);
        Assert.False(stack.CanUndo);
    }

    [Fact]
    public void AnEmptyGroupLeavesNoUndoStep()
    {
        EditorCommandStack stack = new EditorCommandStack();
        Counter value = new Counter();
        int changes = 0;
        stack.OnChanged = () => changes++;

        stack.BeginGroup("mcp");

        // Nothing inside.
        stack.EndGroup();
        Assert.Equal(0, stack.Count);
        Assert.False(stack.CanUndo);

        // Nobody told: nothing changed.
        Assert.Equal(0, changes);

        // A group whose only command was refused is empty too; the step before it stands alone.
        Assert.True(stack.Execute(new AddCommand(value, 5)));
        int countBefore = stack.Count;
        stack.BeginGroup("mcp");
        Assert.False(stack.Execute(new FailCommand()));
        stack.EndGroup();
        Assert.Equal(countBefore, stack.Count);
        Assert.Equal(0, stack.UndoIndex);
        stack.Undo();
        Assert.Equal(0, value.Value);
        Assert.False(stack.CanUndo);
    }

    [Fact]
    public void LockGroupPreventsCoalescing()
    {
        EditorCommandStack stack = new EditorCommandStack();
        Counter value = new Counter();
        stack.BeginGroup("move");
        Assert.True(stack.Execute(new AddCommand(value, 1)));
        stack.EndGroup();
        stack.LockGroup();
        stack.BeginGroup("move");
        Assert.True(stack.Execute(new AddCommand(value, 2)));
        stack.EndGroup();
        Assert.Equal(3, value.Value);
        stack.Undo();

        // Only the second group reverted.
        Assert.Equal(1, value.Value);
        stack.Undo();
        Assert.Equal(0, value.Value);
    }

    [Fact]
    public void DifferentTypedGroupsDoNotCoalesce()
    {
        EditorCommandStack stack = new EditorCommandStack();
        Counter value = new Counter();
        stack.BeginGroup("move");
        Assert.True(stack.Execute(new AddCommand(value, 1)));
        stack.EndGroup();
        stack.BeginGroup("rotate");
        Assert.True(stack.Execute(new AddCommand(value, 2)));
        stack.EndGroup();
        stack.Undo();
        Assert.Equal(1, value.Value);
        stack.Undo();
        Assert.Equal(0, value.Value);
    }

    [Fact]
    public void AnEmptyGroupRoundTripsUndoAndRedo()
    {
        EditorCommandStack stack = new EditorCommandStack();
        Counter value = new Counter();

        // The play mode fence pattern: an empty group as a stack marker.
        stack.BeginGroup("fence");
        stack.EndGroup();
        Assert.True(stack.Execute(new AddCommand(value, 1)));
        stack.Undo();
        Assert.Equal(0, value.Value);
        stack.Undo();
        Assert.False(stack.CanUndo);
        stack.Redo();
        stack.Redo();
        Assert.Equal(1, value.Value);
    }

    [Fact]
    public void OnChangedFiresOnMutations()
    {
        EditorCommandStack stack = new EditorCommandStack();
        Counter value = new Counter();
        int changes = 0;
        stack.OnChanged = () => changes++;
        Assert.True(stack.Execute(new AddCommand(value, 1)));
        Assert.Equal(1, changes);
        stack.Undo();
        Assert.Equal(2, changes);
        stack.Redo();
        Assert.Equal(3, changes);
        stack.Clear();
        Assert.Equal(4, changes);
        Assert.Equal(0, stack.Count);
        Assert.False(stack.CanUndo);
    }

    [Fact]
    public void ALockedStackRefusesExecuteUndoAndRedo()
    {
        EditorCommandStack stack = new EditorCommandStack();
        Counter value = new Counter();
        Assert.True(stack.Execute(new SetCommand(value, 1)));
        Assert.Equal(1, value.Value);
        stack.IsLocked = true;

        // Refused while locked.
        Assert.False(stack.Execute(new SetCommand(value, 2)));
        Assert.Equal(1, value.Value);
        stack.Undo();

        // Undo refused while locked.
        Assert.Equal(1, value.Value);
        stack.IsLocked = false;
        stack.Undo();
        Assert.Equal(0, value.Value);
        stack.Redo();
        Assert.Equal(1, value.Value);
        stack.IsLocked = true;
        stack.Redo();
        stack.Undo();

        // Neither moves while locked.
        Assert.Equal(1, value.Value);
    }

    [Fact]
    public void TheSavedPointFollowsUndoAndRedo()
    {
        EditorCommandStack stack = new EditorCommandStack();
        Counter value = new Counter();

        // An empty history is what was loaded.
        Assert.True(stack.IsAtSaved);

        Assert.True(stack.Execute(new AddCommand(value, 1)));
        Assert.True(stack.Execute(new AddCommand(value, 2)));
        Assert.False(stack.IsAtSaved);
        stack.MarkSaved();
        Assert.True(stack.IsAtSaved);

        Assert.True(stack.Execute(new AddCommand(value, 4)));
        Assert.False(stack.IsAtSaved);
        stack.Undo();

        // Undone back to what the file holds.
        Assert.True(stack.IsAtSaved);
        stack.Undo();
        Assert.False(stack.IsAtSaved);
        Assert.Equal(1, value.Value);

        // Past the save: going back to it redoes.
        Assert.True(stack.ReturnToSaved());
        Assert.Equal(3, value.Value);
        Assert.True(stack.IsAtSaved);

        // After the save: going back to it undoes.
        stack.Redo();
        Assert.Equal(7, value.Value);
        Assert.True(stack.ReturnToSaved());
        Assert.Equal(3, value.Value);

        // Dropping the history keeps the point saved when it was.
        stack.Clear();
        Assert.True(stack.IsAtSaved);
        Assert.True(stack.Execute(new AddCommand(value, 1)));
        stack.Clear();

        // The history is gone, and the change it made is not saved.
        Assert.False(stack.IsAtSaved);
    }

    [Fact]
    public void AStepBelowTheSaveRemovesTheSaveFromTheHistory()
    {
        EditorCommandStack stack = new EditorCommandStack();
        Counter value = new Counter();
        Assert.True(stack.Execute(new AddCommand(value, 1)));
        Assert.True(stack.Execute(new AddCommand(value, 2)));

        // Value 3, two steps.
        stack.MarkSaved();
        stack.Undo();
        stack.Undo();

        // The saved step is dropped.
        Assert.True(stack.Execute(new AddCommand(value, 10)));

        // Two steps long again.
        Assert.True(stack.Execute(new AddCommand(value, 20)));
        Assert.Equal(30, value.Value);

        // At the saved position, not the saved state.
        Assert.False(stack.IsAtSaved);
        Assert.False(stack.ReturnToSaved());

        // Nothing changed.
        Assert.Equal(30, value.Value);
    }

    [Fact]
    public void AStepMergedIntoTheSavedOneRemovesTheSaveAndDropsTheRedoTail()
    {
        EditorCommandStack stack = new EditorCommandStack();
        Counter value = new Counter();
        Assert.True(stack.Execute(new AddCommand(value, 1, true)));
        stack.MarkSaved();

        // A drag continuing into the saved step.
        Assert.True(stack.Execute(new AddCommand(value, 5, true)));
        Assert.Equal(1, stack.Count);
        Assert.False(stack.IsAtSaved);
        Assert.False(stack.ReturnToSaved());

        // A merge is a new step: what was undone before it no longer follows.
        EditorCommandStack other = new EditorCommandStack();
        Counter n = new Counter();
        Assert.True(other.Execute(new AddCommand(n, 1, true)));
        Assert.True(other.Execute(new AddCommand(n, 100)));
        other.Undo();
        Assert.True(other.Execute(new AddCommand(n, 2, true)));
        Assert.False(other.CanRedo);
        Assert.Equal(2, n.Value);
    }

    [Fact]
    public void AGroupReopenedOverTheSaveOrASaveInsideAGroupIsNoSavedPoint()
    {
        EditorCommandStack stack = new EditorCommandStack();
        Counter value = new Counter();
        stack.BeginGroup("drag");
        Assert.True(stack.Execute(new AddCommand(value, 1)));
        stack.EndGroup();
        stack.MarkSaved();

        // Coalesces: the saved end marker is reopened.
        stack.BeginGroup("drag");
        Assert.True(stack.Execute(new AddCommand(value, 1)));
        stack.EndGroup();
        Assert.False(stack.IsAtSaved);
        Assert.False(stack.ReturnToSaved());

        EditorCommandStack inside = new EditorCommandStack();
        inside.BeginGroup("drag");
        Assert.True(inside.Execute(new AddCommand(value, 1)));

        // No undo or redo lands mid-group.
        inside.MarkSaved();
        Assert.False(inside.IsAtSaved);
        inside.EndGroup();
        Assert.False(inside.ReturnToSaved());
    }

    [Fact]
    public void ALockedStackDoesNotGoBackToTheSave()
    {
        EditorCommandStack stack = new EditorCommandStack();
        Counter value = new Counter();
        stack.MarkSaved();
        Assert.True(stack.Execute(new AddCommand(value, 1)));
        stack.IsLocked = true;
        Assert.False(stack.CanUndo);
        Assert.False(stack.CanRedo);
        Assert.False(stack.ReturnToSaved());
        Assert.Equal(1, value.Value);
    }

    [Fact]
    public void DiscardGoesBackToTheLastSaveNotPastIt()
    {
        NumberPage page = new NumberPage();
        Assert.True(page.Commands.Execute(new AddCommand(page.Number, 1)));
        Assert.True(page.Save().IsOk);
        Assert.True(page.Commands.Execute(new AddCommand(page.Number, 2)));
        Assert.True(page.IsDirty);

        Assert.True(page.DiscardChanges());

        // The saved step stays applied.
        Assert.Equal(1, page.Number.Value);
        Assert.False(page.IsDirty);

        // The history reached the save.
        Assert.Equal(0, page.Reloads);

        // Undone past the save, Discard redoes back to it.
        Assert.True(page.Commands.Execute(new AddCommand(page.Number, 4)));
        Assert.True(page.Save().IsOk);
        page.Commands.Undo();
        Assert.Equal(1, page.Number.Value);
        Assert.True(page.IsDirty);
        Assert.True(page.DiscardChanges());
        Assert.Equal(5, page.Number.Value);
        Assert.False(page.IsDirty);
    }

    [Fact]
    public void UndoingBackToTheSaveMakesThePageClean()
    {
        NumberPage page = new NumberPage();
        Assert.True(page.Commands.Execute(new AddCommand(page.Number, 1)));
        Assert.True(page.IsDirty);
        page.Commands.Undo();
        Assert.False(page.IsDirty);

        // A change outside the history keeps it unsaved.
        page.MarkDirty();
        Assert.True(page.IsDirty);
    }

    [Fact]
    public void DiscardReadsTheFileAgainWhenTheHistoryDoesNotReachTheSave()
    {
        NumberPage page = new NumberPage();
        Assert.True(page.Commands.Execute(new AddCommand(page.Number, 1)));
        Assert.True(page.Save().IsOk);
        page.Commands.Undo();

        // Drops the saved step.
        Assert.True(page.Commands.Execute(new AddCommand(page.Number, 7)));
        Assert.True(page.DiscardChanges());
        Assert.Equal(1, page.Reloads);
        Assert.Equal(1, page.Number.Value);
        Assert.False(page.IsDirty);

        // A change made outside the history is undone only by reading the file.
        page.Number.Value = 9;
        page.MarkDirty();
        Assert.True(page.DiscardChanges());
        Assert.Equal(2, page.Reloads);
        Assert.Equal(1, page.Number.Value);

        // A file that does not read keeps the edits, and says so.
        page.Readable = false;
        page.Number.Value = 9;
        page.MarkDirty();
        Assert.False(page.DiscardChanges());
        Assert.Equal(9, page.Number.Value);
        Assert.True(page.IsDirty);
    }

    /// Discard on a locked history (Simulate) returns at once and keeps the edits; it looped on
    /// CanUndo while Undo refused.
    [Fact]
    public void DiscardOnALockedHistoryReturnsAtOnceAndKeepsTheEdits()
    {
        NumberPage page = new NumberPage();
        Assert.True(page.Commands.Execute(new AddCommand(page.Number, 1)));
        page.Commands.IsLocked = true;
        Assert.False(page.DiscardChanges());
        Assert.Equal(1, page.Number.Value);
        Assert.True(page.IsDirty);
        Assert.Equal(0, page.Reloads);
    }

    /// The number the commands below add to, so they alias one value as the Beef's pointers did.
    private sealed class Counter
    {
        public int Value;
    }

    /// Adds a delta to a shared counter; merges by adopting the newer delta.
    private sealed class AddCommand : EditorCommand
    {
        private readonly Counter m_target;
        private readonly bool m_mergeable;
        private int m_delta;
        private int m_applied;

        public AddCommand(Counter target, int delta, bool mergeable = false)
        {
            m_target = target;
            m_delta = delta;
            m_mergeable = mergeable;
        }

        public override string TypeId => "add";

        public override bool Execute()
        {
            // A merged re-execution first reverts what it applied before.
            if (m_applied != 0)
            {
                m_target.Value -= m_applied;
            }

            m_target.Value += m_delta;
            m_applied = m_delta;
            return true;
        }

        public override void Undo()
        {
            m_target.Value -= m_applied;
            m_applied = 0;
        }

        public override bool MergeInto(EditorCommand previous)
        {
            if (!m_mergeable || (previous is not AddCommand prev))
            {
                return false;
            }

            if (!prev.m_mergeable || (prev.m_target != m_target))
            {
                return false;
            }

            // Absorbed: the previous command now applies the NEW value.
            prev.m_delta = m_delta;
            return true;
        }
    }

    private sealed class FailCommand : EditorCommand
    {
        public override string TypeId => "fail";

        public override bool Execute() => false;

        public override void Undo()
        {
        }
    }

    private sealed class SetCommand : EditorCommand
    {
        private readonly Counter m_slot;
        private readonly int m_to;
        private int m_from;

        public SetCommand(Counter slot, int to)
        {
            m_slot = slot;
            m_to = to;
        }

        public override string TypeId => "test.set";

        public override bool Execute()
        {
            m_from = m_slot.Value;
            m_slot.Value = m_to;
            return true;
        }

        public override void Undo() => m_slot.Value = m_from;
    }

    /// A page over one number: its "file" holds `Stored`, and reading it again can be refused.
    private sealed class NumberPage : EditorPage
    {
        public Counter Number { get; } = new Counter();

        public int Stored { get; private set; }

        public int Reloads { get; private set; }

        public bool Readable { get; set; } = true;

        public override string Title => "number";

        public override Result Save()
        {
            Stored = Number.Value;
            ClearDirty();
            return Result.Ok;
        }

        public override bool ReloadFromSource()
        {
            Reloads++;
            if (!Readable)
            {
                return false;
            }

            Number.Value = Stored;
            Commands.Clear();
            ClearDirty();
            return true;
        }
    }
}
