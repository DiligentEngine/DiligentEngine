using System;
using System.Collections.Generic;
using Diligent.Editor.Core;
using Diligent.GUI;

namespace Diligent.Editor.App;

/// The editor's keys GENERATED from the action registry.
/// Every action's effective chord (the user's override or the declaration's default) and every
/// alternate chord is bound in the GUI's keymap to a command named by the action's id, and the
/// window's root handles each such command by the registry's Execute: the one funnel, so a chord
/// and a menu click are the same thing. The keymap runs a binding of a focused widget's own context
/// before one with none, so a focused text field keeps Ctrl+Z for its own undo. Bound again on
/// every registry change (a registration, a rebind), the bindings and handlers before taken away
/// first.
///
/// IDisposable where the Beef had a destructor: the commands run through this object, so its
/// bindings and handlers go with it, and the registry no longer reaches it. A host that drops one
/// without disposing it leaves the handlers on the root, which the collector cannot see is wrong,
/// so the window disposes it with the rest of its state.
public sealed class ActionShortcuts : IDisposable
{
    /// BORROWED: the GUI's context owns the keymap, the window the root, the editor context the
    /// registry; all outlive this.
    private readonly Keymap m_keymap;

    private readonly Node m_handler;

    private readonly EditorActionRegistry m_actions;

    /// Each action with a key bound, its handler on the root.
    private readonly List<Handled> m_handled = [];

    /// The bindings again when the registry changes.
    private Effect? m_changed;

    /// How many keys are bound (a chord and an alternate are two).
    private int m_boundCount;

    /// The bindings go in `keymap`; `handler` (the window's root, on every focus path) runs them.
    public ActionShortcuts(Keymap keymap, Node handler, EditorActionRegistry actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        m_keymap = keymap;
        m_handler = handler;
        m_actions = actions;
        m_changed = new Effect(() =>
        {
            m_actions.TrackChanges();

            // The registry is all it follows: what binding reads is not recorded, so only a
            // registration or a rebind binds again.
            Observer.Untracked(Rebind);
        });
    }

    /// How many keys are bound (a chord and an alternate are two).
    public int BoundCount => m_boundCount;

    public void Dispose()
    {
        m_changed?.Dispose();
        m_changed = null;
        Unbind();
    }

    /// The bindings as the registry answers now.
    public void Rebind()
    {
        Unbind();
        foreach (EditorActionDeclaration action in m_actions.Actions)
        {
            bool main = Bind(action, m_actions.Shortcut(action.Id));
            bool alternate = Bind(action, action.AlternateShortcut);
            if (!main && !alternate)
            {
                continue;
            }

            // Captures the registry and the action, not this: the command needs nothing of this
            // set to run.
            EditorActionRegistry registry = m_actions;
            string id = action.Id;
            uint token = m_handler.OnCommand(id, (ref CommandEvent command) =>
                _ = registry.Execute(id));
            m_handled.Add(new Handled(action, token));
        }
    }

    private bool Bind(EditorActionDeclaration action, EditorShortcut chord)
    {
        if (!chord.IsSet || !m_keymap.Bind(chord.Stroke, action.Id))
        {
            return false;
        }

        m_boundCount++;
        return true;
    }

    private void Unbind()
    {
        // One entry per action: UnbindCommand takes all its keys.
        foreach (Handled handled in m_handled)
        {
            _ = m_keymap.UnbindCommand(handled.Action.Id);
            _ = m_handler.RemoveCommandHandler(handled.Token);
        }

        m_handled.Clear();
        m_boundCount = 0;
    }

    /// An action with a key bound, and its handler's token on the root.
    private readonly struct Handled
    {
        public Handled(EditorActionDeclaration action, uint token)
        {
            Action = action;
            Token = token;
        }

        /// The registry's.
        public EditorActionDeclaration Action { get; }

        public uint Token { get; }
    }
}
