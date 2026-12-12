using System;
using Diligent.Core;
using Diligent.Physics;
using Diligent.Physics.Resource;
using Diligent.Render;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

/// Draws the viewport gizmo for one component type.
///
/// `component` is the LIVE component BOXED, where the Beef took its address in the manager's pool:
/// a C# pool is a managed array, so the manager hands out a box (see ComponentFieldAccess).
public interface IGizmoRenderer
{
    Type ComponentType { get; }

    /// Whether the gizmo shows on entities that are not selected: a collider outline does, a
    /// light's range sphere does not.
    bool DrawWhenUnselected => false;

    void Draw(object component, EntityHandle owner, GizmoContext ctx);

    /// Whether it draws anything at all this frame: off, it is not asked for a single component (a
    /// toggle driven overlay with its toggle off). The default is always on.
    bool IsOn(GizmoContext ctx) => true;
}
