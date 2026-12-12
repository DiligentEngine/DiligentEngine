using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.Logging;

// Keystroke (a chord), Observable (what changes), Menu (action items).
using Diligent.GUI;

namespace Diligent.Editor.Core;

/// Editor actions: one declaration per user command, and the registry every surface is built from -
/// the menu bar (from MenuPath), the shortcuts (from the effective chord), the toolbars (by id), the
/// context menus, and the MCP action bridge. A surface never binds a command of its own; it asks the
/// registry whether an action is enabled or checked and tells it to Execute. The declaration carries
/// what every surface needs to show it and the three bindings that ARE the command: Execute, Enabled
/// (pulled, never pushed) and Checked.
///
/// Actions are nullary from every surface's and the agent's point of view; what they run OVER is a
/// SUBJECT PAGE the surface supplies: the active page for the menu bar, a chord and the MCP bridge
/// (the registry asks its ActiveSubject), a page's OWN page for that page's toolbar (a split layout
/// shows two pages and only one is active). A binding reaches what the subject publishes with
/// `page as ISceneEditorPage`. Anything that takes a real parameter is a tool or a list-driven menu,
/// not an action.
///
/// Registration is explicit, in the composition roots (the application for the editor-wide set, each
/// domain's RegisterEditor for its own). An id registered twice is a programming error at boot,
/// refused and logged, so the surfaces never see two actions with one name.
public readonly struct EditorShortcut : IEquatable<EditorShortcut>
{
    public EditorShortcut()
    {
        Stroke = new Keystroke();
    }

    public EditorShortcut(Keystroke stroke)
    {
        Stroke = stroke;
    }

    public Keystroke Stroke { get; }

    /// A gamepad button's code may be nought (the pad's South), so a pad stroke is set whatever its
    /// code.
    public bool IsSet => (Stroke.Code != 0) || Stroke.Pad;

    /// The chord `keys` names ("ctrl-s", "f5", "shift-delete"); unset when it names none.
    public static EditorShortcut Of(string keys)
    {
        Keystroke? parsed = GUI.Keys.ParseKeystroke(keys);
        return parsed.HasValue ? new EditorShortcut(parsed.Value) : new EditorShortcut();
    }

    public static bool operator ==(EditorShortcut a, EditorShortcut b) => a.Equals(b);

    public static bool operator !=(EditorShortcut a, EditorShortcut b) => !a.Equals(b);

    public bool Equals(EditorShortcut other) => Stroke == other.Stroke;

    public override bool Equals(object? obj) => (obj is EditorShortcut other) && Equals(other);

    public override int GetHashCode() => Stroke.GetHashCode();

    /// As a binding writes it ("ctrl-shift-z"); empty when unset.
    public string Keys()
    {
        if (!IsSet)
        {
            return string.Empty;
        }

        StringBuilder text = new StringBuilder();
        GUI.Keys.KeystrokeName(Stroke, text);
        return text.ToString();
    }

    /// The chord as a shortcut column or a tool result shows it, as the GUI's menus do:
    /// "Ctrl+Shift+Z", "F5", "Del"; empty when unset.
    public override string ToString()
    {
        if (!IsSet)
        {
            return string.Empty;
        }

        StringBuilder text = new StringBuilder();
        GUI.Keys.KeystrokeText(Stroke, text);
        return text.ToString();
    }
}

public enum EditorActionKind
{
    /// Does something.
    Command,

    /// Flips a state the surfaces show as checked.
    Toggle,

    /// Shows or hides a panel; checked while shown.
    Window,
}

public sealed class EditorActionDeclaration
{
    public EditorActionDeclaration()
    {
    }

    public EditorActionDeclaration(string id, string label, string description = "",
        string menuPath = "", int menuOrder = 0)
    {
        Id = id;
        Label = label;
        Description = description;
        MenuPath = menuPath;
        MenuOrder = menuOrder;
    }

    /// Stable and dotted: "file.save", "edit.undo", "scene.simulate.start". The identity the
    /// shortcut overrides and the MCP bridge use; never shown as a label.
    public string Id = string.Empty;

    /// "Save" (menus, toolbars).
    public string Label = string.Empty;

    /// "Save the active page" (tooltips, MCP).
    public string Description = string.Empty;

    /// The menu bar is generated from these: "File/Save", "Scene/Simulate/Play". Empty keeps the
    /// action out of the bar. Items order by MenuOrder within a menu, with a separator between
    /// order bands (hundreds).
    public string MenuPath = string.Empty;

