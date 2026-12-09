namespace Diligent.GUI;

/// How much contrast the user asks for (CSS's prefers-contrast).
public enum ContrastPreference : byte
{
    NoPreference,
    More,
    Less,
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
