using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.VG;

/// One corner of an analytic box (VGContext.DrawBox, VGDrawMode.Box).
///
/// Every vertex carries the whole box, so the fragment shader evaluates its fill and border from
/// one signed distance with no tessellation. Local is the point relative to the box's centre in
/// the box's own units, which interpolated stays exact under any affine transform; the rest is the
/// same at every corner.
[StructLayout(LayoutKind.Sequential)]
[NoAlloc]
public struct VGBoxVertex
{
    /// The stride the box pipeline's vertex layout declares: 8 + 8 + 8 + 16 + 16 + 16 + 4 * 16.
    public const int SizeInBytes = 136;

    /// The device position: the box's quad, grown for the antialiasing ramp.
    public Float2 Position;

    /// Relative to the box's centre, in box units.
    public Float2 Local;

    /// Half the box's size, in box units.
    public Float2 HalfSize;

    /// The corner radii: top left, top right, bottom right, bottom left.
    public Float4 Radii;

    /// The border widths: top, right, bottom, left.
    public Float4 Borders;

    /// The fill, authored sRGB with the opacity applied.
    public Color Fill;

    /// The border's colour on the top, drawn over the fill.
    public Color BorderTop;

    public Color BorderRight;

    public Color BorderBottom;

    public Color BorderLeft;
}
