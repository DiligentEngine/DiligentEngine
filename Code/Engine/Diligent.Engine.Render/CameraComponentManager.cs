using System;
using System.Runtime.CompilerServices;
using Diligent.Render;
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

    private ViewCamera m_drawnCamera = new ViewCamera();
    private bool m_drawn;

    /// The camera the scene was last drawn through by its own camera, at the shape it drew at and
    /// unjittered: what a game's view ray goes through, so a pointer meets what it is over. False
    /// when the scene has not been drawn that way (headless, or only through an editor's camera).
    public bool DrawnCamera(out ViewCamera camera)
    {
        camera = m_drawnCamera;
        return m_drawn;
    }

    /// The renderer's, as it draws the scene through its own camera.
    internal void SetDrawnCamera(ViewCamera camera)
    {
        m_drawnCamera = camera;
        m_drawn = true;
    }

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
