using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Physics;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Engine.Physics.Tests;

/// The scene level queries: what a ray or a swept sphere meets, what overlaps a point, and how
/// heavy the world is. They are on the system itself, and these are its four cases.
[Collection("EnginePhysics")]
public sealed class PhysicsSceneQueryTests
{
    [Fact]
    public void RayCastAnswersAnExplicitHitWithNoStoredState()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();

        // Resting on the floor, top face at y = 1.
        EntityHandle box = play.AddBox(0.5f);
        play.Start();
        play.Step(10);

        // Straight down from y = 5: the box top at y = 1 is four units away.
        PhysicsHit hit = play.Physics.RayCast(new Float3(0, 5, 0), new Float3(0, -1, 0), 20.0f);
        Assert.True(hit.Hit, "the ray struck the box");
        Assert.True(Near(hit.Distance, 4.0f, 0.08f), $"distance {hit.Distance}");
        Assert.True(Near(hit.Position.Y, 1.0f, 0.02f), "the hit sits on the top face");
        Assert.True(Near(hit.Normal.Y, 1.0f, 0.01f), "the top face's normal points up");
        Assert.Equal(box, hit.Entity);
        Assert.Equal(2, play.Physics.BodyCount);

        // A miss is explicit rather than stale: no hit, distance -1, no entity.
        PhysicsHit miss = play.Physics.RayCast(new Float3(0, 100, 0), new Float3(0, 1, 0), 1.0f);
        Assert.False(miss.Hit);
        Assert.Equal(-1.0f, miss.Distance);
        Assert.Equal(EntityHandle.Invalid, miss.Entity);
    }

    /// A hit names the physical material of the body it struck: what a game sounds a step by. A
    /// floor of one material and a box with none; a ray down onto each reads what it stands on, and
    /// a miss reads nil.
    [Fact]
    public void AHitNamesTheStruckBodysPhysicalMaterial()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        EntityHandle floor = play.AddFloor();
        Guid wood = new Guid(0x77, 0x00d, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        play.Bodies.Edit(floor).Material.SetId(wood);

        // At x = 0, no material.
        _ = play.AddBox(0.5f);
        play.Start();
        play.Step(10);

        PhysicsHit onFloor =
            play.Physics.RayCast(new Float3(3, 5, 0), new Float3(0, -1, 0), 20.0f);
        Assert.True(onFloor.Hit, "the ray struck the floor");
        Assert.Equal(wood, onFloor.Material);
        PhysicsHit onBox = play.Physics.RayCast(new Float3(0, 5, 0), new Float3(0, -1, 0), 20.0f);
        Assert.True(onBox.Hit, "the ray struck the box");
        Assert.Equal(Guid.Empty, onBox.Material);
        Assert.Equal(Guid.Empty,
            play.Physics.RayCast(new Float3(0, 100, 0), new Float3(0, 1, 0), 1.0f).Material);
    }

    [Fact]
    public void SphereCastSweepsAVolumeAndHitsEarlierThanARay()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();
        EntityHandle box = play.AddBox(0.5f);
        play.Start();
        play.Step(10);

        // A sphere of radius 0.5 touches the top face when its centre reaches y = 1.5, so the
        // sweep from y = 5 stops at 3.5 where a point ray needs the full 4.
        PhysicsHit swept =
            play.Physics.SphereCast(new Float3(0, 5, 0), new Float3(0, -1, 0), 20.0f, 0.5f);
        Assert.True(swept.Hit);
        Assert.Equal(box, swept.Entity);
        Assert.True(Near(swept.Distance, 3.5f, 0.1f), $"swept distance {swept.Distance}");

        PhysicsHit ray = play.Physics.RayCast(new Float3(0, 5, 0), new Float3(0, -1, 0), 20.0f);
        Assert.True(swept.Distance < ray.Distance,
            "the volume meets the box before the point does");

        Assert.False(
            play.Physics.SphereCast(new Float3(0, 100, 0), new Float3(0, 1, 0), 1.0f, 0.5f).Hit,
            "a clear sweep misses");
    }

    [Fact]
    public void NearestOverlapPicksTheClosestBodyAndHonoursTheGroupMask()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        EntityHandle nearBox = AddStaticBox(play, new Float3(2, 0, 0), 3);

        // Farther, same group.
        _ = AddStaticBox(play, new Float3(6, 0, 0), 3);
        play.Start();
        play.Step(1);

        // A sphere big enough for both: the nearer body origin wins, and Distance is to it.
        PhysicsHit h = play.Physics.NearestOverlap(new Float3(0, 0, 0), 8.0f);
        Assert.True(h.Hit);
        Assert.Equal(nearBox, h.Entity);
        Assert.True(Near(h.Position.X, 2.0f, 0.01f), "Position is the body's origin");
        Assert.True(Near(h.Distance, 2.0f, 0.02f));

        // Exclude group 3 and nothing remains; both boxes are group 3.
        Assert.False(play.Physics.NearestOverlap(new Float3(0, 0, 0), 8.0f, ~(1u << 3)).Hit,
            "the group mask filters both out");

        // A sphere reaching neither.
        Assert.False(play.Physics.NearestOverlap(new Float3(0, 0, 0), 1.0f).Hit);
    }

    [Fact]
    public void OverlapSphereAnswersTheFullSet()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        EntityHandle a = AddStaticBox(play, new Float3(2, 0, 0), 3);
        EntityHandle b = AddStaticBox(play, new Float3(6, 0, 0), 3);
        play.Start();
        play.Step(1);

        List<EntityHandle> all = [];
        play.Physics.OverlapSphere(new Float3(0, 0, 0), 8.0f, all);
        Assert.Equal(2, all.Count);

        // Both present; the order is the broadphase's and not promised.
        Assert.True(all.Contains(a) && all.Contains(b), "both entities, each live");

        // A mask excluding their group answers an empty set, and the list is CLEARED first.
        play.Physics.OverlapSphere(new Float3(0, 0, 0), 8.0f, all, ~(1u << 3));
        Assert.Empty(all);
    }

    private static bool Near(float a, float b, float epsilon) => Abs(a - b) <= epsilon;

    private static EntityHandle AddStaticBox(PhysicsPlayScene play, Float3 at, byte group)
    {
        EntityHandle e = play.Scene.CreateEntity("b");
        play.Scene.SetLocalPosition(e, at);
        ref RigidBodyComponent b = ref play.Bodies.Add(e);
        b.Motion = MotionKind.Static;
        b.Layer = PhysicsLayer.Static;
        b.HalfExtents = new Float3(0.5f, 0.5f, 0.5f);
        b.CollisionGroup = group;
        return e;
    }
}
