using System.Collections.Generic;

namespace Diligent.Input;

/// A CONTEXT: "Gameplay", "Menu", "Vehicle".
///
/// Priority decides which one answers when the same action name lives in several enabled sets,
/// higher winning. That is what lets a menu take "Cancel" while gameplay still holds its own,
/// without either knowing about the other.
public sealed class ActionSet
{
    // FIELDS, not properties: the editor's input map page lists a set's rows by reflecting them
    // (FieldPropertySource reads fields), and their order is the order they are shown in.
    public string Name = string.Empty;

    public int Priority;

    public List<InputAction> Actions = [];
}
