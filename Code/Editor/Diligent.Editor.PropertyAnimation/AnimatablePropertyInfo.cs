using Diligent.PropertyAnimation;

namespace Diligent.Editor.PropertyAnimation;

/// One animatable leaf property of a target (a component, a scene's settings): the track seed
/// (source, target, dotted property path, value kind) that "add track from selection" turns into a
/// track.
public sealed class AnimatablePropertyInfo
{
    public AnimatablePropertyInfo()
    {
    }

    public AnimatablePropertyInfo(string source, string target, string propertyPath,
        TrackValueKind kind)
    {
        Source = source;
        Target = target;
        PropertyPath = propertyPath;
        Kind = kind;
    }

    public string Source { get; set; } = PropertyTargetSources.Component;

    public string Target { get; set; } = string.Empty;

    public string PropertyPath { get; set; } = string.Empty;

    public TrackValueKind Kind { get; set; } = TrackValueKind.Float;

    public AnimatablePropertyInfo Clone() =>
        new AnimatablePropertyInfo(Source, Target, PropertyPath, Kind);
}
