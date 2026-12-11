using System.Collections.Generic;
using Diligent.Core;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Physics.Tests;

/// Static capsules from a scene's sources (a forest's trunks): solid bodies owned by no entity,
/// found by their group, and built late for a source that was not ready at the start.
[Collection("EnginePhysics")]
public sealed class PhysicsStaticCapsuleTests
{
    /// A character driven at a trunk stops against it; the trunk is found in its group (no entity,
    /// the capsule's centre) and not beside it or in another group.
    [Fact]
    public void ATrunkStopsACharacterAndIsFoundByItsGroup()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        TrunkSource trunks = play.Scene.AddSystem<TrunkSource>();
        trunks.Add(new Float3(4.0f, 0.0f, 0.0f), 0.3f, 4.0f, 5);
        _ = play.AddFloor();
        EntityHandle hero = play.Scene.CreateEntity("hero");
        play.Scene.SetLocalPosition(hero, new Float3(0.0f, 0.9f, 0.0f));
        _ = play.Characters.Add(hero);
        play.Start();
        Assert.Equal(3, play.Physics.BodyCount);

        play.Step(30);
        play.Characters.Edit(hero).MoveVelocity = new Float3(3.0f, 0.0f, 0.0f);
        play.Step(120);
        play.Settle();
        float x = play.Scene.GetWorldPosition(hero).X;
        Assert.True((x > 2.5f) && (x < (4.0f - 0.3f - 0.3f)),
            $"the character stopped at the trunk, at {x}");

        PhysicsHit found = play.Physics.NearestOverlap(new Float3(4.0f, 1.0f, 0.5f), 0.5f, 1u << 5);
        Assert.True(found.Hit, "the trunk, in its group");
        Assert.Equal(EntityHandle.Invalid, found.Entity);

        // The capsule's centre: half its height above its foot.
        Assert.True(Near(found.Position.X, 4.0f, 0.01f));
        Assert.True(Near(found.Position.Y, 2.0f, 0.01f));
        Assert.False(play.Physics.NearestOverlap(new Float3(4.0f, 1.0f, 2.0f), 0.5f, 1u << 5).Hit,
            "beside it: nothing");
        Assert.False(play.Physics.NearestOverlap(new Float3(4.0f, 1.0f, 0.5f), 0.5f, 1u << 6).Hit,
            "another group: nothing");
        List<EntityHandle> listed = [];
        play.Physics.OverlapSphere(new Float3(4.0f, 1.0f, 0.5f), 0.5f, listed, 1u << 5);
        Assert.Empty(listed);
    }

    /// A short trunk is a sphere sitting on its foot; a zero radius is no body at all.
    [Fact]
    public void AShortTrunkIsASphereOnItsFootAndANoughtRadiusIsNothing()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        TrunkSource trunks = play.Scene.AddSystem<TrunkSource>();
        trunks.Add(new Float3(0.0f, 0.0f, 0.0f), 0.5f, 0.6f, 1);
        trunks.Add(new Float3(10.0f, 0.0f, 0.0f), 0.0f, 3.0f, 1);
        play.Start();
        Assert.Equal(1, play.Physics.BodyCount);
        PhysicsHit found = play.Physics.NearestOverlap(new Float3(0.0f, 0.5f, 0.0f), 0.1f, 1u << 1);
        Assert.True(found.Hit && Near(found.Position.Y, 0.5f, 0.01f),
            "the sphere's centre is a radius above the foot");
    }

    /// A source not ready at the start is asked again each step; once ready, it is solid and asked
    /// no more. A stop drops the bodies and the wait.
    [Fact]
    public void ASourceNotReadyAtTheStartIsSolidOnceItIs()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        TrunkSource trunks = play.Scene.AddSystem<TrunkSource>();
        trunks.Add(new Float3(0.0f, 0.0f, 0.0f), 0.3f, 4.0f, 2);
        trunks.Ready = false;
        play.Start();
        Assert.Equal(1, trunks.Asks);
        Assert.Equal(0, play.Physics.BodyCount);

        play.Step(3);
        Assert.Equal(4, trunks.Asks);
        Assert.Equal(0, play.Physics.BodyCount);
        trunks.Ready = true;
        play.Step();
        Assert.Equal(1, play.Physics.BodyCount);
        Assert.True(play.Physics.NearestOverlap(new Float3(0.0f, 2.0f, 0.0f), 0.5f, 1u << 2).Hit);
        play.Step(3);
        Assert.Equal(5, trunks.Asks);

        play.Scene.Stop();
        Assert.Equal(0, play.Physics.BodyCount);
    }

    private static bool Near(float a, float b, float epsilon = 0.001f) =>
        PhysicsPlayScene.Near(a, b, epsilon);

    /// A stand-in for vegetation: a fixed set of trunks, ready or not as the test says.
    private sealed class TrunkSource : SceneSystem, IStaticColliderSource
    {
        public bool Ready = true;
        public int Asks;

        public List<StaticCapsule> Trunks { get; } = [];

        public override IStaticColliderSource AsStaticColliderSource => this;

        public bool CollectStaticCapsules(Scene scene, List<StaticCapsule> outCapsules)
        {
            System.ArgumentNullException.ThrowIfNull(outCapsules);

            Asks++;
            if (!Ready)
            {
                return false;
            }

            outCapsules.AddRange(Trunks);
            return true;
        }

        public void Add(Float3 foot, float radius, float height, byte group) =>
            Trunks.Add(new StaticCapsule
            {
                Foot = foot,
                Radius = radius,
                Height = height,
                Group = group,
            });
    }
}
