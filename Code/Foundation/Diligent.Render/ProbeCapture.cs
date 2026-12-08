using Diligent.Core;

namespace Diligent.Render;

/// The cameras a reflection probe captures its six faces with.
///
/// The two face tables are static readonly arrays where the Beef had fixed ones: nothing here
/// is a struct field, so there is no inline storage to preserve, and a single shared allocation
/// is what a static class wants.
public static class ProbeCapture
{
    /// A capture face resolves under its own view index, far above any real view count, so
    /// its per view cache slots never collide with, and thrash, the real views'.
    public const uint ViewIndexBase = 64;

    private static readonly Float3[] Directions =
    [
        new Float3(1, 0, 0), new Float3(-1, 0, 0), new Float3(0, 1, 0),
        new Float3(0, -1, 0), new Float3(0, 0, 1), new Float3(0, 0, -1),
    ];

    private static readonly Float3[] Ups =
    [
        new Float3(0, 1, 0), new Float3(0, 1, 0), new Float3(0, 0, -1),
        new Float3(0, 0, 1), new Float3(0, 1, 0), new Float3(0, 1, 0),
    ];

    /// A right angle camera looking along one face from the probe's centre.
    ///
    /// RIGHT HANDED, so the winding is right and back face culling still works. That leaves
    /// the faces horizontally mirrored against the cube sampler, and the mirror is corrected
    /// in image space by a flip blit rather than in the camera: negating a camera axis would
    /// flip the winding and break the culling.
    public static ViewCamera FaceCamera(Float3 center, uint face, float nearZ, float farZ)
    {
        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(center, center + Directions[face], Ups[face]),
            Projection = Float4x4.PerspectiveFovRH(1.57079633f, 1.0f, nearZ, farZ),
            Position = center,
            FarZ = farZ,
        };

        return camera;
    }
}