    public int MenuOrder;

    /// An icon by name, resolved by the surface that draws it; empty is text only.
    public string Icon = string.Empty;

    /// The default chord; the user's override wins (Rebind).
    public EditorShortcut Shortcut;

    /// A second chord the action also answers to, fixed (Ctrl+Y beside Ctrl+Shift+Z for redo);
    /// never rebound, counted as taken.
    public EditorShortcut AlternateShortcut;

    public EditorActionKind Kind = EditorActionKind.Command;

    /// Changes nothing: the MCP readOnlyHint.
    public bool ReadOnly;

    /// The bindings, over the subject page: null when no page is the subject, and an editor-wide
    /// action ignores it.
    public Action<EditorPage?>? Execute;

    /// Null is always enabled.
    public Func<EditorPage?, bool>? Enabled;

    /// A Toggle or Window's state; null is never checked.
    public Func<EditorPage?, bool>? Checked;

    /// Why it is disabled over the subject, appended, said where it shows (a tool with nothing to
    /// work on); null or nothing appended: nothing to say.
    public Action<EditorPage?, StringBuilder>? DisabledReason;
}

public sealed class EditorActionRegistry
{
    private readonly List<EditorActionDeclaration> m_actions = [];

    /// By id.
    private readonly Dictionary<string, EditorActionDeclaration> m_index = [];

    /// The user's chords, by id.
    private readonly Dictionary<string, EditorShortcut> m_overrides = [];

    /// Registrations and rebinds: what TrackChanges records a read of.
    private readonly Observable m_changed = new Observable();

    /// The subject the nullary calls run over: the context wires it to its active page. Null (a bare
    /// registry) means no subject.
    public Func<EditorPage?>? ActiveSubject { get; set; }

    public EditorPage? Subject => ActiveSubject?.Invoke();

    /// Every action, in registration order.
    public IReadOnlyList<EditorActionDeclaration> Actions => m_actions;

    public int Count => m_actions.Count;

    public static bool IsEnabled(EditorActionDeclaration action, EditorPage? subject)
    {
        ArgumentNullException.ThrowIfNull(action);
        return (action.Enabled == null) || action.Enabled(subject);
    }

    public static bool IsChecked(EditorActionDeclaration action, EditorPage? subject)
    {
        ArgumentNullException.ThrowIfNull(action);
        return (action.Checked != null) && action.Checked(subject);
    }

    /// Records a read of the actions for the GUI's reactive evaluation in progress (an Effect):
    /// registrations and rebinds run it again, so a surface that caches (the menu bar, the keymap's
    /// bindings) rebuilds without subscribing by hand.
    public void TrackChanges() => m_changed.Track();

