namespace Diligent.RenderGraph;

/// How bad a validation finding is.
///
/// An ERROR is a graph that will draw the wrong thing; a WARNING is one that will draw the right
/// thing wastefully.
public enum ValidationSeverity
{
    Warning,
    Error,
}
