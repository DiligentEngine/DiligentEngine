using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using Diligent.Spline;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Engine.Spline.Tests;

/// The authored curve as scene data, and the follower that walks it.
public sealed class SplineComponentTests
{
    /// What was authored comes back, and the DERIVED caches are rebuilt rather than stored.
    [Fact]
    public void SerializationRoundTripsThePointsAndRebuildsTheCaches()
    {
        // The manager owns the curve in a live scene; standing one up by hand here keeps the case
        // about the payload.
        SplineCurve authoredCurve = new SplineCurve();
        authoredCurve.Points.Add(new SplinePoint(new Float3(0, 0, 0)));
        SplinePoint middle = new SplinePoint(new Float3(5, 1, 0), SplineHandleMode.Broken)
        {
            InHandle = new Float3(-1, 0, 0),
            OutHandle = new Float3(1, 0, 0),
        };
        authoredCurve.Points.Add(middle);
        authoredCurve.Points.Add(new SplinePoint(new Float3(10, 0, 4)));
        authoredCurve.Closed = true;
        authoredCurve.UpdateAutoHandles();
        authoredCurve.RebuildArcLength();

        SplineComponent authored = new SplineComponent { Curve = authoredCurve };

        MemoryStream buffer = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
            authored.Serialize(writer);
            Assert.True(writer.IsOk);
        }

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        SplineCurve loadedCurve = new SplineCurve();
        SplineComponent loaded = new SplineComponent { Curve = loadedCurve };
        {
            BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
            loaded.Serialize(reader);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(3, loadedCurve.Points.Count);
        Assert.True(loadedCurve.Closed);
        Assert.True(Near(loadedCurve.Points[1].Position.X, 5.0f));
        Assert.True(Near(loadedCurve.Points[1].Position.Y, 1.0f));
        Assert.True(Near(loadedCurve.Points[1].InHandle.X, -1.0f));
        Assert.Equal(SplineHandleMode.Broken, loadedCurve.Points[1].Mode);

        // Rebuilt on read, so the loaded curve evaluates identically.
        Assert.True(Near(loadedCurve.Length, authoredCurve.Length));
        Float3 sampled = loadedCurve.Evaluate(1.5f);
        Float3 expected = authoredCurve.Evaluate(1.5f);
        Assert.True(Near(sampled.X, expected.X) && Near(sampled.Y, expected.Y)
            && Near(sampled.Z, expected.Z));
    }

    /// Add Component in the editor, or code: no points until the Initialize phase runs, which seeds
    /// a segment; a component that already has its points is left alone.
    [Fact]
    public void AddedBareItIsSeededAtItsFirstInitializeAndLoadedPointsAreKept()
    {
        using Scene scene = new Scene();
        SplineComponentManager splines = scene.AddSystem<SplineComponentManager>();

        EntityHandle bare = scene.CreateEntity("bare");
        Assert.Equal(0u, splines.Add(bare).PointCount());
        EntityHandle loaded = scene.CreateEntity("loaded");
        ref SplineComponent kept = ref splines.Add(loaded);
        foreach (float x in new float[] { 0.0f, 1.0f, 2.0f })
        {
            kept.Curve!.Points.Add(new SplinePoint(new Float3(x, 0.0f, 0.0f)));
        }

        scene.InitializePendingComponents();
        Assert.True(splines.Get(bare).PointCount() == 2, "the seed: a segment along local X");
        Assert.Equal(-1.0f, splines.Get(bare).Curve!.Points[0].Position.X);
        Assert.Equal(1.0f, splines.Get(bare).Curve!.Points[1].Position.X);
        Assert.True(splines.Get(bare).Curve!.Length > 1.9f, "caches rebuilt with the seed");
        Assert.Equal(3u, splines.Get(loaded).PointCount());
        Assert.Equal(0.0f, splines.Get(loaded).Curve!.Points[0].Position.X);

        // The inspector's rows: the loop flag goes through the curve and rebuilds its arc length.
        ref SplineComponent three = ref splines.Edit(loaded);
        three.Curve!.UpdateAutoHandles();
        three.Curve.RebuildArcLength();
        float open = three.Curve.Length;
        Assert.False(three.IsClosed());
        three.SetClosed(true);
        Assert.True(three.IsClosed());
        Assert.True(three.Curve.Length > open, "the closing segment is in the table now");
        three.SetClosed(false);
        Assert.True(Near(three.Curve.Length, open));
    }

