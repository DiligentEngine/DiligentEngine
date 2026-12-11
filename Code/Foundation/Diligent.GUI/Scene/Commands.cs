using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// One command model: a command has an id, a label, an icon, and enabled and checked states.
// Buttons, menu items, shortcuts and gamepad buttons name it by id, so one disabled command greys
// every control bound to it. Running a command walks the focus path, the capture handlers from the
// root down and then the bubble handlers from the focused widget up, a bubble handler stopping it
// unless it lets it go on; and a command is available, its controls lit, when it is enabled and a
// handler for it is on the focus path, so moving focus greys and lights the right controls with no
// bookkeeping of its own. Availability is observable: a control's binding follows focus, the
// command's enabled state and the handlers.
//
// This file is the set and the record. The walk itself is the dispatcher's, in the cycle.

/// One command: what every control bound to it reads.
///
/// Each of its readable parts sits behind a reactive property, so a control that reads one is a
/// reader of it and is told when it changes. The Beef's properties handed out a StringView of an
/// owned String, good until the next set; these hand out the string, which cannot change
/// underneath a control that keeps it.
public sealed class Command
{
    private readonly string m_id;
    private readonly StringProperty m_label = new StringProperty();
    private readonly StringProperty m_icon = new StringProperty();
    private readonly Property<bool> m_enabled = new Property<bool>(true);
    private readonly Property<bool> m_checked = new Property<bool>(false);
    private readonly StringProperty m_disabledReason = new StringProperty();

    public Command(string id)
    {
        ArgumentNullException.ThrowIfNull(id);

        m_id = id;
    }

    public string Id => m_id;

    /// A read a binding follows, as are the rest.
    public string Label
    {
        get => m_label.Get();
        set => m_label.Set(value);
    }

    public string Icon
    {
        get => m_icon.Get();
        set => m_icon.Set(value);
    }

    public bool Enabled
    {
        get => m_enabled.Get();
        set => m_enabled.Set(value);
    }

    public bool Checked
    {
        get => m_checked.Get();
        set => m_checked.Set(value);
    }

    /// Why it is disabled ("Nothing to save"), which a control bound to it shows while it is, such
    /// as a tool bar's tooltip.
    public string DisabledReason
    {
        get => m_disabledReason.Get();
        set => m_disabledReason.Set(value);
    }
}

/// When a node's handler runs: on the way down from the root, or on the way up from the focused
/// widget, which is the usual place.
public enum CommandPhase : byte
{
    Capture,
    Bubble,
}

/// What a handler is given: the command, and a way to let it go on past this handler.
public struct CommandEvent
{
    public string Id;

    public CommandPhase Phase = CommandPhase.Bubble;

    /// A bubble handler sets it to let the command go on up.
    public bool Propagate = false;

    /// A capture handler sets it to take the command: nothing below it, and no bubble handler,
    /// runs then.
    public bool Stop = false;

    /// Declared so the initializers above RUN: a C# struct's field initializers are skipped by
    /// `default(T)` and by `new T()` when the struct declares no parameterless constructor, which
    /// would leave Phase as Capture (zero) where the Beef's `CommandEvent()` left it Bubble. A
    /// NodeTests case found every bubble handler sitting out an event made that way.
    public CommandEvent()
    {
        Id = string.Empty;
    }

    public CommandEvent(string id)
    {
        ArgumentNullException.ThrowIfNull(id);

        Id = id;
    }
}

/// A command's handler. The Beef wrote this as a typealias over `delegate void(ref CommandEvent)`;
/// a C# delegate type is the same declaration.
public delegate void CommandHandler(ref CommandEvent command);

/// What a control bound to a command is told of its state.
public struct BoundCommandState
{
    /// Enabled, with a handler on the focus path.
    public bool Available = false;

    public bool Checked = false;

    /// Why it is not available: the command's disabled reason while it is disabled, and otherwise
    /// empty, because no handler where the focus happens to be says nothing a user could act on.
    public string Reason = string.Empty;

    public BoundCommandState()
    {
    }
}

/// A GUI's commands, by id.
public sealed class CommandSet
{
    private readonly List<Command> m_commands = new List<Command>();
    private readonly Observable m_changed = new Observable();

    /// The command `id`, defined now if it is new: enabled, with its label the id until one is
    /// set.
    public Command Define(ReadOnlySpan<char> id)
    {
        Command? found = Find(id);
        if (found != null)
        {
            return found;
        }

        Command command = new Command(new string(id));
        m_commands.Add(command);
        command.Label = command.Id;
        m_changed.Notify();
        return command;
    }

    public Command? Find(ReadOnlySpan<char> id)
    {
        foreach (Command command in m_commands)
        {
            if (id.Equals(command.Id, StringComparison.Ordinal))
            {
                return command;
            }
        }

        return null;
    }

    /// Something that decides availability changed: a definition, or a handler added or removed.
    public void NotifyChanged() => m_changed.Notify();

    public void TrackChanges() => m_changed.Track();
}
