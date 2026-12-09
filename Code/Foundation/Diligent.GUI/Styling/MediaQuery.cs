namespace Diligent.GUI;

/// How much contrast the user asks for (CSS's prefers-contrast).
public enum ContrastPreference : byte
{
    NoPreference,
    More,
    Less,
}

/// The environment a media query is evaluated against: the viewport, and what the host knows of
/// the user's preferences (its platform's dark mode, contrast and reduced-motion settings).
public partial struct MediaContext
{
}

public enum MediaFeatureType
{
    MinWidth,
    MaxWidth,
    MinHeight,
    MaxHeight,
    Width,
    Height,
    /// In dpi: 1dppx (1x) is 96dpi.
    MinResolution,
    MaxResolution,
    Resolution,
    /// orientation: portrait (height at least width).
    Portrait,
    Landscape,
    /// prefers-color-scheme.
    Dark,
    Light,
    /// prefers-contrast.
    ContrastMore,
    ContrastLess,
    /// prefers-contrast: no-preference.
    ContrastNone,
    /// (prefers-contrast): any preference.
    ContrastAny,
    /// prefers-reduced-motion: reduce.
    ReduceMotion,
    NoMotionPreference,
    /// input: pointer (the input kind in use, not a device's presence).
    InputPointer,
    InputKeyboard,
    InputPad,
}

public partial struct MediaFeature
{
}

/// A list of queries, any one of which matching matches; each a conjunction of feature tests,
/// perhaps negated. An empty list always matches; a query with a feature the GUI does not know
/// never does (CSS's "not all"), so a rule written for a feature it cannot test is not applied
/// everywhere.
public partial class MediaQuery
{
    private partial class Query
    {
    }
}
