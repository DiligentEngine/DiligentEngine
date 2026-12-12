using System;
using Diligent.Engine.Physics;
using Diligent.Engine.Render;
using Diligent.Engine.Spline;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.Physics;
using Diligent.Spline;
using static Diligent.Core.Math;
using static Diligent.Editor.Scene.GizmoDrawHelpers;

namespace Diligent.Editor.Scene;

public static class BuiltinGizmoRenderers
{
    /// Every renderer the scene page ships with.
    public static void Register(GizmoRendererRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        registry.Register(new LightGizmoRenderer());
        registry.Register(new ReflectionProbeGizmoRenderer());
        registry.Register(new CameraGizmoRenderer());
        registry.Register(new DecalGizmoRenderer());
        registry.Register(new LodOverlayGizmoRenderer());
        registry.Register(new PhysicsColliderGizmoRenderer());
        registry.Register(new ChildColliderGizmoRenderer());
        registry.Register(new CharacterColliderGizmoRenderer());
        registry.Register(new JointGizmoRenderer());
        registry.Register(new SplineGizmoRenderer());
        registry.Register(new TwoBoneIkGizmoRenderer());
        registry.Register(new AimIkGizmoRenderer());
        registry.Register(new FootIkGizmoRenderer());
    }
}
