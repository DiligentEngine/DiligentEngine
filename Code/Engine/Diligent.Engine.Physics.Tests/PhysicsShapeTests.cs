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

/// The shape kinds a body can take, and what they rest on.
[Collection("EnginePhysics")]
public sealed class PhysicsShapeTests
{
    /// A cooked hull drives the body, and the ENTITY's scale applies to it: cooked geometry is
    /// authored at unit scale, so a doubled entity rests twice as high.
    [Fact]
    public void ACookedShapeDrivesABodyThroughTheComponentReference()
    {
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
        CollisionShape shape = new CollisionShape
        {
            // What the cook records for a hull.
            Convex = true,
            Blob = blob.ToArray(),
        };

        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();
        EntityHandle crate = play.AddBox(3.0f);
        {
            ref RigidBodyComponent body = ref play.Bodies.Edit(crate);
            body.Shape = ShapeKind.Cooked;
            body.CollisionShape.SetDirect(shape);

            Transform transform = play.Scene.GetLocalTransform(crate);
            transform.Scale = new Float3(2.0f, 2.0f, 2.0f);
            play.Scene.SetLocalTransform(crate, transform);
        }

        play.Start();
        play.Step(300);
        play.Settle();

        // The scaled half extent above the floor.
        Assert.True(Near(play.Scene.GetWorldPosition(crate).Y, 1.0f, 0.08f));
    }

    /// A heightfield is a collision SURFACE with no terrain renderer behind it, which is what
    /// splitting the asset bought.
    [Fact]
    public void AHeightfieldDrivesABodyThroughTheComponentReference()
    {
        Heightfield.Heightfield heightfield =
            new Heightfield.Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 4.0f);
        ushort flat = heightfield.WorldYToSample(2.0f);
        System.Span<ushort> samples = heightfield.Samples;
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] = flat;
        }

        using PhysicsPlayScene play = new PhysicsPlayScene();

        EntityHandle ground = play.Scene.CreateEntity("heightfield");
        {
            ref RigidBodyComponent body = ref play.Bodies.Add(ground);
            body.Motion = MotionKind.Static;
            body.Layer = PhysicsLayer.Static;
            body.Shape = ShapeKind.Heightfield;
            body.Heightfield.SetDirect(heightfield);
        }

        EntityHandle box = play.AddBox(10.0f);

        play.Start();
        play.Step(300);
        play.Settle();

        // The surface, plus the box's own half extent.
        Assert.True(Near(play.Scene.GetWorldPosition(box).Y, 2.5f, 0.1f));
    }

    /// The shape kind itself has to survive the wire, or a heightfield body reloads as a box.
    [Fact]
    public void AHeightfieldBodySurvivesASceneRoundTrip()
    {
        using Scene source = new Scene("hf-wire");
        RigidBodyComponentManager authored = source.AddSystem<RigidBodyComponentManager>();

        EntityHandle entity = source.CreateEntity("hf");
        {
            ref RigidBodyComponent body = ref authored.Add(entity);
            body.Motion = MotionKind.Static;
            body.Layer = PhysicsLayer.Static;
            body.Shape = ShapeKind.Heightfield;
        }

        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
        SceneSerializer.SerializeScene(writer, source);
        Assert.True(writer.IsOk);
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);

        using Scene loaded = new Scene("hf-wire2");
        RigidBodyComponentManager bodies = loaded.AddSystem<RigidBodyComponentManager>();
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        SceneSerializer.SerializeScene(reader, loaded);
        Assert.True(reader.IsOk);

        EntityHandle reloaded = loaded.FindEntity(source.GetEntityId(entity));
        Assert.True(reloaded.IsAssigned);
        Assert.Equal(ShapeKind.Heightfield, bodies.Get(reloaded).Shape);
    }

    /// A referenced SURFACE wins over the inline fields: the inline restitution says a dead drop
    /// and the material says bounce, and the material is what happens.
    [Fact]
    public void AReferencedMaterialOverridesTheInlineSurfaceFields()
    {
        PhysicalMaterial bouncy = new PhysicalMaterial
        {
            Friction = 0.1f,
            Restitution = 0.9f,
        };

        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();
        EntityHandle ball = play.AddBox(3.0f);
        {
            ref RigidBodyComponent body = ref play.Bodies.Edit(ball);
            body.Restitution = 0.0f;
            body.Material.SetDirect(bouncy);
        }

        play.Start();

        // The highest point reached AFTER the first impact. A dead drop stays at rest.
        bool impacted = false;
        float apex = 0.0f;
        for (int i = 0; i < 600; i++)
        {
            play.Step();
            play.Settle();

            float y = play.Scene.GetWorldPosition(ball).Y;
            if (!impacted && (y < 0.6f))
            {
                impacted = true;
            }
            else if (impacted)
            {
                apex = Max(apex, y);
            }
        }

        Assert.True(apex > 1.0f);
    }

    /// A PLANE is the entity's own local plane, so rotating the entity tilts it.
    [Fact]
    public void ATiltedPlaneMakesBoxesSlideDownhill()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();

        EntityHandle ramp = play.Scene.CreateEntity("ramp");
        {
            ref RigidBodyComponent body = ref play.Bodies.Add(ramp);
            body.Motion = MotionKind.Static;
            body.Layer = PhysicsLayer.Static;
            body.Shape = ShapeKind.Plane;
            body.Friction = 0.0f;

            Transform transform = play.Scene.GetLocalTransform(ramp);
            transform.Rotation =
                Quaternion.FromAxisAngle(new Float3(0.0f, 0.0f, 1.0f), 0.3f);
            play.Scene.SetLocalTransform(ramp, transform);
        }

        EntityHandle box = play.AddBox(3.0f);
        play.Bodies.Edit(box).Friction = 0.0f;

        play.Start();
        play.Step(240);
        play.Settle();

        // The tilt raises the positive side, so a frictionless box slides the other way, and it
        // stays ON the plane rather than falling through it.
        Float3 position = play.Scene.GetWorldPosition(box);
        Assert.True(position.X < -1.0f);
        Assert.True(position.Y > -30.0f);
    }

    /// Starting a scene does NOT refresh its world matrices, so the system has to. Building from
    /// never updated matrices would spawn every body at the origin, interpenetrating, and the
    /// depenetration would blast the stack apart.
    [Fact]
    public void BodiesBuildFromAuthoredPositionsWithoutAPriorTransformUpdate()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();

        EntityHandle left = play.AddBox(0.5f);
        EntityHandle right = play.AddBox(0.5f);
        play.Scene.SetLocalPosition(left, new Float3(-3.0f, 0.5f, 0.0f));
        play.Scene.SetLocalPosition(right, new Float3(3.0f, 0.5f, 0.0f));

        // DELIBERATELY no transform update before starting.
        play.Scene.Start();
        play.Scene.SetSimulationEnabled(true);

        play.Step(60);
        play.Settle();

        Assert.True(Near(play.Scene.GetWorldPosition(left).X, -3.0f, 0.05f));
        Assert.True(Near(play.Scene.GetWorldPosition(right).X, 3.0f, 0.05f));
        Assert.True(Near(play.Scene.GetWorldPosition(left).Y, 0.5f, 0.05f));
    }

    private static bool Near(float a, float b, float epsilon = 0.001f) =>
        PhysicsPlayScene.Near(a, b, epsilon);
}
