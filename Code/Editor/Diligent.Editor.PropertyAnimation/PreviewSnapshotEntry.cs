using Diligent.PropertyAnimation;

namespace Diligent.Editor.PropertyAnimation;

/// One property captured before a transient preview write, so it can be restored exactly;
/// re-resolved each time, never a cached instance.
public sealed class PreviewSnapshotEntry
{
    public string Source { get; set; } = string.Empty;

    public string Target { get; set; } = string.Empty;

    public string PropertyPath { get; set; } = string.Empty;

    public PropertyValue Value { get; set; } = PropertyValue.Empty;

    /// What the target's source does around the preview's writes, told once the value is back.
    public PropertyTargetWrites? Writes { get; set; }
}
