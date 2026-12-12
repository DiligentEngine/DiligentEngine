using System;
using System.Collections.Generic;

namespace Diligent.Editor.Core;

/// The editor's undo and redo spine:
///
/// - a failed Execute is DROPPED, never pushed;
/// - a command merges into a same typed stack top, so a drag coalesces into one entry;
/// - BeginGroup/EndGroup transactions undo and redo atomically, and consecutive same typed groups
///   coalesce unless the earlier one was locked, so "create entity + add component" stays apart
///   from the next identical action.
///
/// Each editor page owns its own stack; the context routes Edit &gt; Undo and Redo to the active
/// page's. Not thread safe: the editor's main thread only.
public sealed class EditorCommandStack
{
    private const string BeginGroupType = "__begin_group";

    private const string EndGroupType = "__end_group";

    /// A saved point no undo or redo reaches any more.
    private const int SavedLost = -2;

    private readonly List<EditorCommand> m_stack = [];

    /// The index of the last executed, undoable, entry.
    private int m_undoIndex = -1;

    private bool m_inGroup;
    private string m_groupType = string.Empty;

    /// m_undoIndex when last saved, or SavedLost.
    private int m_savedIndex = -1;

    /// Fired after any change (execute, undo, redo, clear): the dirty tracking and refresh hook.
    public Action? OnChanged { get; set; }

    /// While locked, the editor's Simulate mode, Execute, Undo and Redo refuse: runtime mutations
    /// do not belong on the edit history, and undoing into entities the simulation replaced, or the
    /// stop restore recreated, is a guid minefield.
    public bool IsLocked { get; set; }

    /// Entry count including the group markers, for diagnostics and tests.
    public int Count => m_stack.Count;

    public int UndoIndex => m_undoIndex;

    /// Undo and Redo refuse while locked, so neither is offered then.
    public bool CanUndo => !IsLocked && !m_inGroup && (m_undoIndex >= 0);

    public bool CanRedo => !IsLocked && !m_inGroup && ((m_undoIndex + 1) < m_stack.Count);

    /// Whether the history is at the point last marked saved.
    public bool IsAtSaved => m_undoIndex == m_savedIndex;

    /// Executes and pushes `command`. False, the stack untouched, when Execute failed. May merge
    /// into the current top instead of pushing.
    public bool Execute(EditorCommand command)
    {
        if ((command == null) || IsLocked)
        {
            return false;
        }

        // A same typed merge against the undo top; the markers never match a real TypeId.
        if (m_undoIndex >= 0)
        {
            EditorCommand top = m_stack[m_undoIndex];
            if ((top.TypeId == command.TypeId) && command.MergeInto(top))
            {
                // A merge is a new step, as a push is: what was undone no longer follows it.
                TruncateRedo();

                // The saved step now holds more than was saved.
                if (m_savedIndex == m_undoIndex)
                {
                    m_savedIndex = SavedLost;
                }

                if (!top.Execute())
                {
                    throw new InvalidOperationException(
                        "re-executing a merged command must not fail");
                }

                Notify();
                return true;
            }
        }

        if (!command.Execute())
        {
            return false;
        }

        TruncateRedo();
        m_stack.Add(command);
        m_undoIndex++;
        Notify();
        return true;
    }

    public void Undo()
    {
        if (!CanUndo)
        {
            return;
        }

        int i = m_undoIndex;
        if (m_stack[i].TypeId == EndGroupType)
        {
            // The whole group: every real command back to the begin marker.
            i--;
            while ((i >= 0) && (m_stack[i].TypeId != BeginGroupType))
            {
                m_stack[i].Undo();
                i--;
            }

            if (i < 0)
            {
                throw new InvalidOperationException("unbalanced group markers");
            }

            m_undoIndex = i - 1;
        }
        else
        {
            m_stack[i].Undo();
            m_undoIndex = i - 1;
        }

        Notify();
    }

    public void Redo()
    {
        if (!CanRedo)
        {
            return;
        }

        int i = m_undoIndex + 1;
        if (m_stack[i].TypeId == BeginGroupType)
        {
            // The whole group forward to the end marker.
            i++;
            while ((i < m_stack.Count) && (m_stack[i].TypeId != EndGroupType))
            {
                Replay(m_stack[i]);
                i++;
            }

            if (i >= m_stack.Count)
            {
                throw new InvalidOperationException("unbalanced group markers");
            }

            m_undoIndex = i;
        }
        else
        {
            Replay(m_stack[i]);
            m_undoIndex = i;
        }

        Notify();
    }

