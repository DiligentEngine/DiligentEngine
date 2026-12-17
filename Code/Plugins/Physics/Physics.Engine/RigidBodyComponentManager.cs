using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Physics;
using Diligent.Scenes;

namespace Diligent.Engine.Physics;

/// The pool of physics bodies, and the static level geometry they make: the static, solid bodies'
/// collision shapes, which the navigation bake reads. It measures its entities for the scene too
/// (ISceneEntityBounds): a body's own shape, as authored, through the entity's world matrix. The
/// manager rather than the physics scene system, which exists only while simulating.
public class RigidBodyComponentManager : ResourceBindingComponentManager<RigidBodyComponent>,
    IStaticGeometrySource, ISceneEntityBounds
{
    /// BORROWED: the scene's physics system while its world runs, else null.
    private IPhysicsReleaser? m_releaser;

    public override IStaticGeometrySource AsStaticGeometrySource => this;

    public override ISceneEntityBounds AsEntityBounds => this;

    public void SetReleaser(IPhysicsReleaser releaser) => m_releaser = releaser;

    /// A removed component's body leaves the world with it.
    protected override void OnComponentDestroyed(ref RigidBodyComponent component,
        EntityHandle entity)
    {
        if ((m_releaser != null) && component.Body.IsValid)
        {
            m_releaser.ReleaseBody(component.Body);
        }

        component.Body = new BodyId();
    }

    public bool EntityBounds(Scene scene, EntityHandle entity, out AABB outBounds)
    {
        outBounds = AABB.Empty();
        ref readonly RigidBodyComponent c = ref Get(entity);
        return !Unsafe.IsNullRef(in c)
            && ShapeBounds.World(scene, entity, c.Shape, c.HalfExtents, c.Radius, c.HalfHeight,
                c.CollisionShape.Get, out outBounds);
    }

    /// Static, solid bodies only: a dynamic or kinematic body moves and a trigger lets things
    /// through, so neither is level geometry (a character is no rigid body at all). An inactive
    /// entity has no body, as at scene start. Needs no world: the bake runs in edit mode.
    public void CollectStaticGeometry(Scene scene, AABB bounds, float detail,
        List<Float3> outTriangles)
    {
        System.ArgumentNullException.ThrowIfNull(scene);

        BodyBuffers buffers = new BodyBuffers();
        List<BodyDesc> bodies = [];
        foreach (EntityHandle entity in Owners)
        {
            ref readonly RigidBodyComponent component = ref Get(entity);
            if ((component.Motion != MotionKind.Static) || component.IsTrigger
                || !scene.IsEffectivelyActive(entity))
            {
                continue;
            }

            BodyDesc desc = new BodyDesc();
            if (PhysicsBodies.Describe(scene, in component, entity, desc, buffers))
            {
                bodies.Add(desc);
            }
        }

        int failed = PhysicsTriangles.AppendBodyTriangles(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(bodies), bounds,
            outTriangles);
        if (failed > 0)
        {
            string why = "have a shape that does not build; they are left out of the static "
                + "geometry";
            GlobalLogger.Log(LogLevel.Warning, $"Physics: {failed} static bodies {why}");
        }
    }
}
