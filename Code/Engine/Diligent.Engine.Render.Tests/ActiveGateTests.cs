using Diligent.Core;
using Diligent.Geometry;
using Diligent.Render;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.Math;
using static Diligent.Engine.Render.Tests.Near;

namespace Diligent.Engine.Render.Tests;

/// The effectively active gate, which every extraction loop consults.
public sealed class ActiveGateTests
{
    /// ONE gate per loop, driven by the effective active cache, so an inactive PARENT hides a
    /// child's renderables without touching the child's own flag.
    [Fact]
    public void AnInactiveParentHidesTheWholeSubtree()
    {
        using Scene scene = new Scene("active-gate");
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();
        InstancedMeshComponentManager sets = scene.AddSystem<InstancedMeshComponentManager>();
        _ = scene.AddSystem<SpriteComponentManager>();
        LightComponentManager lights = scene.AddSystem<LightComponentManager>();
        ReflectionProbeComponentManager probes =
            scene.AddSystem<ReflectionProbeComponentManager>();

        StaticMesh mesh = Primitives.Cube(1.0f);

        EntityHandle parent = scene.CreateEntity("parent");
        meshes.Add(parent).Mesh.SetDirect(mesh);

        EntityHandle child = scene.CreateEntity("child");
        scene.SetParent(child, parent);
        sets.Add(child).Mesh.SetDirect(mesh);
        _ = lights.Add(child);
        _ = probes.Add(child);

        EntityHandle bystander = scene.CreateEntity("bystander");
        meshes.Add(bystander).Mesh.SetDirect(mesh);

        scene.UpdateTransforms();

        using (ExtractedScene all = new ExtractedScene())
        {
            ExtractAll(scene, all);

            // The parent's mesh, the child's set and the bystander.
            Assert.Equal(3, all.Size);
            Assert.Equal(1, all.Lights.Length);
            Assert.Equal(1, all.ReflectionProbes.Length);
        }

        // Deactivate the PARENT: the whole subtree goes dark, and the flags below are
        // untouched.
        scene.SetActive(parent, false);
        using (ExtractedScene dark = new ExtractedScene())
        {
            ExtractAll(scene, dark);

            // Only the bystander survives.
            Assert.Equal(1, dark.Size);
            Assert.Equal(0, dark.Lights.Length);
            Assert.Equal(0, dark.ReflectionProbes.Length);
            Assert.True(scene.IsActive(child));
        }

        // Reactivate, and everything returns exactly.
        scene.SetActive(parent, true);
        using (ExtractedScene restored = new ExtractedScene())
        {
            ExtractAll(scene, restored);
            Assert.Equal(3, restored.Size);
            Assert.Equal(1, restored.Lights.Length);
            Assert.Equal(1, restored.ReflectionProbes.Length);
        }
    }

    /// The primary camera search skips INACTIVE entities rather than stopping at the first
    /// one that claims to be primary.
    [Fact]
    public void AnInactivePrimaryCameraFallsThroughToTheNext()
    {
        using Scene scene = new Scene("cam-fallthrough");
        CameraComponentManager cameras = scene.AddSystem<CameraComponentManager>();

        EntityHandle first = scene.CreateEntity("first");
        scene.SetLocalPosition(first, new Float3(0, 0, 5));

        // Primary by default.
        cameras.Add(first).Aspect = 1.0f;

        EntityHandle second = scene.CreateEntity("second");
        scene.SetLocalPosition(second, new Float3(0, 0, 9));
        cameras.Add(second).Aspect = 1.0f;

        scene.UpdateTransforms();

        ViewCamera view = new ViewCamera();
        Assert.True(RenderExtract.ExtractPrimaryCamera(scene, ref view));

        // Manager order: the first wins while it is active.
        Assert.True(IsNear(view.Position.Z, 5.0f));

        scene.SetActive(first, false);
        Assert.True(RenderExtract.ExtractPrimaryCamera(scene, ref view));
        Assert.True(IsNear(view.Position.Z, 9.0f));

        scene.SetActive(second, false);

        // No active primary at all.
        Assert.False(RenderExtract.ExtractPrimaryCamera(scene, ref view));
    }

    /// A NaN intensity, colour or position (from a NaN transform) went into the light buffer as
    /// it was, and from there into every pixel the light reached.
    [Fact]
    public void ALightWithAFieldThatIsNotANumberIsLeftOutTheOthersKept()
    {
        using Scene scene = new Scene("nan-lights");
        LightComponentManager lights = scene.AddSystem<LightComponentManager>();
        float notANumber = Sqrt(-1.0f);
        EntityHandle good = scene.CreateEntity("good");
        lights.Add(good).Type = LightType.Point;
        EntityHandle badIntensity = scene.CreateEntity("intensity");
        ref LightComponent a = ref lights.Add(badIntensity);
        a.Type = LightType.Point;
        a.Intensity = notANumber;
        EntityHandle badPlace = scene.CreateEntity("place");
        lights.Add(badPlace).Type = LightType.Point;
        scene.SetLocalPosition(badPlace, new Float3(notANumber, 0.0f, 0.0f));
        scene.UpdateTransforms();

        using ExtractedScene extracted = new ExtractedScene();
        RenderExtract.ExtractLightsInto(scene, extracted);
        Assert.Equal(1, extracted.Lights.Length);
    }

    private static void ExtractAll(Scene scene, ExtractedScene outScene)
    {
        RenderExtract.ExtractSceneInto(scene, outScene);
        RenderExtract.ExtractInstancedMeshesInto(scene, outScene);
        RenderExtract.ExtractSpritesInto(scene, outScene, 1);
        RenderExtract.ExtractLightsInto(scene, outScene);
        RenderExtract.ExtractReflectionProbesInto(scene, outScene);
    }
}
