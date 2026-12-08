namespace Diligent.Render;

/// Which ambient occlusion estimator a view uses.
///
/// The Beef carried [Reflect] and [Scriptable] here for the MCP scene schema; C# reflection is
/// not opt in, and the no-scripting decision retires the second.
public enum AoMode : uint
{
    Off = 0,

    /// The ground truth estimator: a horizon search that integrates visibility, which is
    /// closer to the real thing and costs more.
    GTAO = 1,

    /// The screen space one: hemisphere samples compared against the depth buffer.
    SSAO = 2,
}
