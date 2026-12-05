namespace Diligent.Core;

/// How content is scaled to fit its region. Its cases are reflected: a settings editor offers
/// them by name.
public enum FitMode
{
    /// Fill the region, ignoring aspect. May distort.
    Stretch,

    /// Preserve aspect and fit inside, leaving bars on the short axis.
    Letterbox,

    /// Preserve aspect and fill the region, cropping the overflow by slicing the source.
    Crop,

    /// Letterbox with the scale floored to a whole number, for pixel art.
    IntegerScale,
}
