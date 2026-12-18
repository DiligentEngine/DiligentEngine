using Diligent.Core;

namespace Diligent.Render;

/// The camera a view is rendered from.
///
/// The view matrix is the INVERSE of the camera entity's world matrix, and the position is
/// kept beside it because depth sorting and culling both want the eye in world space rather
/// than a matrix to invert again.
///
/// CONSTRUCT IT WITH `new`: the two matrices default to the identity and FarZ to a thousand,
/// and C# runs a struct's field initialisers only through a constructor, so a defaulted one is
/// all zeros, which is a view that projects nothing.
public struct ViewCamera
{
    public Float4x4 View = Float4x4.Identity();
    public Float4x4 Projection = Float4x4.Identity();
    public Float3 Position = new Float3(0, 0, 0);

    /// What a depth key is normalised against.
    public float FarZ = 1000.0f;

    /// How far behind Position the view draws from, along its view: an orthographic editor view
    /// pulled back to show what lies behind its eye's plane (the view matrix's origin is there;
    /// Position stays the eye). What reaches a distance from the eye, the shadows, reaches this
    /// much further from the draw eye.
    public float PullBack = 0.0f;

    public ViewCamera()
    {
    }

    /// What the projection says about itself, so no builder has to repeat it beside the matrix
    /// (and none can disagree with it): its kind, its planes, and an orthographic view's height
    /// in world units. FarZ above is the depth key's normaliser, set by the camera's builder.
    public readonly bool IsOrthographic => Projection.IsOrthographic;

    public readonly float NearPlane => Projection.ProjectionNearPlane;

    public readonly float FarPlane => Projection.ProjectionFarPlane;

    public readonly float OrthoHeight =>
        (IsOrthographic && (Projection.M[1][1] != 0.0f)) ? (2.0f / Projection.M[1][1]) : 0.0f;

    /// Row vector, so the view applies FIRST.
    public readonly Float4x4 ViewProjection => View * Projection;

    /// The world ray under `point` on this view, the point 0 to 1 across and down from the view's
    /// top left: from the near plane, its direction unit length, perspective or orthographic
    /// alike. `reach` is how far it runs to the far plane. A point outside 0 to 1 (over a letterbox
    /// bar) is a ray outside the view. Ask an UNJITTERED camera, as a pointer sees it.
    public readonly Ray RayThrough(Float2 point, out float reach)
    {
        Float4x4 inverse = Math.Inverse(ViewProjection);
        float ndcX = (point.X * 2.0f) - 1.0f;
        float ndcY = 1.0f - (point.Y * 2.0f);
        Float3 origin = Unproject(inverse, ndcX, ndcY, Diligent.Core.Projection.NdcDepthNear);
        Float3 along = Unproject(inverse, ndcX, ndcY, Diligent.Core.Projection.NdcDepthFar) - origin;
        reach = Math.Length(along);
        return new Ray(origin, (reach > 0.0f) ? (along / reach) : new Float3(0.0f, 0.0f, 1.0f));
    }

    /// The same, without how far it reaches.
    public readonly Ray RayThrough(Float2 point) => RayThrough(point, out _);

    private static Float3 Unproject(Float4x4 inverse, float x, float y, float depth)
    {
        Float4 clip = new Float4(x, y, depth, 1.0f) * inverse;
        float w = (clip.W != 0.0f) ? clip.W : 1.0f;
        return new Float3(clip.X / w, clip.Y / w, clip.Z / w);
    }
}
