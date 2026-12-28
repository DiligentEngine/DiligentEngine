namespace Diligent.Materials;

/// Where a distortion's offset comes from.
public enum DistortionShape : uint
{
    /// The picture's own texture read as an offset map: red and green, a half centred, are the
    /// direction, and alpha masks it. A normal map's red and green read the same way.
    Texture = 0,

    /// Away from the centre, strongest on a ring at Radius and falling to nothing Width either
    /// side of it: a shock wave, grown by growing the radius.
    Ring = 1,

    /// Around the centre, strongest halfway out and falling to nothing at the centre and the
    /// edge: a vortex. A negative strength turns it the other way.
    Swirl = 2,
}
