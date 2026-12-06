using System.Collections.Generic;

namespace Diligent.Input;

/// A CONTEXT: "Gameplay", "Menu", "Vehicle".
///
/// Priority decides which one answers when the same action name lives in several enabled sets,
/// higher winning. That is what lets a menu take "Cancel" while gameplay still holds its own,
/// without either knowing about the other.
public sealed class ActionSet
{
    public string Name { get; set; } = string.Empty;

    public int Priority { get; set; }

    public List<InputAction> Actions { get; } = [];
}
