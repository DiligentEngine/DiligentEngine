using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;

namespace Diligent.GUI;

// Node's members that reach the GUI it is in: the command it is bound to, the entrance it is
// partway through, and the click an activation delivers.
//
// A BOUND CONTROL FOLLOWS ITS COMMAND THROUGH TWO EFFECTS, not one. The first follows the
// command's STATE: the id, the GUI the control is in, where focus is, and the command's enabled
// and checked flags. The second follows what the control SHOWS: its label, its icon, and the keys
// that run it. They are split because the second reads the keymap and the context stack, which
// the first has no reason to re-run for, and an effect re-runs whole.
//
// THE BINDINGS ARE MADE ONCE, on the first command set, and then follow the id through its own
// signal. Re-binding per id would leak an effect per assignment, and a control's command is set
// from markup, from a sheet and from code.
//
// AVAILABILITY IS NOT THE COMMAND'S ENABLED FLAG. It is whether a handler for the command sits on
// the focus path, which is why it is asked of the root's context rather than of the command: a
// command defined for a screen is unavailable while another screen has focus, with no change to
// the command itself.
//
// THE CALLBACK RUNS UNTRACKED. OnBoundCommandState and OnBoundCommandText reach a subclass that
// may read anything (a button's own text, a theme), and a read inside the effect would make that
// a dependency and re-run the binding on every unrelated change.
//
// AN ENTRANCE TAKES ITS NEXT STEP THROUGH THE MUTATION QUEUE, not in place, because MotionSettled
// is called from inside the style pass's walk or an animation's tick. Advancing there would
// restyle a node mid-walk. The phase is re-checked when the step runs, since the entrance may have
// been restarted or finished in between.
//
// THE DEFERRED STEP HOLDS A REFERENCE. It is the one place in this file where the Beef's reference
// counting survives: the node may be destroyed between the enqueue and the drain, and the queue
// holds no other claim on it.
//
// MOTIONSETTLED DOES NOTHING WHILE THE STYLE IS DIRTY. A transition of the state BEFORE this one
// may have ended first, so the pass has not yet shown the state whose motion would settle it; it
// is told again once it has.

public partial class Node
{
    /// The bound command's id.
    private readonly StringProperty m_command = new StringProperty();

    /// Its bindings made, once. See the file comment.
    private bool m_commandBound;

    /// A deferred entrance step is already queued.
    private bool m_enterQueued;

    /// The command this control is bound to; empty means none. It is enabled while the command is
    /// available and shows its checked state, and runs it when used. Markup and sheets set it too.
    [GuiProperty("command")]
    public string Command
    {
        get => m_command.Peek();
        set => BindCommand(value);
    }

    public bool HasCommand => m_command.Peek().Length != 0;

    /// The bound command's state reached the control: enabled by availability; a checkable control
    /// shows its checked state too, and one with a tooltip the reason.
    public virtual void OnBoundCommandState(BoundCommandState state) => Enabled = state.Available;

    /// What the bound command shows reached the control: its label, its icon as an image path, and
    /// its keys as text, each followed as it changes. A button or a menu item with no text of its
    /// own takes the label; a menu item, the keys and the icon.
    public virtual void OnBoundCommandText(ReadOnlySpan<char> label, ReadOnlySpan<char> icon,
        ReadOnlySpan<char> shortcut)
    {
    }

    /// Runs the bound command along the focus path; false with none, or when none ran.
    public bool RunBoundCommand()
    {
        SceneRoot? root = HasCommand ? SceneRoot : null;
        return (root != null) && root.RunCommand(Command);
    }

    /// A click at the centre, as activation delivers it, so listeners see a click as with a mouse.
    public bool ActivateAsClick()
    {
        RouteEvent(new MouseEvent(EventType.MouseClick, this,
            ConvertToWorldSpace(new Float2(m_size.X * 0.5f, m_size.Y * 0.5f))));
        return true;
    }

    /// The style pass's: nothing the sheet started on it waits now. A leaving node goes; an
    /// arriving one takes its entrance's next step, at the GUI's next drain. See the file comment.
    public void MotionSettled()
    {
        if (IsStyleDirty)
        {
            // The pass has not shown its state yet. See the file comment.
            return;
        }

        if (m_leaving)
        {
            FinishLeaving();
            return;
        }

        if ((m_enterPhase == 0) || m_enterQueued)
        {
            return;
        }

        MutationQueue? queue = MutationQueue;
        if (queue == null)
        {
            AdvanceEntrance();
            return;
        }

        m_enterQueued = true;
        byte phase = m_enterPhase;
        queue.Enqueue(() =>
        {
            m_enterQueued = false;
            if (m_enterPhase == phase)
            {
                AdvanceEntrance();
            }
        });
    }

    /// An entrance's next step: `:entering` goes, so the node moves to its own style through its
    /// transitions; or, that settled, it hears `entered`.
    private void AdvanceEntrance()
    {
        if (m_enterPhase == 1)
        {
            m_enterPhase = 2;
            MarkStyleStateDirty(StateEntering);
        }
        else if (m_enterPhase == 2)
        {
            m_enterPhase = 0;
            SendEvent(new Event(EventType.Entered, this));
        }
    }

    /// Binds this control to command `id`. See the file comment on the two effects.
    private void BindCommand(ReadOnlySpan<char> id)
    {
        m_command.Set(id.ToString());
        if (m_commandBound)
        {
            return;
        }

        m_commandBound = true;

        // Its state: availability on the active root's focus path, and the command's own flags.
        Bind(() =>
        {
            string commandId = m_command.Get();
            SceneRoot? root = ObserveSceneRoot();
            if ((commandId.Length == 0) || (root == null))
            {
                return;
            }

            Command? command = root.Context.Commands.Find(commandId);
            BoundCommandState state = new BoundCommandState
            {
                Available = root.Context.IsCommandAvailable(commandId),
                Checked = (command != null) && command.Checked,
                Reason = ((command != null) && !command.Enabled)
                    ? command.DisabledReason
                    : string.Empty,
            };

            Observer.Untracked(() => OnBoundCommandState(state));
        });

        // What it shows: the label, the icon, and the keys that run it here.
        Bind(() =>
        {
            string commandId = m_command.Get();
            SceneRoot? root = ObserveSceneRoot();
            if ((commandId.Length == 0) || (root == null))
            {
                return;
            }

            root.Context.Commands.TrackChanges();
            Command? command = root.Context.Commands.Find(commandId);
            string label = (command != null) ? command.Label : commandId;
            string icon = (command != null) ? command.Icon : string.Empty;

            // The keys as matched in this node's own contexts, not just anywhere.
            List<KeyContextLayer> contexts = [];
            SceneRoot.KeyContextsAt(this, contexts);

            StringBuilder shortcut = new StringBuilder();
            root.Context.Keymap.ShortcutText(commandId, contexts.ToArray(), shortcut);

            string shortcutText = shortcut.ToString();
            Observer.Untracked(() => OnBoundCommandText(label, icon, shortcutText));
        });
    }
}
