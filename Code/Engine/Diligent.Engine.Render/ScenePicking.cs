using System;
using Diligent.Core;
using Diligent.Render;
using Diligent.Scenes;

namespace Diligent.Engine.Render;

/// What ScenePicking.Pick found under a point: the entity whose drawn surface the view ray met
/// first, how far along the ray, where and facing which way. Hit is false on a miss, and every
/// other field is then meaningless.
public struct SurfaceHit
{
    public bool Hit = false;

    /// The entity the ray met, or Invalid on a miss.
    public EntityHandle Entity = EntityHandle.Invalid;

    /// World units along the ray; -1 on a miss.
    public float Distance = -1.0f;

    public Float3 Position = new Float3(0, 0, 0);

    public Float3 Normal = new Float3(0, 0, 0);

    public SurfaceHit()
    {
    }
}

/// Pointing at a scene's world: the ray under a point on its view and the entity drawn there. The
/// point is 0 to 1 across and down from the view's top left, as Input.Pointer() reads it.
public static class ScenePicking
{
    /// The world ray under `point` on the view the scene was last drawn in: through its camera as
    /// drawn, at the shape it drew at, so a letterboxed or stretched view needs no size from the
    /// game. Before the scene is first drawn (or with no window) the camera's own aspect stands
    /// in. A zero ray (no direction) when the scene has no camera.
    public static Ray ViewRay(Scene scene, Float2 point) => ViewRay(scene, point, out _);

    /// The entity whose drawn surface is under `point` (as ViewRay), nearest first, up to the
    /// camera's far plane: the triangles of its visible meshes (a skinned mesh in its bind pose),
    /// no physics needed. Hit is false on a miss. For what physics sees, cast ViewRay's ray.
    public static SurfaceHit Pick(Scene scene, Float2 point)
    {
        SurfaceHit result = new SurfaceHit();
        Ray ray = ViewRay(scene, point, out float reach);
        if (reach <= 0.0f)
        {
            return result;
        }

        MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();

        // A hidden mesh is not under the pointer: the player cannot see it.
        bool Shown(EntityHandle entity)
        {
            if (meshes == null || !meshes.Has(entity))
            {
                return true;
            }

            return meshes.Get(entity).Visible;
        }

        if (!scene.RaycastSurface(ray.Origin, ray.Direction, reach, Shown, out SceneSurfaceHit hit))
        {
            return result;
        }

        result.Hit = true;
        result.Entity = hit.Entity;
        result.Distance = hit.Distance;
        result.Position = hit.Position;
        result.Normal = hit.Normal;
        return result;
    }

    private static Ray ViewRay(Scene scene, Float2 point, out float reach)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ViewCamera camera = new ViewCamera();
        CameraComponentManager? cameras = scene.GetSystem<CameraComponentManager>();
        bool found = ((cameras != null) && cameras.DrawnCamera(out camera))
            || RenderExtract.ExtractPrimaryCamera(scene, ref camera);
        if (!found)
        {
            reach = 0.0f;
            return new Ray();
        }

        return camera.RayThrough(point, out reach);
    }
}