    /// Every query answers in WORLD space: the points are stored entity local, and the entity
    /// transform is what places them.
    [Fact]
    public void TheQueriesAnswerInWorldSpace()
    {
        using Scene scene = new Scene("splines");
        SplineScene.AddSplineSceneManagers(scene);
        SplineComponentManager? manager = scene.GetSystem<SplineComponentManager>();
        Assert.NotNull(manager);

        EntityHandle entity = scene.CreateEntity("path");
        ref SplineComponent component = ref manager.Add(entity);
        component.Curve!.Points.Add(new SplinePoint(new Float3(0, 0, 0)));
        component.Curve.Points.Add(new SplinePoint(new Float3(10, 0, 0)));
        component.Curve.UpdateAutoHandles();
        component.Curve.RebuildArcLength();

        // Lifted five units, so a local answer and a world one cannot be confused.
        Transform placed = new Transform { Position = new Float3(0, 5, 0) };
        scene.SetLocalTransform(entity, placed);
        scene.UpdateTransforms();

        Assert.Equal(2, manager.PointCount(entity));
        Assert.False(manager.IsClosed(entity));
        Assert.True(Near(manager.Length(entity), 10.0f));

        SplineHit mid = manager.SampleAtDistance(entity, 5.0f);
        Assert.True(mid.Valid);
        Assert.True(Near(mid.Position.X, 5.0f, 0.05f) && Near(mid.Position.Y, 5.0f, 0.05f));
        Assert.True(Near(mid.Tangent.X, 1.0f) && Near(mid.Tangent.Y, 0.0f));

        SplineHit nearest = manager.ClosestPoint(entity, new Float3(3, 9, 0));
        Assert.True(nearest.Valid);
        Assert.True(Near(nearest.Position.X, 3.0f, 0.05f)
            && Near(nearest.Position.Y, 5.0f, 0.05f));

        // How far down the line the closest point is, and the distance a sample was asked at.
        Assert.True(Near(nearest.Distance, 3.0f, 0.06f), $"{nearest.Distance}");
        Assert.True(Near(mid.Distance, 5.0f, 0.005f), $"{mid.Distance}");

        // No spline on the entity gives the INVALID hit, zeroed, rather than an error.
        EntityHandle bare = scene.CreateEntity("bare");
        Assert.False(manager.SampleAt(bare, 0.5f).Valid);
        Assert.Equal(0.0f, manager.Length(bare));
    }

    [Fact]
    public void TheFollowerAdvancesAlignsAndStopsAtAnOpenEnd()
    {
        using Scene scene = new Scene("follow");
        MakePath(scene, out EntityHandle path, out EntityHandle mover);

        ref PathFollowComponent follow =
            ref scene.GetSystem<PathFollowComponentManager>()!.Add(mover);
        follow.Spline = new EntityRef(scene.GetEntityId(path));
        follow.Speed = 2.0f;
        follow.Loop = false;
        scene.UpdateTransforms();

        // Two units along +X.
        scene.Update(1.0f);
        Float3 afterOne = scene.GetWorldPosition(mover);
        Assert.True(Near(afterOne.X, 2.0f, 0.05f));
        Assert.True(Near(afterOne.Y, 0.0f));

        // Aligned: the follower's -Z points along the tangent.
        Transform transform = scene.GetLocalTransform(mover);
        Float3 forward = RotateVector(transform.Rotation, new Float3(0, 0, -1));
        Assert.True(Near(forward.X, 1.0f) && Near(forward.Y, 0.0f) && Near(forward.Z, 0.0f));

        // Past the end it clamps and stops rather than running on.
        for (int i = 0; i < 10; i++)
        {
            scene.Update(1.0f);
        }

        Assert.True(Near(scene.GetWorldPosition(mover).X, 10.0f));
        Assert.False(scene.GetSystem<PathFollowComponentManager>()!.Get(mover).Playing);
    }

    [Fact]
    public void ALoopingFollowerWrapsInsteadOfStopping()
    {
        using Scene scene = new Scene("follow_loop");
        MakePath(scene, out EntityHandle path, out EntityHandle mover);

        ref PathFollowComponent follow =
            ref scene.GetSystem<PathFollowComponentManager>()!.Add(mover);
        follow.Spline = new EntityRef(scene.GetEntityId(path));
        follow.Speed = 4.0f;
        follow.Loop = true;
        scene.UpdateTransforms();

        // Twelve units, which wraps to two.
        scene.Update(3.0f);
        Assert.True(Near(scene.GetWorldPosition(mover).X, 2.0f, 0.05f));
        Assert.True(scene.GetSystem<PathFollowComponentManager>()!.Get(mover).Playing);
    }

    private static bool Near(float a, float b, float epsilon = 0.01f) => Abs(a - b) <= epsilon;

    /// Builds a scene with a straight ten unit path and a follower on it.
    private static void MakePath(Scene scene, out EntityHandle path, out EntityHandle mover)
    {
        SplineScene.AddSplineSceneManagers(scene);
        scene.SetSimulationEnabled(true);

        path = scene.CreateEntity("path");
        ref SplineComponent spline = ref scene.GetSystem<SplineComponentManager>()!.Add(path);
        spline.Curve!.Points.Add(new SplinePoint(new Float3(0, 0, 0)));
        spline.Curve.Points.Add(new SplinePoint(new Float3(10, 0, 0)));
        spline.Curve.UpdateAutoHandles();
        spline.Curve.RebuildArcLength();

        mover = scene.CreateEntity("mover");
    }
}
