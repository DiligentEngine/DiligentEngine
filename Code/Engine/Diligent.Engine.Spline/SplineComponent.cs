using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using Diligent.Spline;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Spline;

/// An authorable curve as scene DATA, and nothing more.
///
/// Data only on purpose: there is no tick and no subsystem. Consumers evaluate it, path follow
/// first among them, and the editor's spline tool authors it. The manager exists so it serializes
/// and rides scene composition.
[SerializableComponent("spline")]
[DisplayName("Spline")]
[Category("Utility")]
[Description("Holds a curve of points, open or closed, for paths and followers; shape it with the spline tool.")]
public struct SplineComponent : ISerializable
{
    /// The curve the manager makes for this component. BORROWED in the Beef, where a component is
    /// a struct in a packed pool that cannot own heap data; a managed reference rides the pool's
    /// copies, so this one is simply the curve.
    public SplineCurve? Curve;

    public SplineComponent()
    {
    }

    // The inspector's rows (points are authored in the viewport by the spline tool): the loop flag,
    // through the curve so its arc length table follows, and the point count.

    [InspectorProperty("closed", "SetClosed")]
    public readonly bool IsClosed() => Curve?.Closed ?? false;

    public void SetClosed(bool closed)
    {
        if ((Curve != null) && (Curve.Closed != closed))
        {
            Curve.Closed = closed;
            Curve.RebuildArcLength();
        }
    }

    [InspectorProperty("pointCount")]
    public readonly uint PointCount() => (uint)(Curve?.Points.Count ?? 0);

    /// What a spline added with no points starts as: a short segment along the entity's local X, so
    /// the viewport tool has points to grab and the gizmo shows a curve at once. Also the runtime's
    /// answer for code that adds the component bare.
    public static void SeedDefault(SplineCurve curve)
    {
        ArgumentNullException.ThrowIfNull(curve);
        curve.Points.Add(new SplinePoint(new Float3(-1.0f, 0.0f, 0.0f)));
        curve.Points.Add(new SplinePoint(new Float3(1.0f, 0.0f, 0.0f)));
        curve.UpdateAutoHandles();
        curve.RebuildArcLength();
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);
        if (Curve == null)
        {
            return;
        }

        // Written by hand rather than through SerializeList: a point describes ITSELF, and the list
        // helper routes every element through the value dispatcher, which has no case for a self
        // serializing struct.
        ar.Key("points");
        uint count = (uint)Curve.Points.Count;
        ar.BeginArray(ref count);
        if (ar.Mode == SerializeMode.Read)
        {
            Curve.Points.Clear();
            Curve.Points.EnsureCapacity((int)count);
            for (uint i = 0; i < count; i++)
            {
                SplinePoint point = new SplinePoint();
                point.Serialize(ar);
                Curve.Points.Add(point);
            }
        }
        else
        {
            for (int i = 0; i < Curve.Points.Count; i++)
            {
                SplinePoint point = Curve.Points[i];
                point.Serialize(ar);
            }
        }

        ar.EndArray();

        bool closed = Curve.Closed;
        SerializeValue(ar, "closed", ref closed);
        Curve.Closed = closed;

        // The stored handles are authoritative, so only the DERIVED caches rebuild.
        if (ar.Mode == SerializeMode.Read)
        {
            Curve.RebuildArcLength();
        }
    }
}
