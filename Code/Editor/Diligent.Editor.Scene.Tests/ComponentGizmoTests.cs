using System;
using System.Collections.Generic;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Engine.Animation;
using Diligent.Engine.Physics;
using Diligent.Engine.Render;
using Diligent.Physics;
using Diligent.Render;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Editor.Scene.Tests;

/// The component gizmo registry and the collider renderers' gates and shapes.
///
/// THE RENDERERS TAKE THE BOXED COMPONENT here, where the Beef passed its address in the pool:
/// every case hands over `manager.GetComponentBoxed(entity)`.
public class ComponentGizmoTests
{
    [Fact]
    public void RenderersResolveByComponentTypeAndUnselectedEntitiesAreGated()
    {
        GizmoRendererRegistry registry = new GizmoRendererRegistry();
        BuiltinGizmoRenderers.Register(registry);

        // The three inverse kinematics gizmos joined the ten (the zone's is the navigation
        // plugin's).
        Assert.Equal(13, registry.Count);
        Assert.NotNull(registry.Find(typeof(TwoBoneIkComponent)));
        Assert.NotNull(registry.Find(typeof(AimIkComponent)));
        Assert.NotNull(registry.Find(typeof(FootIkComponent)));

        Assert.NotNull(registry.Find(typeof(LightComponent)));
        Assert.NotNull(registry.Find(typeof(RigidBodyComponent)));
        Assert.NotNull(registry.Find(typeof(ColliderComponent)));
        Assert.NotNull(registry.Find(typeof(CharacterComponent)));
        Assert.NotNull(registry.Find(typeof(JointComponent)));
        Assert.NotNull(registry.Find(typeof(ReflectionProbeComponent)));
        Assert.NotNull(registry.Find(typeof(CameraComponent)));
        Assert.NotNull(registry.Find(typeof(DecalComponent)));
        Assert.Null(registry.Find(typeof(float)));

        Assert.False(registry.Find(typeof(LightComponent))!.DrawWhenUnselected);
        Assert.False(registry.Find(typeof(CameraComponent))!.DrawWhenUnselected);
        Assert.True(registry.Find(typeof(RigidBodyComponent))!.DrawWhenUnselected);
    }

    [Fact]
    public void ALightDrawsOnlyWhenSelectedAndAColliderRegardless()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        LightComponentManager lights = scene.AddSystem<LightComponentManager>();
        RigidBodyComponentManager bodies = scene.AddSystem<RigidBodyComponentManager>();
        EntityHandle e = scene.CreateEntity("Lamp");
        lights.Add(e).Type = LightType.Point;
        bodies.Add(e).Shape = ShapeKind.Box;

        GizmoRendererRegistry registry = new GizmoRendererRegistry();
        BuiltinGizmoRenderers.Register(registry);

        DebugDraw dd = new DebugDraw();
        GizmoContext ctx = new GizmoContext
        {
            Scene = scene,
            Debug = dd,
            ShowColliders = true,
        };

        registry.DrawEntity(e, false, ctx);

        // The collider outline.
        int unselected = dd.LineVertices.Length;
        Assert.True(unselected > 0);
        dd.Clear();
        registry.DrawEntity(e, true, ctx);

