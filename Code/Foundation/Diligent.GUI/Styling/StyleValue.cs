namespace Diligent.GUI;

/// The filter functions the GUI draws (through VG's layers): a Gaussian blur so far. Others
/// (brightness, drop-shadow, ...) need a colour pass VG does not have yet, so a list naming one
/// does not parse.
public enum FilterKind : byte
{
    /// Amount: the Gaussian's standard deviation, a length.
    Blur,
}

public enum TransformKind : byte
{
    /// A, B: lengths (percentages of the element's own size).
    Translate,
    /// Angle.
    Rotate,
    /// ScaleX, ScaleY.
    Scale,
    /// Angle (x), AngleY.
    Skew,
    /// M: a, b, c, d, e, f.
    Matrix,
}

public enum GradientKind : byte
{
    Linear,
    Radial,
    Conic,
}

public enum BackgroundKind : byte
{
    Color,
    Gradient,
    Image,
}
