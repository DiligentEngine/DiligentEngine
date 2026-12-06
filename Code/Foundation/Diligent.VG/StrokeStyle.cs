using Diligent.Core;

namespace Diligent.VG;

/// How a path is stroked.
[NoAlloc]
public struct StrokeStyle
{
    /// In pixels.
    public float Width;

    public VGLineCap Cap;

    public VGLineJoin Join;

    /// The ratio of miter length to stroke width past which a miter becomes a bevel. A shallow
    /// enough angle produces an arbitrarily long spike without it.
    public float MiterLimit;

    public float DashOffset;

    /// A one pixel butt-capped miter join, as the Beef's field initialisers said. C# runs no
    /// constructor for `default`, where a zero width stroke would draw nothing and a zero miter
    /// limit would bevel every corner.
    public StrokeStyle()
    {
        Width = 1.0f;
        Cap = VGLineCap.Butt;
        Join = VGLineJoin.Miter;
        MiterLimit = 4.0f;
        DashOffset = 0.0f;
    }

    public StrokeStyle(float width)
        : this() => Width = width;

    public StrokeStyle(float width, VGLineCap cap, VGLineJoin join, float miterLimit = 4.0f)
        : this()
    {
        Width = width;
        Cap = cap;
        Join = join;
        MiterLimit = miterLimit;
    }
}
