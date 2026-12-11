namespace Diligent.Engine.Render;

/// A shared Environment Profile: the values a scene's environment takes while its source is
/// Profile. The loaded asset, so a change to it is in memory and seen by every scene of the run
/// that shares it.
public sealed class EnvironmentProfile
{
    /// The block's source and profile are unused here: a profile is the source.
    ///
    /// The block the scene reads while its source is this profile: a class, as the settings
    /// seam needs, so the asset's values are written into it rather than replaced.
    public EnvironmentSettings Values { get; } = new EnvironmentSettings();
}

/// A shared Post Process Profile: the values a scene's post settings take while its source is
/// Profile.
public sealed class PostProcessProfile
{
    public PostProcessSettings Values { get; } = new PostProcessSettings();
}

/// A Render Quality: one quality level a project offers, what the scenes' look costs on it.
public sealed class RenderQualityLevel
{
    public RenderQualitySettings Values { get; } = new RenderQualitySettings();
}
