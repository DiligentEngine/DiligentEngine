namespace Diligent.GUI;

public partial struct ShadowValue
{
}

/// The filter functions the GUI draws (through VG's layers): a Gaussian blur so far. Others
/// (brightness, drop-shadow, ...) need a colour pass VG does not have yet, so a list naming one
/// does not parse.
public enum FilterKind : byte
{
    /// Amount: the Gaussian's standard deviation, a length.
    Blur,
}

public partial struct FilterFunction
{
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

public partial struct TransformFunction
{
}

public partial struct TransformOriginValue
{
}

public enum GradientKind : byte
{
    Linear,
    Radial,
    Conic,
}

public partial struct GradientStopValue
{
}

/// A class, not a struct: it owns its stop list. Set copies another one deeply.
public partial class GradientValue
{
}

public enum BackgroundKind : byte
{
    Color,
    Gradient,
    Image,
}

/// A class, not a struct: it owns its gradient and its image path. Set copies another one
/// deeply.
public partial class BackgroundLayer
{
}

/// What StyleValue.bf keeps out of the public surface: the transform functions' argument
/// readers and the angle units' test.
internal static partial class StyleValueDetail
{
}
