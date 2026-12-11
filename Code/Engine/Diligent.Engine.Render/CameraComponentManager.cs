using System;
using System.Runtime.CompilerServices;
using Diligent.Scenes;

namespace Diligent.Engine.Render;

/// The pool of cameras.
public class CameraComponentManager : ResourceBindingComponentManager<CameraComponent>
{
    /// Who may take the scene's view from its primary camera: a sequence's camera cut names a
    /// camera for as long as its section runs. The camera pick takes the winning claim's camera
    /// before the primary one (SceneClaims says which wins).
    ///
    /// The Beef deleted it with the manager; nothing owns it here.
    public SceneClaims<EntityHandle> ViewClaims { get; } = new SceneClaims<EntityHandle>();

    /// The camera the winning claim names; unassigned when no claim is held.
    public EntityHandle ClaimedView =>
        ViewClaims.Winning(out EntityHandle camera) ? camera : EntityHandle.Invalid;

    /// Points the entity's camera at the texture `id` (a render texture asset): it then draws
    /// into that texture instead of the screen. A nil id clears the target, so the camera may
    /// be the screen's again. Bound through the manager the scene was resolved with, as
    /// SetMesh binds. False for an entity without a camera.
    public bool SetTarget(EntityHandle entity, Guid id)
    {
        ref CameraComponent component = ref Edit(entity);
        if (Unsafe.IsNullRef(ref component))
        {
            return false;
        }

        component.Target.SetId(id);
        component.Target.Rebind(Resources);
        return true;
    }
}