    /// Opens a transaction: commands executed until EndGroup undo and redo as one unit. Consecutive
    /// groups of the same type coalesce, the previous group reopened, unless the previous one was
    /// locked. No nesting.
    public void BeginGroup(string groupType)
    {
        if (m_inGroup)
        {
            throw new InvalidOperationException("no nested groups");
        }

        TruncateRedo();

        // Coalesce: an unlocked end marker of the same group type on top is popped, so the new
        // commands append inside that group; its begin marker stays.
        if ((m_undoIndex >= 0) && (m_stack[m_undoIndex] is EndGroupCommand end)
            && !end.Locked && (end.GroupType == groupType))
        {
            // The saved point ends a group this one reopens: it falls inside a group.
            if (m_savedIndex == m_undoIndex)
            {
                m_savedIndex = SavedLost;
            }

            m_stack.RemoveAt(m_stack.Count - 1);
            m_undoIndex--;
            m_inGroup = true;
            m_groupType = groupType;
            return;
        }

        m_stack.Add(new BeginGroupCommand(groupType));
        m_undoIndex++;
        m_inGroup = true;
        m_groupType = groupType;
    }

    public void EndGroup()
    {
        if (!m_inGroup)
        {
            throw new InvalidOperationException("EndGroup without BeginGroup");
        }

        m_inGroup = false;

        // Nothing ran inside: no undo step for the user to hit and see nothing happen. The begin
        // marker goes (it is the undo top), and nobody is notified - nothing changed.
        if ((m_undoIndex >= 0) && (m_stack[m_undoIndex].TypeId == BeginGroupType))
        {
            m_stack.RemoveAt(m_stack.Count - 1);
            m_undoIndex--;
            return;
        }

        m_stack.Add(new EndGroupCommand(m_groupType));
        m_undoIndex++;
        Notify();
    }

    /// Keeps the most recent group from coalescing with the next same typed one.
    public void LockGroup()
    {
        for (int i = m_undoIndex; i >= 0; i--)
        {
            if (m_stack[i] is EndGroupCommand end)
            {
                end.Locked = true;
                return;
            }
        }
    }

    /// Drops the history. The point it was at stays the saved one when it was saved.
    public void Clear()
    {
        if (m_inGroup)
        {
            throw new InvalidOperationException("Clear inside a group");
        }

        m_savedIndex = IsAtSaved ? -1 : SavedLost;
        m_stack.Clear();
        m_undoIndex = -1;
        Notify();
    }

    /// The history's current point is what the file holds (after a save or a load). Taken inside an
    /// open group, the point is one no undo or redo lands on, so none counts.
    public void MarkSaved() => m_savedIndex = m_inGroup ? SavedLost : m_undoIndex;

    /// Undoes or redoes to the point last marked saved. False, with nothing changed, when the stack
    /// is locked or in a group, or when the history no longer holds that point: a step merged into
    /// the saved one, or the steps after it were dropped by a new step taken below it. The page then
    /// reads its file again instead.
    public bool ReturnToSaved()
    {
        if (IsLocked || m_inGroup || (m_savedIndex == SavedLost))
        {
            return false;
        }

        // Undo and Redo step over a whole group, and a saved point is never inside one (MarkSaved,
        // BeginGroup), so stepping toward it lands on it.
        while (m_undoIndex > m_savedIndex)
        {
            Undo();
        }

        while (m_undoIndex < m_savedIndex)
        {
            Redo();
        }

        if (!IsAtSaved)
        {
            throw new InvalidOperationException("the saved point is between steps");
        }

        return true;
    }

    private static void Replay(EditorCommand command)
    {
        if (!command.Execute())
        {
            throw new InvalidOperationException(
                "replaying a previously successful command must not fail");
        }
    }

    private void TruncateRedo()
    {
        // The saved point was among the steps undone: none reaches it now.
        if (m_savedIndex > m_undoIndex)
        {
            m_savedIndex = SavedLost;
        }

        while (m_stack.Count > (m_undoIndex + 1))
        {
            m_stack.RemoveAt(m_stack.Count - 1);
        }
    }

    private void Notify() => OnChanged?.Invoke();

    /// Group brackets: inert markers on the stack that Undo and Redo unwind between.
    private sealed class BeginGroupCommand : EditorCommand
    {
        public BeginGroupCommand(string groupType) => GroupType = groupType;

        public string GroupType { get; }

        public override string TypeId => BeginGroupType;

        public override bool Execute() => true;

        public override void Undo()
        {
        }
    }

    private sealed class EndGroupCommand : EditorCommand
    {
        public EndGroupCommand(string groupType) => GroupType = groupType;

        public string GroupType { get; }

        /// A locked group never coalesces with the next same typed one.
        public bool Locked { get; set; }

        public override string TypeId => EndGroupType;

        public override bool Execute() => true;

        public override void Undo()
        {
        }
    }
}
