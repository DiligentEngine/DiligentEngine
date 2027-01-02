namespace Diligent.Materials;

using System;
using Diligent.Core;

/// How a distorting draw moves the picture behind it: shared by every kind of draw that can
/// distort, which carries it into its instance data.
public struct Distortion
{
    public DistortionShape Shape = DistortionShape.Texture;

    /// How far the picture behind appears to move, in world units measured on the surface, at
    /// the shape's strongest. A game animates it; negative pulls the other way.
    public float Strength = 0.1f;

    /// Texture coordinates per second the offset map slides by, so a flow map flows.
    public Float2 Scroll = new Float2(0, 0);

    /// The ring's centre line, from the centre (0) to the edge (1) of the surface.
    public float Radius = 0.5f;

    /// The ring's width either side of its centre line, in the same units.
    public float Width = 0.25f;

    public Distortion()
    {
    }

    /// How far the offset map has slid after `seconds`, kept within one repeat so the precision
    /// does not wear away as time grows.
    public readonly Float2 SlidAt(float seconds)
    {
        float x = Scroll.X * seconds;
        float y = Scroll.Y * seconds;
        return new Float2(x - MathF.Floor(x), y - MathF.Floor(y));
    }
}
