using System.Collections.Generic;

namespace Diligent.Input;

/// One action's REPLACEMENT bindings, as a user chose them.
///
/// A replacement rather than a patch: rebinding is "these are the keys now", and a merge would
/// leave a player wondering which of the old ones still worked.
public sealed class InputBindingOverride
{
    public string SetName { get; set; } = string.Empty;

    public string ActionName { get; set; } = string.Empty;

    public List<Binding> Bindings { get; } = [];
}
