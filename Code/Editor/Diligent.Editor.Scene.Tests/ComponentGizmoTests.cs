using Diligent.Animation;
using Diligent.Core;
using Diligent.Engine.Animation;
using Diligent.Engine.Render;
using Diligent.Render;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Editor.Scene.Tests;

/// The component gizmo registry, its providers, and the built-in renderers' shapes.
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

        // The three inverse kinematics gizmos among them (physics' and the zone's are their own
        // modules').
        Assert.Equal(9, registry.Count);
        Assert.NotNull(registry.Find(typeof(TwoBoneIkComponent)));
        Assert.NotNull(registry.Find(typeof(AimIkComponent)));
        Assert.NotNull(registry.Find(typeof(FootIkComponent)));

        Assert.NotNull(registry.Find(typeof(LightComponent)));
        Assert.NotNull(registry.Find(typeof(ReflectionProbeComponent)));
        Assert.NotNull(registry.Find(typeof(CameraComponent)));
        Assert.NotNull(registry.Find(typeof(DecalComponent)));
        Assert.Null(registry.Find(typeof(float)));

        Assert.False(registry.Find(typeof(LightComponent))!.DrawWhenUnselected);
        Assert.False(registry.Find(typeof(CameraComponent))!.DrawWhenUnselected);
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
