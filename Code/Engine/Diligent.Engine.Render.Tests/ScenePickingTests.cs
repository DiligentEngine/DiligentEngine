using Diligent.Core;
using Diligent.Geometry;
using Diligent.Render;
using Diligent.Scenes;
using Xunit;
using static Diligent.Engine.Render.Tests.Near;

namespace Diligent.Engine.Render.Tests;

/// A point on the view becomes the world ray under it (ViewCamera.RayThrough), perspective and
/// orthographic, and ScenePicking picks the entity whose drawn surface is under a point.
public sealed class ScenePickingTests
{
    [Fact]
    public void APerspectiveViewsCentreLooksAheadAndItsCornerAlongTheFrustumsEdge()
    {
        using Scene scene = new Scene("world");
        ref CameraComponent camera = ref AddCamera(scene);
        camera.FovYRadians = Math.Pi * 0.5f; // 90 degrees: the corner ray leans 45 degrees each way
        float nearZ = camera.NearZ;
        float farZ = camera.FarZ;
        scene.UpdateTransforms();
        ViewCamera view = new ViewCamera();
        Assert.True(RenderExtract.ExtractPrimaryCamera(scene, ref view));

        Ray centre = view.RayThrough(new Float2(0.5f, 0.5f), out float reach);
        Assert.True(IsNear(centre.Origin.X, 0.0f) && IsNear(centre.Origin.Y, 0.0f));
        Assert.True(IsNear(centre.Origin.Z, 5.0f - nearZ)); // from the near plane
        Assert.True(IsNear(centre.Direction.Z, -1.0f));
        Assert.True(IsNear(reach, farZ - nearZ, 0.5f));

        // The top right corner: right, up and ahead in equal parts.
        Ray corner = view.RayThrough(new Float2(1.0f, 0.0f));
        float third = 1.0f / Math.Sqrt(3.0f);
        Assert.True(IsNear(corner.Direction.X, third));
        Assert.True(IsNear(corner.Direction.Y, third));
        Assert.True(IsNear(corner.Direction.Z, -third));
    }

    [Fact]
    public void AnOrthographicViewsRaysAreParallelSpreadOverItsWidthAndHeight()
    {
        using Scene scene = new Scene("world");
        ref CameraComponent camera = ref AddCamera(scene);
        camera.Projection = CameraProjection.Orthographic;
        camera.OrthoHeight = 4.0f;
        scene.UpdateTransforms();
        ViewCamera view = new ViewCamera();
        Assert.True(RenderExtract.ExtractPrimaryCamera(scene, ref view, 2.0f)); // twice as wide

        // The top right corner: half the width (4) across, half the height (2) up, straight ahead.
        Ray corner = view.RayThrough(new Float2(1.0f, 0.0f));
        Assert.True(IsNear(corner.Origin.X, 4.0f) && IsNear(corner.Origin.Y, 2.0f));
        Assert.True(IsNear(corner.Direction.X, 0.0f) && IsNear(corner.Direction.Y, 0.0f));
        Assert.True(IsNear(corner.Direction.Z, -1.0f));

        // The bottom left: the other way, the same direction.
        Ray opposite = view.RayThrough(new Float2(0.0f, 1.0f));
        Assert.True(IsNear(opposite.Origin.X, -4.0f) && IsNear(opposite.Origin.Y, -2.0f));
        Assert.True(IsNear(opposite.Direction.Z, -1.0f));

        // A point past the view (over a letterbox bar) is a ray past its edge.
        Assert.True(view.RayThrough(new Float2(1.5f, 0.5f)).Origin.X > 4.0f);
    }

    [Fact]
    public void PickFindsWhatIsDrawnUnderAPointAndNothingPastIt()
    {
        using Scene scene = new Scene("world");
        AddCamera(scene).FovYRadians = Math.Pi * 0.5f;
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();

        // A 2 m cube straight ahead, its near face at z = 1, four from the eye.
        EntityHandle box = scene.CreateEntity("box");
        meshes.Add(box).Mesh.SetDirect(Primitives.Cube(2.0f));
        scene.UpdateTransforms();

        // With no frame drawn, the camera's own aspect stands in.
        Ray ray = ScenePicking.ViewRay(scene, new Float2(0.5f, 0.5f));
        Assert.True(IsNear(ray.Direction.Z, -1.0f));
        Assert.True(IsNear(ray.PointAt(3.9f).Z, 1.0f));

        SurfaceHit hit = ScenePicking.Pick(scene, new Float2(0.5f, 0.5f));
        Assert.True(hit.Hit);
        Assert.Equal(box, hit.Entity);
        Assert.True(IsNear(hit.Position.Z, 1.0f));
        Assert.True(IsNear(hit.Normal.Z, 1.0f));
        Assert.True(IsNear(hit.Distance, 3.9f)); // from the near plane at z = 4.9

        // The corner looks past the cube.
        SurfaceHit past = ScenePicking.Pick(scene, new Float2(0.0f, 0.0f));
        Assert.False(past.Hit);
        Assert.Equal(EntityHandle.Invalid, past.Entity);

        // A hidden mesh is not under the pointer.
        meshes.Edit(box).Visible = false;
        Assert.False(ScenePicking.Pick(scene, new Float2(0.5f, 0.5f)).Hit);
    }

    [Fact]
    public void ASceneWithNoCameraHasNoRayAndPicksNothing()
    {
        using Scene scene = new Scene("world");
        Ray ray = ScenePicking.ViewRay(scene, new Float2(0.5f, 0.5f));
        Assert.Equal(0.0f, Math.Length(ray.Direction));
        Assert.False(ScenePicking.Pick(scene, new Float2(0.5f, 0.5f)).Hit);
    }

    // The scene's primary camera at (0, 0, 5), looking down -z (the engine's forward).
    private static ref CameraComponent AddCamera(Scene scene)
    {
        CameraComponentManager cameras = scene.AddSystem<CameraComponentManager>();
        EntityHandle eye = scene.CreateEntity("camera");
        scene.SetLocalPosition(eye, new Float3(0.0f, 0.0f, 5.0f));
        ref CameraComponent camera = ref cameras.Add(eye);
        camera.Aspect = 1.0f;
        return ref camera;
    }
}
