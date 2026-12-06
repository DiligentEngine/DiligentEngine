using Diligent.Core;

namespace Diligent.VG;

/// One colour at a normalised offset along a gradient.
[NoAlloc]
public struct GradientStop
{
    /// Zero at the start of the gradient, one at its end.
    public float Offset;

    public Color Color;

    /// White at offset zero, as the Beef's field initialisers said. C# runs no constructor for
    /// `default`, so a stop is asked for with `new`.
    public GradientStop()
    {
        Offset = 0.0f;
        Color = Color.White;
    }

    public GradientStop(float offset, Color color)
    {
        Offset = offset;
        Color = color;
    }
}