    /// Registers a declaration. Refused (false, logged) when the id or label is empty, when Execute
    /// is unset, or when the id is already registered: each a mistake in a composition root, never a
    /// runtime condition.
    public bool Register(EditorActionDeclaration declaration)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        if ((declaration.Id.Length == 0) || (declaration.Label.Length == 0)
            || (declaration.Execute == null))
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: action '{declaration.Id}' refused: an id, a label and Execute are required");
            return false;
        }

        if (m_index.ContainsKey(declaration.Id))
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: action '{declaration.Id}' registered twice; the first stands");
            return false;
        }

        m_actions.Add(declaration);
        m_index[declaration.Id] = declaration;
        m_changed.Notify();
        return true;
    }

    /// Removes the action `id` (a plugin's, as it unloads); false when there is none. A shortcut the
    /// user bound to it is kept, so it holds again if the action comes back.
    public bool Unregister(string id)
    {
        if (!m_index.TryGetValue(id, out EditorActionDeclaration? action))
        {
            return false;
        }

        _ = m_index.Remove(id);
        _ = m_actions.Remove(action);
        m_changed.Notify();
        return true;
    }

    public EditorActionDeclaration? Find(string id) =>
        m_index.TryGetValue(id, out EditorActionDeclaration? action) ? action : null;

    /// Unknown ids are disabled and unchecked: a surface asking about a name nobody registered
    /// shows nothing runnable.
    public bool IsEnabled(string id) => IsEnabled(id, Subject);

    public bool IsEnabled(string id, EditorPage? subject)
    {
        EditorActionDeclaration? action = Find(id);
        return (action != null) && IsEnabled(action, subject);
    }

    public void DisabledReason(string id, StringBuilder outReason) =>
        DisabledReason(id, Subject, outReason);

    /// Why `id` is disabled over `subject`, appended; nothing when it is enabled or says nothing.
    public void DisabledReason(string id, EditorPage? subject, StringBuilder outReason)
    {
        EditorActionDeclaration? action = Find(id);
        if ((action == null) || IsEnabled(action, subject) || (action.DisabledReason == null))
        {
            return;
        }

        action.DisabledReason(subject, outReason);
    }

    public bool IsChecked(string id) => IsChecked(id, Subject);

    public bool IsChecked(string id, EditorPage? subject)
    {
        EditorActionDeclaration? action = Find(id);
        return (action != null) && IsChecked(action, subject);
    }

    /// The one funnel: a menu click, a chord, a toolbar click and the MCP bridge all execute through
    /// here, over the active subject or the page a surface names. NotFound for an unknown id;
    /// NotSupported when the action is not enabled over that subject (the surfaces never offer a
    /// disabled action, so this is the bridge's refusal).
    public Result Execute(string id) => Execute(id, Subject);

    public Result Execute(string id, EditorPage? subject)
    {
        EditorActionDeclaration? action = Find(id);
        if (action == null)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        if (!IsEnabled(action, subject))
        {
            return Result.Fail(ErrorCode.NotSupported);
        }

        action.Execute!(subject);
        return Result.Ok;
    }

    /// The effective chord: the user's override when one is set (an unset override is "no shortcut"
    /// on purpose), else the declaration's default.
    public EditorShortcut Shortcut(string id)
    {
        EditorActionDeclaration? action = Find(id);
        if (action == null)
        {
            return new EditorShortcut();
        }

        return m_overrides.TryGetValue(id, out EditorShortcut chord) ? chord : action.Shortcut;
    }

    /// The declaration's alternate chord (never overridden); unset for most actions.
    public EditorShortcut AlternateShortcut(string id) =>
        Find(id)?.AlternateShortcut ?? new EditorShortcut();

    /// The action holding a chord, effective bindings and alternates considered; null when free.
    public EditorActionDeclaration? HolderOf(EditorShortcut chord)
    {
        if (!chord.IsSet)
        {
            return null;
        }

        foreach (EditorActionDeclaration action in m_actions)
        {
            if ((Shortcut(action.Id) == chord) || (action.AlternateShortcut == chord))
            {
                return action;
            }
        }

        return null;
    }

    /// Binds the user's chord to an action (an unset chord is no shortcut). NotFound for an unknown
    /// id; AlreadyExists when another action holds the chord, named in `holder` so the settings page
    /// can say so.
    public Result Rebind(string id, EditorShortcut chord, out EditorActionDeclaration? holder)
    {
        holder = null;
        EditorActionDeclaration? action = Find(id);
        if (action == null)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        EditorActionDeclaration? taken = HolderOf(chord);
        if ((taken != null) && (taken != action))
        {
            holder = taken;
            return Result.Fail(ErrorCode.AlreadyExists);
        }

        m_overrides[id] = chord;
        m_changed.Notify();
        return Result.Ok;
    }

    public Result Rebind(string id, EditorShortcut chord) => Rebind(id, chord, out _);

    /// Forgets the user's override: the declaration's default chord applies again.
    public void ResetShortcut(string id)
    {
        if (m_overrides.Remove(id))
        {
            m_changed.Notify();
        }
    }

    public bool HasOverride(string id) => m_overrides.ContainsKey(id);

    /// Items for the actions `ids`, in that order, appended to a menu over `subject`: each labelled
    /// from its declaration with its effective chord, enabled as the registry answers now, executing
    /// through the registry over the subject. An id nobody registered adds nothing. Returns how many
    /// were added.
    public int AppendActionItems(Menu menu, EditorPage? subject, params string[] ids)
    {
        ArgumentNullException.ThrowIfNull(menu);
        ArgumentNullException.ThrowIfNull(ids);
        int added = 0;
        foreach (string id in ids)
        {
            EditorActionDeclaration? action = Find(id);
            if (action == null)
            {
                continue;
            }

            MenuItem item = menu.AddItem(action.Label, () => _ = Execute(action.Id, subject));
            item.Shortcut = Shortcut(action.Id).ToString();
            item.Enabled = IsEnabled(action, subject);
            added++;
        }

        return added;
    }
}
