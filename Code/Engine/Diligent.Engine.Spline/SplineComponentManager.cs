using Diligent.Core;
using Diligent.Scenes;
using Diligent.Spline;
using static Diligent.Core.Math;

namespace Diligent.Engine.Spline;

/// The pool of authored curves.
///
/// It makes the curve each component points at. The Beef also FREED it here, a component being a
/// struct in a packed pool that cannot own heap data itself; a managed curve needs no freeing, so
/// the destroy hook only lets it go.
public sealed class SplineComponentManager : SerializableComponentManager<SplineComponent>
{
    /// BORROWED: the scene owns this manager. Needed because every query answers in WORLD space,
    /// and the entity transform is what places the curve.
    private Scene? m_scene;

    public override void OnSceneCreate(Scene scene) => m_scene = scene;

    // ---- queries -----------------------------------------------------------------------------
    //
    // They live on the manager rather than on a facade bound to a scene: it already owns the
    // components and knows the scene, so a facade's scene argument and its "is this my scene" guard
    // would have nothing left to do.
    //
    // Points are stored ENTITY LOCAL and every answer is world space: the entity transform is what
    // places the curve.

    /// The curve length, or nought when the entity carries no spline.
    public float Length(EntityHandle entity) =>
        Has(entity) ? (Get(entity).Curve?.Length ?? 0.0f) : 0.0f;

    public int PointCount(EntityHandle entity) =>
        Has(entity) ? (Get(entity).Curve?.Points.Count ?? 0) : 0;

    public bool IsClosed(EntityHandle entity) =>
        Has(entity) && (Get(entity).Curve?.Closed ?? false);

    /// Samples at the curve PARAMETER, which runs to the segment count and wraps on a closed curve.
    public SplineHit SampleAt(EntityHandle entity, float t)
    {
        SplineCurve? curve = CurveOf(entity);
        if ((curve == null) || (m_scene == null))
        {
            return new SplineHit();
        }

        return MakeHit(curve, t, m_scene.GetWorldMatrix(entity));
    }

    /// Samples at a DISTANCE along the curve, which is evenly spaced where the parameter is not:
    /// the arc length table is what makes the difference.
    public SplineHit SampleAtDistance(EntityHandle entity, float distance)
    {
        SplineCurve? curve = CurveOf(entity);
        if ((curve == null) || (m_scene == null))
        {
            return new SplineHit();
        }

        return MakeHit(curve, curve.DistanceToT(distance), m_scene.GetWorldMatrix(entity));
    }

    /// The point on the curve nearest a WORLD position.
    public SplineHit ClosestPoint(EntityHandle entity, Float3 world)
    {
        SplineCurve? curve = CurveOf(entity);
        if ((curve == null) || (m_scene == null))
        {
            return new SplineHit();
        }

        Float4x4 toWorld = m_scene.GetWorldMatrix(entity);

        // The query point goes INTO curve space, and the sample comes back out of it.
        Float3 local = TransformPoint(world, Inverse(toWorld));
        SplineSample sample = curve.ClosestPoint(local);
        return MakeHit(curve, sample.T, toWorld);
    }

    protected override void OnComponentCreated(ref SplineComponent component, EntityHandle entity) =>
        component.Curve = new SplineCurve();

    /// A component that reaches its first Initialize phase with NO points was added bare (the
    /// editor's Add Component, code): it is seeded. A loaded or spawned one has its points by then
    /// and is left alone.
    protected override void OnComponentInitialized(ref SplineComponent component,
        EntityHandle entity)
    {
        if ((component.Curve != null) && (component.Curve.Points.Count == 0))
        {
            SplineComponent.SeedDefault(component.Curve);
        }
    }

    protected override void OnComponentDestroyed(ref SplineComponent component,
        EntityHandle entity) => component.Curve = null;

    private SplineCurve? CurveOf(EntityHandle entity) => Has(entity) ? Get(entity).Curve : null;

    private static SplineHit MakeHit(SplineCurve curve, float t, Float4x4 toWorld)
    {
        SplineHit hit = new SplineHit
        {
            Valid = true,
            T = t,
            Distance = curve.TToDistance(t),
            Position = TransformPoint(curve.Evaluate(t), toWorld),
            Tangent = Normalized(TransformDirection(curve.Tangent(t), toWorld)),
        };
        return hit;
    }
}
