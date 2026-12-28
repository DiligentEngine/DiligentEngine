using System.Runtime.InteropServices;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Particles;

/// ONE packed billboard, laid out to match the particle shader's instance inputs exactly.
///
/// A hundred and twelve bytes. The layout is the contract with the vertex shader rather than
/// anything the simulation cares about, which is why it is packed here and not in the sim: the
/// vertex layout reads it as seven float4s at locations nought to six (ParticleRenderer's
/// billboard pipeline), and particle_common.hlsli unpacks each into the fields named here, so
/// their offsets are the shader's contract.
[StructLayout(LayoutKind.Sequential)]
public struct ParticleBillboardInstance
{
    /// The world centre.
    public Float3 Position = new Float3(0, 0, 0);

    public float Width;
    public float Height;

    /// The camera facing roll, in radians.
    public float Rotation;

    /// The orientation mode's ordinal, as a float (the shader rounds it).
    public float Mode;

    /// The soft particle fade band; nought is off.
    public float SoftDistance;

    /// Linear (decoded from the simulated sRGB colour), with any premultiplication already
    /// done by the simulation.
    public Float4 Color = new Float4(1, 1, 1, 1);

    /// The flipbook cell: the minimum in the first two lanes and the size in the last two.
    public Float4 UvRect = new Float4(0, 0, 1, 1);

    /// The world velocity.
    public Float3 Velocity = new Float3(0, 0, 0);

    /// The stretch scale. Nought is a plain billboard rather than a stretched one.
    public float Stretch;

    /// How far toward the camera its depth is tested, in world units; nought is where it is.
    public float DepthBias;

    /// The distortion's shape's ordinal, as a float (the shader rounds it). The distortion
    /// fields are the renderer's to fill, for a distorting system's draw alone.
    public float DistortionShape;

    /// How far the offset map has slid, kept within one repeat.
    public Float2 DistortionScroll = new Float2(0, 0);

    public float DistortionStrength;
    public float DistortionRadius;
    public float DistortionWidth;
    public float Pad0;

    public ParticleBillboardInstance()
    {
    }

    /// A particle's colour as simulated (authored sRGB: the effect's colours, curves and trail
    /// colour, interpolated as entered, so a gradient moves evenly to the eye) decoded to
    /// linear for the renderer. Applied where the colour leaves the simulation: billboards,
    /// trails, mesh tints and particle lights.
    public static Float4 ColorToLinear(Float4 c)
    {
        Color l = ToLinear(new Color(c.X, c.Y, c.Z, c.W));
        return new Float4(l.R, l.G, l.B, l.A);
    }
}
