using System;

namespace Diligent.GUI;

// The editing keys, as bindings: every GUI starts with them, in the "textinput" key context a text
// field declares ("textinput multiline" for a text area), so a later binding of the same keys,
// there or deeper, overrides one, and an empty command unbinds it. The keys are the common desktop
// ones (Ctrl with the arrows by word, Home and End by line, Ctrl+Z and Ctrl+Y, Shift+Delete and
// Shift+Insert as well as Ctrl+X, C and V).
//
// THIS FILE HAD NO SKELETON. The layer 7 declaration pass walked the types each Beef file
// declares, and this one declares none of its own but a detail struct: its surface is a free
// function and a constant in a static block. So it is the one GUI file written here from nothing
// rather than filled in, and the pass was right to skip it.

/// The editing keys and the command a single-line field's Return runs. The Beef's static block.
public static class TextEditingKeys
{
    /// What a single-line field does with Return: it submits.
    public const string TextSubmitCommand = "text.submit";

    /// Binds the editing keys to the editing commands: in the text contexts, with `context` empty,
    /// or, every key a multiline editor takes, in `context` alone (a widget that edits text but is
    /// not a text input to the keymap, so a field inside it is one alone: a code editor's find
    /// bar).
    public static void BindTextEditingKeys(Keymap keymap, ReadOnlySpan<char> context = default)
    {
        ArgumentNullException.ThrowIfNull(keymap);

        if (context.Length != 0)
        {
            foreach (TextEditingKeysDetail.Binding b in TextEditingKeysDetail.Everywhere)
            {
                keymap.Bind(b.Keys, TextEditModel.CommandName(b.Command), context);
            }

            foreach (TextEditingKeysDetail.Binding b in TextEditingKeysDetail.Multiline)
            {
                keymap.Bind(b.Keys, TextEditModel.CommandName(b.Command), context);
            }

            return;
        }

        foreach (TextEditingKeysDetail.Binding b in TextEditingKeysDetail.Everywhere)
        {
            keymap.Bind(b.Keys, TextEditModel.CommandName(b.Command), "textinput");
        }

        foreach (TextEditingKeysDetail.Binding b in TextEditingKeysDetail.Multiline)
        {
            keymap.Bind(b.Keys, TextEditModel.CommandName(b.Command), "textinput && multiline");
        }

        keymap.Bind("enter", TextSubmitCommand, "textinput && !multiline");

        // Where Return breaks a line, Ctrl+Return submits, as a comment's or a message's box does.
        keymap.Bind("ctrl-enter", TextSubmitCommand, "textinput && multiline");
    }
}

/// The binding tables TextEditingKeys keeps out of the public surface.
internal static class TextEditingKeysDetail
{
    public static readonly Binding[] Everywhere =
    [
        new Binding("left", TextEditCommand.MoveLeft),
        new Binding("right", TextEditCommand.MoveRight),
        new Binding("ctrl-left", TextEditCommand.MoveWordLeft),
        new Binding("ctrl-right", TextEditCommand.MoveWordRight),
        new Binding("home", TextEditCommand.MoveLineStart),
        new Binding("end", TextEditCommand.MoveLineEnd),
        new Binding("ctrl-home", TextEditCommand.MoveDocumentStart),
        new Binding("ctrl-end", TextEditCommand.MoveDocumentEnd),
        new Binding("shift-left", TextEditCommand.SelectLeft),
        new Binding("shift-right", TextEditCommand.SelectRight),
        new Binding("ctrl-shift-left", TextEditCommand.SelectWordLeft),
        new Binding("ctrl-shift-right", TextEditCommand.SelectWordRight),
        new Binding("shift-home", TextEditCommand.SelectLineStart),
        new Binding("shift-end", TextEditCommand.SelectLineEnd),
        new Binding("ctrl-shift-home", TextEditCommand.SelectDocumentStart),
        new Binding("ctrl-shift-end", TextEditCommand.SelectDocumentEnd),
        new Binding("ctrl-a", TextEditCommand.SelectAll),
        new Binding("shift-backspace", TextEditCommand.DeleteBackward),
        new Binding("backspace", TextEditCommand.DeleteBackward),
        new Binding("delete", TextEditCommand.DeleteForward),
        new Binding("ctrl-backspace", TextEditCommand.DeleteWordBackward),
        new Binding("ctrl-delete", TextEditCommand.DeleteWordForward),
        new Binding("ctrl-z", TextEditCommand.Undo),
        new Binding("ctrl-shift-z", TextEditCommand.Redo),
        new Binding("ctrl-y", TextEditCommand.Redo),

        // The alternates first: the last binding to a command is the one a menu shows.
        new Binding("shift-delete", TextEditCommand.Cut),
        new Binding("ctrl-x", TextEditCommand.Cut),
        new Binding("ctrl-insert", TextEditCommand.Copy),
        new Binding("ctrl-c", TextEditCommand.Copy),
        new Binding("shift-insert", TextEditCommand.Paste),
        new Binding("ctrl-v", TextEditCommand.Paste),
    ];

    public static readonly Binding[] Multiline =
    [
        new Binding("up", TextEditCommand.MoveUp),
        new Binding("down", TextEditCommand.MoveDown),
        new Binding("pageup", TextEditCommand.MovePageUp),
        new Binding("pagedown", TextEditCommand.MovePageDown),
        new Binding("shift-up", TextEditCommand.SelectUp),
        new Binding("shift-down", TextEditCommand.SelectDown),
        new Binding("shift-pageup", TextEditCommand.SelectPageUp),
        new Binding("shift-pagedown", TextEditCommand.SelectPageDown),
        new Binding("enter", TextEditCommand.InsertNewline),
        new Binding("shift-enter", TextEditCommand.InsertNewline),
    ];

    public struct Binding
    {
        public Binding(string keys, TextEditCommand command)
        {
            Keys = keys;
            Command = command;
        }

        public string Keys { get; }

        public TextEditCommand Command { get; }
    }
}
