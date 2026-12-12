using System.Collections.Generic;
using Diligent.Core;
using Diligent.Physics.Resource;
using Diligent.Render;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// What a component gizmo draws with and against. Everything borrowed; the registry fills in the
/// per entity fields as it walks.
public sealed class GizmoContext
{
    public DebugDraw? Debug;
    public Diligent.Scenes.Scene? Scene;
    public Float3 CameraPosition = Float3.Zero;

    /// The view the LOD overlay judges coverage against; none hides the overlay.
    ///
    /// A NULLABLE VALUE where the Beef held a pointer to the caller's camera: the page hands over
    /// the camera it has, and the overlay reads the copy.
    public ViewCamera? ViewCamera;

    public bool LodOverlay;

    /// The editor's Show Colliders toggle; the runtime's debug draw is separate.
    public bool ShowColliders;

    /// Set per entity by the registry: an inactive entity draws dimmed, not skipped.
    public bool EntityEffectivelyActive = true;
}
