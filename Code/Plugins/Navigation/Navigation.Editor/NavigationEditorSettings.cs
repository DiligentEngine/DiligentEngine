using Diligent.Core.Serialization;

namespace Navigation;

/// The navigation domain's per-user editor settings section, in the user store the app owns;
/// the domain owns the shape, the first domain-contributed settings category.
[Serialized(1)]
public sealed partial class NavigationEditorSettings
{
    /// Bakes tiles across workers; the output is byte-identical.
    public bool ParallelBake = true;
}
