using System.Collections.Generic;

namespace Diligent.Input;

/// One named thing a game asks about: "Jump", "Move", "Look".
///
/// Not `Action`, which would shadow the framework's `System.Action` delegate for every file in
/// this namespace. The engine's own concept keeps the qualified name.
public sealed class InputAction
{
    // FIELDS, not properties: the editor's input map page lists an action's rows by reflecting
    // them (FieldPropertySource reads fields), and their order is the order they are shown in.
    public string Name = string.Empty;

    public ActionKind Kind = ActionKind.Button;

    /// Button actions only, which the validation enforces: shaping the press of an axis means
    /// nothing. Declared beside the kind: the editor lists its rows in this order (when it fires,
    /// beside what it is); the save is written by hand, so the order is no file's.
    public Interaction Interaction = new Interaction();

    /// Every physical source that can drive it. Several bindings FOLD into one value, so a key and
    /// a stick can serve the same action at once.
    public List<Binding> Bindings = [];

    public ActionProcessors Processors = new ActionProcessors();
}
