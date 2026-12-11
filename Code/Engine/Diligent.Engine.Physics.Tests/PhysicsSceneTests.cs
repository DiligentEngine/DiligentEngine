using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Physics;
using Diligent.Physics.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Engine.Physics.Tests;

/// The scene to world bridge: components become bodies when the scene starts, the fixed step
/// simulates them, and the render frame reads interpolated poses.
[Collection("EnginePhysics")]
public sealed class PhysicsSceneTests
{
    [Fact]
    public void ComponentsBuildBodiesAtStartAndDynamicsLand()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();
        EntityHandle box = play.AddBox(5.0f);
        play.Start();

        Assert.NotNull(play.Physics.World);
        Assert.Equal(2, play.Physics.World.BodyCount);

        play.Step(240);
        play.Settle();

        // Resting on the floor, its own half extent above the surface.
        Assert.True(Near(play.Scene.GetWorldPosition(box).Y, 0.5f, 0.05f));

        // Stopping tears the world down and clears the handles with it.
        play.Scene.Stop();
        Assert.Null(play.Physics.World);
        Assert.False(play.Bodies.Get(box).Body.IsValid);
    }

    /// The interpolation reads the double buffer: nought is the previous pose, one the current, and
    /// a half is exactly between them.
    [Fact]
    public void InterpolationBlendsBetweenTheLastTwoFixedPoses()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();

        // Free fall, with no floor to land on.
        EntityHandle box = play.AddBox(10.0f);
        play.Start();

        // Long enough to be moving properly.
        play.Step(30);

        float previous = play.Bodies.Get(box).PrevPosition.Y;
        float current = play.Bodies.Get(box).CurrPosition.Y;
        Assert.True(previous > current);

        play.Settle(0.0f);
        Assert.True(Near(play.Scene.GetWorldPosition(box).Y, previous));

        play.Settle(1.0f);
        Assert.True(Near(play.Scene.GetWorldPosition(box).Y, current));

        play.Settle(0.5f);
        Assert.True(Near(play.Scene.GetWorldPosition(box).Y, (previous + current) * 0.5f));
    }

    /// A KINEMATIC body follows the scene, and what rests on it is carried along by friction rather
    /// than left behind.
    [Fact]
    public void KinematicBodiesFollowTheSceneAndCarryWhatRestsOnThem()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        EntityHandle platform = play.AddBox(0.0f, MotionKind.Kinematic);
        EntityHandle rider = play.AddBox(1.5f);
        play.Start();

        // Land the rider first.
        play.Step(120);

        // Then slide the platform two units over two seconds.
        for (int i = 0; i < 120; i++)
        {
            Transform transform = play.Scene.GetLocalTransform(platform);
            transform.Position.X += 2.0f / 120.0f;
            play.Scene.SetLocalTransform(platform, transform);
            play.Scene.UpdateTransforms();
            play.Step(1);
        }

        play.Settle();

        Float3 position = play.Scene.GetWorldPosition(rider);

        // Dragged along.
        Assert.True(position.X > 1.0f);

        // And still on top: the platform's upper face plus the rider's half extent.
        Assert.True(Near(position.Y, 1.0f, 0.1f));
    }

    /// A descendant's collider folds into its ancestor's body as a compound, at the offset it had
    /// when the scene started.
    [Fact]
    public void DescendantCollidersCompoundIntoTheAncestorBody()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();

        EntityHandle body = play.AddBox(0.5f, MotionKind.Static);
        EntityHandle arm = play.Scene.CreateEntity("arm");
        play.Scene.SetParent(arm, body);
        play.Scene.SetLocalPosition(arm, new Float3(2.0f, 0.0f, 0.0f));
        play.Colliders.Add(arm).HalfExtents = new Float3(0.5f, 0.5f, 0.5f);

        play.Start();

        // The arm is only reachable if the compound actually carries its shape.
        Assert.True(play.Physics.World!.RayCast(new Float3(2.0f, 5.0f, 0.0f),
            new Float3(0.0f, -1.0f, 0.0f), 10.0f, out RayHit hit));
        Assert.True(Near(hit.Position.Y, 1.0f, 0.05f));
    }

    /// A scaled body's child colliders keep their world place and size: the physics body carries no
    /// scale, so a child measured against the body's whole matrix came out unscaled (a prefab
    /// scaled 0.45 whose model carries cooked collision stood 3.4 m tall in the physics world and
    /// 1.5 m on screen).
    [Fact]
    public void AScaledBodysChildCollidersKeepTheirWorldPlaceAndSize()
    {
        // A unit cube hull, cooked once: the shape a model import's collision carries.
        List<Float3> corners = [];
        float[] ends = [-0.5f, 0.5f];
        foreach (float x in ends)
        {
            foreach (float y in ends)
            {
                foreach (float z in ends)
                {
                    corners.Add(new Float3(x, y, z));
                }
            }
        }

        List<byte> blob = [];
        Assert.True(ShapeCooking.CookConvexHull(CollectionsMarshal.AsSpan(corners), blob));
        CollisionShape hull = new CollisionShape
        {
            Convex = true,
            Blob = blob.ToArray(),
        };

        // A static body scaled 0.5, with a child 4 m out along x carrying the cube scaled 2: in the
        // world the child sits 2 m out and is 1 m across, its top at 0.5.
        using PhysicsPlayScene play = new PhysicsPlayScene();
        EntityHandle body = play.AddBox(0.0f, MotionKind.Static);
        play.Bodies.Edit(body).HalfExtents = new Float3(0.01f, 0.01f, 0.01f);
        Transform bodyTransform = play.Scene.GetLocalTransform(body);
        bodyTransform.Scale = new Float3(0.5f, 0.5f, 0.5f);
        play.Scene.SetLocalTransform(body, bodyTransform);

        EntityHandle piece = play.Scene.CreateEntity("piece");
        play.Scene.SetParent(piece, body);
        Transform pieceTransform = new Transform
        {
            Position = new Float3(4.0f, 0.0f, 0.0f),
            Scale = new Float3(2.0f, 2.0f, 2.0f),
        };
        play.Scene.SetLocalTransform(piece, pieceTransform);
        ref ColliderComponent collider = ref play.Colliders.Add(piece);
        collider.Shape = ShapeKind.Cooked;
        collider.CollisionShape.SetDirect(hull);

        play.Start();

        Assert.True(play.Physics.World!.RayCast(new Float3(2.0f, 5.0f, 0.0f),
            new Float3(0.0f, -1.0f, 0.0f), 10.0f, out RayHit hit));
        Assert.True(Near(hit.Position.Y, 0.5f, 0.05f), "its top: 1 m across");

        // Nothing where the unscaled offset (4 m) or an unscaled 2 m cube would have reached.
        Assert.False(play.Physics.World.RayCast(new Float3(3.6f, 5.0f, 0.0f),
            new Float3(0.0f, -1.0f, 0.0f), 10.0f, out _));
    }

    /// A trigger raises an ENTER whose sides resolve back to the entities that own them.
    [Fact]
    public void TriggersRaiseEventsResolvedToEntities()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();

        EntityHandle volume = play.AddBox(2.0f, MotionKind.Kinematic);
        {
            ref RigidBodyComponent sensor = ref play.Bodies.Edit(volume);
            sensor.IsTrigger = true;
            sensor.HalfExtents = new Float3(1.0f, 1.0f, 1.0f);
        }

        EntityHandle faller = play.AddBox(6.0f);
        play.Start();

        RecordingContactSink recorder = new RecordingContactSink();
        play.Scene.AddEntityEventSink(recorder);
        try
        {
            bool entered = false;
            for (int i = 0; (i < 240) && !entered; i++)
            {
                play.Step(1);
                foreach (RecordedContact contact in recorder.Contacts)
                {
                    if (contact.Kind != ContactKind.TriggerEnter)
                    {
                        continue;
                    }

                    if (((contact.A == volume) && (contact.B == faller))
                        || ((contact.A == faller) && (contact.B == volume)))
                    {
                        entered = true;
                    }
                }
            }

            Assert.True(entered);
        }
        finally
        {
            play.Scene.RemoveEntityEventSink(recorder);
        }
    }

    /// The editor's simulate cycle, run twice: capture, start, simulate, stop, restore.
    ///
    /// This is the shape that hangs rather than the shape that fails. A restore puts the entities
    /// back while the world still holds bodies for them, so a cycle that does not tear the world
    /// down leaves stale bodies the next start builds duplicates against. Terminating with the
    /// boxes back where they were authored is the whole assertion.
    [Fact]
    public void TheEditorSimulateCycleTerminates()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();

        // The persistent ids, NOT the handles: a restore drains the scene and rebuilds it, so every
        // handle taken before the cycle is stale afterwards. The ids survive the snapshot, which is
        // what makes the same box findable on the other side.
        List<Guid> boxIds = [];
        for (int i = 0; i < 8; i++)
        {
            EntityHandle entity = play.AddBox(3.0f + i);
            play.Scene.SetLocalPosition(entity, new Float3(i * 0.5f, 3.0f + i, 0.0f));
            boxIds.Add(play.Scene.GetEntityId(entity));
        }

        play.Scene.UpdateTransforms();

        for (int cycle = 0; cycle < 2; cycle++)
        {
            SceneSnapshot? snapshot = SceneSnapshot.Capture(play.Scene);
            Assert.NotNull(snapshot);

            play.Start();
            play.Step(120);

            play.Scene.Stop();
            Assert.True(snapshot.Restore(play.Scene).IsOk);
            play.Scene.SetSimulationEnabled(false);

            // The stopped scene still ticks, and must stay put.
            play.Step(60);

            play.Scene.UpdateTransforms();
            for (int i = 0; i < boxIds.Count; i++)
            {
                EntityHandle restored = play.Scene.FindEntity(boxIds[i]);
                Assert.True(restored.IsAssigned, $"cycle {cycle}: box {i} came back");

                float y = play.Scene.GetWorldPosition(restored).Y;
                Assert.True(PhysicsPlayScene.Near(y, 3.0f + i, 0.01f),
                    $"cycle {cycle}: box {i} is back where it was authored, not {y}");
            }
        }
    }

    /// The navigation bake reads level geometry from the scene's static geometry sources. Physics'
    /// is its static, solid bodies (a compound with its child colliders), read in edit mode with no
    /// world: what moves (dynamic, kinematic), what lets things through (a trigger) and what has no
    /// body (an inactive entity) give nothing.
    [Fact]
    public void StaticGeometryIsTheStaticSolidBodiesCompoundsIncluded()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();

        // Its top at y nought.
        _ = play.AddFloor();
        Scene scene = play.Scene;
        EntityHandle solid = play.AddBox(0.5f, MotionKind.Static);
        scene.SetLocalPosition(solid, new Float3(10.0f, 0.5f, 0.0f));
        EntityHandle arm = scene.CreateEntity("arm");
        scene.SetParent(arm, solid);
        scene.SetLocalPosition(arm, new Float3(2.0f, 0.0f, 0.0f));
        play.Colliders.Add(arm).HalfExtents = new Float3(0.5f, 0.5f, 0.5f);
        scene.SetLocalPosition(play.AddBox(0.5f, MotionKind.Dynamic),
            new Float3(-10.0f, 0.5f, 0.0f));
        scene.SetLocalPosition(play.AddBox(0.5f, MotionKind.Kinematic),
            new Float3(-20.0f, 0.5f, 0.0f));
        EntityHandle trigger = play.AddBox(0.5f, MotionKind.Static);
        scene.SetLocalPosition(trigger, new Float3(20.0f, 0.5f, 0.0f));
        play.Bodies.Edit(trigger).IsTrigger = true;
        EntityHandle off = play.AddBox(0.5f, MotionKind.Static);
        scene.SetLocalPosition(off, new Float3(30.0f, 0.5f, 0.0f));
        scene.SetActive(off, false);

        // Edit mode: no start, no world.
        scene.UpdateTransforms();

        IStaticGeometrySource? source = play.Bodies.AsStaticGeometrySource;
        Assert.NotNull(source);
        Assert.Null(play.Colliders.AsStaticGeometrySource);
        List<Float3> triangles = [];
        AABB region = new AABB(new Float3(-40, -5, -40), new Float3(40, 5, 40));
        source.CollectStaticGeometry(scene, region, 0.3f, triangles);
        Assert.NotEmpty(triangles);
        Assert.Equal(0, triangles.Count % 3);
        int floor = 0;
        int raised = 0;
        for (int i = 0; i < triangles.Count; i += 3)
        {
            Float3 centre =
                (triangles[i] + triangles[i + 1] + triangles[i + 2]) * (1.0f / 3.0f);
            if (centre.Y < 0.01f)
            {
                // The floor's faces, and the bottoms of the boxes standing on it.
                floor++;
                continue;
            }

            raised++;

            // Only the compound: its body at ten and its arm at twelve.
            Assert.True((centre.X > 9.4f) && (centre.X < 12.6f), $"{centre.X}");
        }

        Assert.True(floor > 0, $"{floor} floor, {raised} raised");

        // Two boxes' tops and sides.
        Assert.Equal(20, raised);
    }

    /// What foot IK asks: the ground under a foot. A checkpoint trigger standing on the floor is
    /// not a floor.
    [Fact]
    public void TheSceneRayQueryFindsSolidGroundAndPassesThroughATrigger()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();

        // Top at y = 0.
        _ = play.AddFloor();
        EntityHandle checkpoint = play.AddBox(0.5f, MotionKind.Static);
        {
            ref RigidBodyComponent sensor = ref play.Bodies.Edit(checkpoint);
            sensor.IsTrigger = true;

            // y 0 to 1, right under the probe.
            sensor.HalfExtents = new Float3(1.0f, 0.5f, 1.0f);
        }

        EntityHandle crate = play.AddBox(0.5f, MotionKind.Static);

        // A solid box beside it, top at 1.
        play.Scene.SetLocalPosition(crate, new Float3(4.0f, 0.5f, 0.0f));
        play.Start();

        ISceneRayQuery? rays = play.Physics.AsRayQuery;
        Assert.NotNull(rays);
        Assert.True(rays.CastRay(new Float3(0, 3, 0), new Float3(0, -1, 0), 10.0f, 0xFFFFFFFF,
            out SceneRayHit hit));
        Assert.True(Abs(hit.Position.Y) < 1e-3f, "through the trigger, onto the floor");
        Assert.True(Abs(hit.Distance - 3.0f) < 1e-3f);
        Assert.True(Abs(hit.Normal.Y - 1.0f) < 1e-3f);

        Assert.True(rays.CastRay(new Float3(4, 3, 0), new Float3(0, -1, 0), 10.0f, 0xFFFFFFFF,
            out hit));
        Assert.True(Abs(hit.Position.Y - 1.0f) < 1e-3f, "a solid box is ground");

        Assert.False(rays.CastRay(new Float3(0, 3, 0), new Float3(0, -1, 0), 2.0f, 0xFFFFFFFF,
            out hit), "out of reach");

        // The caller's own ray still sees triggers: what a game may ask for on purpose.
        Assert.True(play.Physics.World!.RayCast(new Float3(0, 3, 0), new Float3(0, -1, 0), 10.0f,
            out RayHit raw));
        Assert.True(Abs(raw.Position.Y - 1.0f) < 1e-3f);
    }

    /// A kinematic body over a plane is made static, and is never moved as a kinematic one: each
    /// step's kinematic move on the static body read its missing motion properties.
    [Fact]
    public void AKinematicBodyOverAPlaneIsMadeStaticAndNeverMovedAsKinematic()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        EntityHandle platform = play.Scene.CreateEntity("platform");
        {
            ref RigidBodyComponent body = ref play.Bodies.Add(platform);

            // Asked kinematic, over a static only shape.
            body.Motion = MotionKind.Kinematic;
            body.Shape = ShapeKind.Plane;
        }

        play.Start();
        play.Step(1);
        BodyId made = play.Bodies.Get(platform).Body;
        Assert.True(made.IsValid);
        Assert.Equal(MotionKind.Static, play.Bodies.Get(platform).EffectiveMotion);
        Assert.Equal(MotionKind.Static, play.Physics.World!.MotionOf(made));

        // The scene moves it, as a caller moving a platform would: the step drives it as what it
        // is.
        play.Scene.SetLocalPosition(platform, new Float3(0.0f, 2.0f, 0.0f));
        play.Scene.UpdateTransforms();
        play.Step(10);

        // Refused.
        play.Physics.World.MoveKinematic(made, new Float3(0.0f, 3.0f, 0.0f),
            Quaternion.Identity, 1.0f / 60.0f);
        Assert.Equal(MotionKind.Static, play.Physics.World.MotionOf(made));
        play.Physics.World.GetBodyTransform(made, out Float3 position, out _);
        Assert.True(Near(position.Y, 0.0f), "never moved");
    }

    /// The world's budgets were constants the scene could not change: a level with more bodies than
    /// 4096 lost the rest whatever its author wanted.
    [Fact]
    public void TheScenesSettingsSetTheWorldsBodyBudgetAndAVersion1BlockKeepsTheDefault()
    {
        using (PhysicsPlayScene play = new PhysicsPlayScene())
        {
            play.Physics.PhysicsSettings.MaxBodies = 2;
            _ = play.AddFloor();
            _ = play.AddBox(2.0f);
            _ = play.AddBox(4.0f);
            play.Start();
            Assert.NotNull(play.Physics.World);

            // The third refused, and logged.
            Assert.Equal(2, play.Physics.World.BodyCount);
        }

        // A block written before the budgets (data version 1) is read, and keeps the defaults.
        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        using (Scene source = new Scene("physics-v1"))
        {
            PhysicsSettingsV1Writer writer = source.AddSystem<PhysicsSettingsV1Writer>();
            writer.Block.Gravity = new Float3(0.0f, -3.5f, 0.0f);
            BinarySerializer ar = new BinarySerializer(buffer, SerializeMode.Write);
            SceneSerializer.SerializeScene(ar, source, ScenePrefabMode.Referenced, true,
                SceneStreamEncoding.Binary);
            Assert.True(ar.IsOk);
            _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        }

        using PhysicsPlayScene loaded = new PhysicsPlayScene();
        loaded.Physics.PhysicsSettings.MaxBodies = 7;
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        SceneSerializer.SerializeScene(reader, loaded.Scene, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Binary);
        Assert.True(reader.IsOk, "version 1 is still read");
        Assert.Equal(-3.5f, loaded.Physics.PhysicsSettings.Gravity.Y);

        // Untouched: a version 1 block has no budgets.
        Assert.Equal(7u, loaded.Physics.PhysicsSettings.MaxBodies);
    }

    private static bool Near(float a, float b, float epsilon = 0.001f) =>
        PhysicsPlayScene.Near(a, b, epsilon);

    /// A physics settings block as it was written before the budgets (data version 1).
    private sealed class PhysicsSettingsV1Writer : SceneSystem
    {
        /// Named BLOCK, since the base's own settings seam is called Settings.
        public PhysicsSceneSettings Block { get; } = new PhysicsSceneSettings();

        public override Type SettingsType => typeof(PhysicsSceneSettings);

        public override object Settings => Block;

        public override string SettingsId => "physics";

        public override uint SettingsDataVersion => 1;

        public override void SerializeSettings(ISerializer ar)
        {
            ArgumentNullException.ThrowIfNull(ar);

            ar.Key("gravity");
            Serializing.Serialize(ar, ref Block.Gravity);
            Serializing.SerializeValue(ar, "collisionSteps", ref Block.CollisionSteps);
            Serializing.SerializeValue(ar, "debugDraw", ref Block.DebugDraw);
            ar.Key("groupNames");
            uint names = 0;
            ar.BeginArray(ref names);
            ar.EndArray();
            ar.Key("groupCollides");
            uint rows = 0;
            ar.BeginArray(ref rows);
            ar.EndArray();
        }
    }
}
