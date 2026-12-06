namespace Diligent.RenderGraph;

/// How a transient resource's dimensions follow the graph's output.
///
/// Relative rather than absolute, so a half resolution bloom chain resizes with the window
/// instead of needing every declaration rewritten.
public enum SizeMode : byte
{
    FullSize,
    HalfSize,
    QuarterSize,
    Custom,
}