        // Plus the light's range sphere.
        Assert.True(dd.LineVertices.Length > unselected);
    }

    [Fact]
    public void PhysicsColliderGizmoDrawsABoxOnlyWhenShowCollidersIsOn()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        RigidBodyComponentManager bodies = scene.AddSystem<RigidBodyComponentManager>();
        EntityHandle e = scene.CreateEntity("Box");
        ref RigidBodyComponent body = ref bodies.Add(e);
        body.Shape = ShapeKind.Box;
        body.HalfExtents = new Float3(1.0f, 2.0f, 0.5f);

        DebugDraw dd = new DebugDraw();
        PhysicsColliderGizmoRenderer renderer = new PhysicsColliderGizmoRenderer();
        GizmoContext ctx = new GizmoContext
        {
            Scene = scene,
            Debug = dd,
            ShowColliders = false,
        };

        renderer.Draw(bodies.GetComponentBoxed(e)!, e, ctx);
        Assert.False(dd.HasAnyDraws);

        ctx.ShowColliders = true;
        renderer.Draw(bodies.GetComponentBoxed(e)!, e, ctx);
        Assert.True(dd.LineVertices.Length > 0);
    }

    [Fact]
    public void JointGizmoIsGatedAnchorOnlyForANilTargetAndAHingeAddsTheAxis()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        JointComponentManager joints = scene.AddSystem<JointComponentManager>();
        EntityHandle e = scene.CreateEntity("Jointed");
        _ = joints.Add(e);

        DebugDraw dd = new DebugDraw();
        JointGizmoRenderer renderer = new JointGizmoRenderer();
        GizmoContext ctx = new GizmoContext
        {
            Scene = scene,
            Debug = dd,
            ShowColliders = false,
        };

        renderer.Draw(joints.GetComponentBoxed(e)!, e, ctx);
        Assert.False(dd.HasAnyDraws);

        ctx.ShowColliders = true;
        renderer.Draw(joints.GetComponentBoxed(e)!, e, ctx);
        Assert.True(dd.HasAnyDraws);

        int anchorOnly = dd.LineVertices.Length;
        Assert.True(anchorOnly > 0);

        dd.Clear();
        joints.Edit(e).Kind = JointKind.Hinge;
        renderer.Draw(joints.GetComponentBoxed(e)!, e, ctx);
        Assert.True(dd.LineVertices.Length > anchorOnly);

        // A target draws the link to it.
        dd.Clear();
        EntityHandle target = scene.CreateEntity("Target");
        scene.SetLocalPosition(target, new Float3(3, 0, 0));
        joints.Edit(e).TargetEntity = new EntityRef(scene.GetEntityId(target));
        renderer.Draw(joints.GetComponentBoxed(e)!, e, ctx);
        Assert.True(dd.LineVertices.Length > anchorOnly);
    }

    [Fact]
    public void CharacterCapsuleDrawsOnlyWhenShowCollidersIsOn()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        CharacterComponentManager characters = scene.AddSystem<CharacterComponentManager>();
        EntityHandle e = scene.CreateEntity("Hero");

        // Defaults: radius 0.35, half height 0.55.
        _ = characters.Add(e);

        DebugDraw dd = new DebugDraw();
        CharacterColliderGizmoRenderer renderer = new CharacterColliderGizmoRenderer();
        GizmoContext ctx = new GizmoContext
        {
            Scene = scene,
            Debug = dd,
            ShowColliders = false,
        };

        renderer.Draw(characters.GetComponentBoxed(e)!, e, ctx);
        Assert.False(dd.HasAnyDraws);

        ctx.ShowColliders = true;
        renderer.Draw(characters.GetComponentBoxed(e)!, e, ctx);
        Assert.True(dd.HasAnyDraws);
        Assert.True(dd.LineVertices.Length > 0);
    }

    [Fact]
    public void ChildColliderDrawsItsWireframeOnlyWhenShowCollidersIsOn()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        ColliderComponentManager colliders = scene.AddSystem<ColliderComponentManager>();
        EntityHandle parent = scene.CreateEntity("Body");
        EntityHandle child = scene.CreateEntity("Fist");
        scene.SetParent(child, parent);

        ref ColliderComponent collider = ref colliders.Add(child);
        collider.Shape = ShapeKind.Box;
        collider.HalfExtents = new Float3(0.25f, 0.25f, 0.25f);

        DebugDraw dd = new DebugDraw();
        ChildColliderGizmoRenderer renderer = new ChildColliderGizmoRenderer();
        GizmoContext ctx = new GizmoContext
        {
            Scene = scene,
            Debug = dd,
            ShowColliders = false,
        };

        renderer.Draw(colliders.GetComponentBoxed(child)!, child, ctx);
        Assert.False(dd.HasAnyDraws);

        ctx.ShowColliders = true;
        renderer.Draw(colliders.GetComponentBoxed(child)!, child, ctx);
        Assert.True(dd.HasAnyDraws);
        Assert.True(dd.LineVertices.Length > 0);
    }

    [Fact]
    public void AnInactiveEntitysColliderDrawsDimmedGrayNotSkipped()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        RigidBodyComponentManager bodies = scene.AddSystem<RigidBodyComponentManager>();
        EntityHandle e = scene.CreateEntity("Box");
        ref RigidBodyComponent body = ref bodies.Add(e);
        body.Shape = ShapeKind.Box;

        // The active colour is green: R != G.
        body.Motion = MotionKind.Dynamic;

        GizmoRendererRegistry registry = new GizmoRendererRegistry();
        BuiltinGizmoRenderers.Register(registry);

        DebugDraw dd = new DebugDraw();
        GizmoContext ctx = new GizmoContext
        {
            Scene = scene,
            Debug = dd,
            ShowColliders = true,
        };

        scene.SetActive(e, false);
        registry.DrawEntity(e, true, ctx);

        // Dimmed, NOT skipped.
        Assert.True(dd.LineVertices.Length > 0);

        uint packed = dd.LineVertices[0].Color;
        uint r = packed & 0xFF;
        uint g = (packed >> 8) & 0xFF;
        uint b = (packed >> 16) & 0xFF;

        // A uniform grey: the dim colour, not the dynamic green.
        Assert.Equal(g, r);
        Assert.Equal(b, g);

        scene.SetActive(e, true);

        DebugDraw dd2 = new DebugDraw();
        ctx.Debug = dd2;
        registry.DrawEntity(e, true, ctx);
        Assert.True(dd2.LineVertices.Length > 0);

        // Green: R != G.
        uint active = dd2.LineVertices[0].Color;
        Assert.NotEqual((active >> 8) & 0xFF, active & 0xFF);
    }

    [Fact]
    public void TheCapsuleColliderDrawsCapSpheresAndSideLinesNotABox()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        RigidBodyComponentManager bodies = scene.AddSystem<RigidBodyComponentManager>();
        EntityHandle e = scene.CreateEntity("Cap");
        ref RigidBodyComponent body = ref bodies.Add(e);
        body.Shape = ShapeKind.Capsule;
        body.Radius = 0.5f;
        body.HalfHeight = 1.0f;

        DebugDraw dd = new DebugDraw();
        PhysicsColliderGizmoRenderer renderer = new PhysicsColliderGizmoRenderer();
        GizmoContext ctx = new GizmoContext
        {
            Scene = scene,
            Debug = dd,
            ShowColliders = true,
        };

        renderer.Draw(bodies.GetComponentBoxed(e)!, e, ctx);

        Assert.True(dd.LineVertices.Length > 100);

        int sideVerts = 0;
        foreach (DebugVertex v in dd.LineVertices)
        {
            bool atCapY = (System.Math.Abs(v.Position.Y - 1.0f) < 0.001f)
                || (System.Math.Abs(v.Position.Y + 1.0f) < 0.001f);
            bool onRim = (System.Math.Abs(System.Math.Abs(v.Position.X) - 0.5f) < 0.001f)
                || (System.Math.Abs(System.Math.Abs(v.Position.Z) - 0.5f) < 0.001f);
            if (atCapY && onRim)
            {
                sideVerts++;
            }
        }

        // The four side lines' endpoints, plus coincident ring verts.
        Assert.True(sideVerts >= 8);
    }

    [Fact]
    public void CameraProbeAndDecalGizmosDrawTheirShapes()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        CameraComponentManager cameras = scene.AddSystem<CameraComponentManager>();
        ReflectionProbeComponentManager probes =
            scene.AddSystem<ReflectionProbeComponentManager>();
        DecalComponentManager decals = scene.AddSystem<DecalComponentManager>();
        EntityHandle e = scene.CreateEntity("All");
        _ = cameras.Add(e);
        _ = probes.Add(e);
        _ = decals.Add(e);

        GizmoRendererRegistry registry = new GizmoRendererRegistry();
        BuiltinGizmoRenderers.Register(registry);

        DebugDraw dd = new DebugDraw();
        GizmoContext ctx = new GizmoContext
        {
            Scene = scene,
            Debug = dd,
        };

        registry.DrawEntity(e, false, ctx);

        // None of these show unselected.
        Assert.False(dd.HasAnyDraws);
        registry.DrawEntity(e, true, ctx);
        Assert.True(dd.LineVertices.Length > 0);
    }

    /// An IK component is seen before it runs: its chain where the bind pose stands (through the
    /// animator's model entity), its target, and an orange mark when a bone name is not in the
    /// skeleton.
    [Fact]
    public void ATwoBoneIkChainDrawsInItsBindPoseWithItsTarget()
    {
        Skeleton skeleton = new Skeleton(3);
        string[] names = ["Thigh", "Shin", "Foot"];
        float[] ys = [1.0f, -0.5f, -0.5f];
        for (int i = 0; i < 3; i++)
        {
            Bone bone = skeleton.Bones[i];
            bone.Index = i;
            bone.Name = names[i];
            bone.ParentIndex = i - 1;
            bone.LocalBindPose.Position = new Float3(0, ys[i], 0);
        }

        skeleton.BuildNameMap();
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
        skeleton.ComputeInverseBindPoses();

        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        _ = scene.AddSystem<MeshComponentManager>();
        AnimationScene.AddAnimationSceneManagers(scene);

        EntityHandle rider = scene.CreateEntity("Rider");
        scene.SetLocalPosition(rider, new Float3(10, 0, 0));
        scene.GetSystem<SkeletalAnimationComponentManager>()!.Add(rider).Skeleton
            .SetDirect(skeleton);

        EntityHandle leg = scene.CreateEntity("LegIk");
        scene.SetParent(leg, rider);

        TwoBoneIkComponentManager ikManager = scene.GetSystem<TwoBoneIkComponentManager>()!;
        ref TwoBoneIkComponent c = ref ikManager.Add(leg);
        c.StartBone = "Thigh";
        c.MidBone = "Shin";
        c.EndBone = "Foot";
        scene.UpdateTransforms();

        GizmoRendererRegistry registry = new GizmoRendererRegistry();
        BuiltinGizmoRenderers.Register(registry);

        DebugDraw dd = new DebugDraw();
        GizmoContext ctx = new GizmoContext
        {
            Scene = scene,
            Debug = dd,
        };

        registry.DrawEntity(leg, true, ctx);

        // The chain's joints at x = 10, y 1, 0.5 and 0 (the bind pose through the rider).
        bool sawThigh = false;
        bool sawFoot = false;
        foreach (DebugVertex v in dd.OverlayLineVertices)
        {
            sawThigh = sawThigh || ((System.Math.Abs(v.Position.X - 10.0f) < 1e-4f)
                && (System.Math.Abs(v.Position.Y - 1.0f) < 1e-4f));
            sawFoot = sawFoot || ((System.Math.Abs(v.Position.X - 10.0f) < 1e-4f)
                && (System.Math.Abs(v.Position.Y) < 1e-4f));
        }

        Assert.True(sawThigh);
        Assert.True(sawFoot);

        // A bone the skeleton lacks: the chain breaks and the entity is marked orange (R > G).
        ikManager.Edit(leg).MidBone = "Knee";

        DebugDraw missing = new DebugDraw();
        ctx.Debug = missing;
        registry.DrawEntity(leg, true, ctx);

        bool orange = false;
        foreach (DebugVertex v in missing.OverlayLineVertices)
        {
            orange = orange || ((v.Color & 0xFF) > (((v.Color >> 8) & 0xFF) + 40));
        }

        Assert.True(orange);
    }

    /// DrawScene, what the viewport draws a scene's gizmos with: the selection's every gizmo, and
    /// the rest's only from the renderers that draw unselected and are on, each over its own
    /// component's owners. A renderer whose toggle is off is never asked, which is what keeps a
    /// scene of forty thousand meshes from paying for gizmos it does not draw.
    [Fact]
    public void DrawSceneDrawsEachColliderOnceAndNoneWithShowCollidersOff()
    {
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene();
        RigidBodyComponentManager bodies = scene.AddSystem<RigidBodyComponentManager>();
        List<EntityHandle> boxes = [];
        for (int i = 0; i < 3; i++)
        {
            EntityHandle e = scene.CreateEntity("Box");
            bodies.Add(e).Shape = ShapeKind.Box;
            boxes.Add(e);
        }

        for (int i = 0; i < 50; i++)
        {
            // Entities with nothing to draw.
            _ = scene.CreateEntity("Empty");
        }

        GizmoRendererRegistry registry = new GizmoRendererRegistry();
        BuiltinGizmoRenderers.Register(registry);

        GizmoContext ctx = new GizmoContext
        {
            ShowColliders = true,
            Scene = scene,
        };

        // One box's wireframe, as the selection path draws it.
        DebugDraw one = new DebugDraw();
        ctx.Debug = one;
        registry.DrawEntity(boxes[0], true, ctx);

        int perBox = one.LineVertices.Length;
        Assert.True(perBox > 0);

        // Nothing selected: every box from the unselected pass.
        DebugDraw all = new DebugDraw();
        ctx.Debug = all;
        registry.DrawScene(scene, [], ctx);
        Assert.Equal(3 * perBox, all.LineVertices.Length);

        // One selected: drawn by the selection's pass and passed by in the other, so still once.
        Guid[] chosen = [scene.GetEntityId(boxes[1])];
        DebugDraw withSelection = new DebugDraw();
        ctx.Debug = withSelection;
        registry.DrawScene(scene, chosen, ctx);
        Assert.Equal(3 * perBox, withSelection.LineVertices.Length);

        // An inactive one still draws (dimmed): the pass sets EntityEffectivelyActive per owner.
        scene.SetActive(boxes[2], false);
        DebugDraw dimmed = new DebugDraw();
        ctx.Debug = dimmed;
        registry.DrawScene(scene, [], ctx);
        Assert.Equal(3 * perBox, dimmed.LineVertices.Length);
        scene.SetActive(boxes[2], true);

        // Show Colliders off: nothing, selected or not.
        ctx.ShowColliders = false;
        DebugDraw none = new DebugDraw();
        ctx.Debug = none;
        registry.DrawScene(scene, chosen, ctx);
        Assert.False(none.HasAnyDraws);
    }

    /// A page asks each provider, and a removed one adds nothing. The list is process-wide: counts
    /// are relative, so test order does not matter.
    [Fact]
    public void APageAsksEachGizmoProviderAndARemovedOneAddsNothing()
    {
        int before = GizmoRendererProviders.Count;
        GizmoRendererProviders.Register(AddLightGizmo);

        // The same one again: nothing.
        GizmoRendererProviders.Register(AddLightGizmo);
        Assert.Equal(before + 1, GizmoRendererProviders.Count);

        GizmoRendererRegistry page = new GizmoRendererRegistry();
        GizmoRendererProviders.AddTo(page);
        Assert.NotNull(page.Find(typeof(LightComponent)));

        // Its plugin unloads.
        GizmoRendererProviders.Unregister(AddLightGizmo);
        Assert.Equal(before, GizmoRendererProviders.Count);

        GizmoRendererRegistry later = new GizmoRendererRegistry();
        GizmoRendererProviders.AddTo(later);
        Assert.Null(later.Find(typeof(LightComponent)));
    }

    /// What a plugin's editor part registers for its component.
    private static void AddLightGizmo(GizmoRendererRegistry registry) =>
        registry.Register(new LightGizmoRenderer());
}
