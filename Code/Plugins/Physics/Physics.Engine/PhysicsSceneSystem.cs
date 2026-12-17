using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Physics;
using Diligent.Physics.Resource;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Math;
using static Diligent.Profiling.GlobalProfiler;

namespace Diligent.Engine.Physics;

/// The per scene physics runtime.
///
/// It owns the scene's world, builds the bodies, joints and characters when the scene starts, steps
/// on the FIXED clock, and hands the render frame interpolated poses.
///
/// SIMULATION ONLY: an editor's edit mode runs nothing.
///
/// DISPOSABLE where the Beef freed its world in a destructor: the scene disposes every system that
/// is, and a stop drops the world before then.
public class PhysicsSceneSystem : SceneSystem, ISceneRayQuery, IPhysicsReleaser,
    ISharedCookedShapes, IDisposable
{
    private readonly PhysicsSceneSettings m_settings = new PhysicsSceneSettings();
    private readonly List<ContactEvent> m_events = [];

    /// Sample buffers held alive across ONE body build, because the backend copies them when the
    /// body is created rather than when the shape is described.
    private readonly BodyBuffers m_bodyBuffers = new BodyBuffers();

    /// The static collider sources not ready at the last ask, asked again each step. BORROWED:
    /// they are the scene's systems.
    private readonly List<IStaticColliderSource> m_pendingCapsuleSources = [];

    /// What removed components held (their entities destroyed, or the components taken off),
    /// dropped at the next reconcile.
    private readonly List<BodyId> m_releasedBodies = [];
    private readonly List<CharacterId> m_releasedCharacters = [];
    private readonly List<JointId> m_releasedJoints = [];

    /// One world shape per collision shape resource, which every collider naming it uses. An
    /// entry keeps the resource's handle (a retained proxy, which also keeps the resource loaded)
    /// beside the product it was made from, so a reloaded product is a new entry; one no body or
    /// collider in the scene names any more, or whose product was replaced, is let go at the next
    /// reconcile.
    private sealed class SharedShape
    {
        public object? Product;
        public Proxy<CollisionShape> Handle;
        public ShapeHandle Shape;
    }

    private readonly List<SharedShape> m_sharedShapes = [];

    /// The resources the scene names, gathered at each release and kept between them so a step
    /// does not allocate a set.
    private readonly HashSet<ResourceHandle> m_namedShapes = [];

    /// From the active backend (PhysicsScene.ActiveBackend).
    private IPhysicsWorld? m_world;

    /// The backend the world came from, and what it supports: what it lacks is said and left out
    /// (PhysicsUnsupported), never half made.
    private string m_backendId = "";
    private PhysicsFeatures m_features = new PhysicsFeatures();

    /// How long they have been waited for, in seconds, and whether that was said.
    private float m_capsuleWait;
    private bool m_warnedCapsules;

    public override bool IsSimulationOnly => true;

    public override Type SettingsType => typeof(PhysicsSceneSettings);

    public override object Settings => m_settings;

    public override string SettingsId => "physics";

    /// 2: the world's budgets.
    public override uint SettingsDataVersion => 2;

    public override uint SettingsMinReadDataVersion => 1;

    /// Rays against the world's solid bodies for systems that do not depend on physics (foot IK
    /// finds the ground under a foot): triggers are skipped, a checkpoint is not a floor.
    public override ISceneRayQuery AsRayQuery => this;

    public PhysicsSceneSettings PhysicsSettings => m_settings;

    public IPhysicsWorld? World => m_world;

    public Scene? OwningScene => Scene;

    public Span<ContactEvent> Events => CollectionsMarshal.AsSpan(m_events);

    public Float3 Gravity => (m_world != null) ? m_world.Gravity : new Float3(0, 0, 0);

    public int BodyCount => (m_world != null) ? m_world.BodyCount : 0;

    // IPhysicsReleaser: what a removed component held, queued for the next reconcile rather than
    // dropped now, because a joint still holding a released body has to go first.
    public void ReleaseBody(BodyId body) => m_releasedBodies.Add(body);

    public void ReleaseCharacter(CharacterId character) => m_releasedCharacters.Add(character);

    public void ReleaseJoint(JointId joint) => m_releasedJoints.Add(joint);

    public override void SerializeSettings(ISerializer ar) => m_settings.Serialize(ar);

    // ISharedCookedShapes.
    public ShapeHandle ShapeFor(CollisionShape? shape, ResourceHandle? handle)
    {
        if ((shape == null) || (handle == null) || (m_world == null))
        {
            return new ShapeHandle();
        }

        foreach (SharedShape entry in m_sharedShapes)
        {
            if (ReferenceEquals(entry.Product, shape)
                && ReferenceEquals(entry.Handle.Handle, handle))
            {
                return entry.Shape;
            }
        }

        ShapeDesc data = new ShapeDesc
        {
            Kind = ShapeKind.Cooked,
            Geometry = shape.Geometry.View,
            Cache = shape.CacheFor(m_world.BackendId),
        };
        ShapeHandle id = m_world.CreateShape(data);
        if (!id.IsValid)
        {
            return new ShapeHandle();
        }

        SharedShape added = new SharedShape
        {
            Product = shape,
            Handle = new Proxy<CollisionShape>(handle),
            Shape = id,
        };
        added.Handle.Retain();
        m_sharedShapes.Add(added);
        return id;
    }

    /// The world shapes shared now, one per collision shape resource in use.
    public int SharedShapeCount => m_sharedShapes.Count;

    /// Lets go of shared shapes whose resource no body or collider in the scene names any more
    /// (taken off, or pointed elsewhere) or whose product was replaced by a reload: the bodies made
    /// with them keep theirs. With `all`, every one (the world is going).
    private void ReleaseSharedShapes(bool all)
    {
        if (m_sharedShapes.Count == 0)
        {
            return;
        }

        HashSet<ResourceHandle> named = m_namedShapes;
        named.Clear();
        if (!all && (Scene != null))
        {
            Scene.GetSystem<RigidBodyComponentManager>()?.ForEach(
                (in RigidBodyComponent component, EntityHandle entity) =>
                {
                    ResourceHandle? handle = component.CollisionShape.Handle;
                    if ((component.Shape == ShapeKind.Cooked) && (handle != null))
                    {
                        _ = named.Add(handle);
                    }
                });
            Scene.GetSystem<ColliderComponentManager>()?.ForEach(
                (in ColliderComponent component, EntityHandle entity) =>
                {
                    ResourceHandle? handle = component.CollisionShape.Handle;
                    if ((component.Shape == ShapeKind.Cooked) && (handle != null))
                    {
                        _ = named.Add(handle);
                    }
                });
        }

        for (int i = m_sharedShapes.Count - 1; i >= 0; i--)
        {
            SharedShape entry = m_sharedShapes[i];
            ResourceHandle? handle = entry.Handle.Handle;
            if (!all && (handle != null) && ReferenceEquals(handle.Product, entry.Product)
                && named.Contains(handle))
            {
                continue;
            }

            m_world?.DestroyShape(entry.Shape);
            entry.Handle.Forget();
            m_sharedShapes.RemoveAt(i);
        }

        named.Clear();
    }

    public void Dispose()
    {
        // The entries' retained handles are given back; the world goes after with its shapes.
        ReleaseSharedShapes(true);
        m_world?.Dispose();
        m_world = null;
        GC.SuppressFinalize(this);
    }

    // ---- scene queries --------------------------------------------------------------------
    //
    // They live where the world does, and they are the surface for asking the scene about space:
    // what is at a point, what a ray meets, how heavy the world is. Every one answers something
    // explicit rather than mutating state to read back.

    public void SetGravity(Float3 gravity) => m_world?.SetGravity(gravity);

    /// A ray against this scene's world, answering the CLOSEST hit. Direction must be unit length:
    /// Distance scales by its magnitude otherwise. A ray that starts inside a body (a character's
    /// own capsule) passes out of it; `ignore`'s bodies are passed over.
    public PhysicsHit RayCast(Float3 from, Float3 direction, float maxDistance,
        uint groupMask = 0xFFFFFFFF, EntityHandle ignore = default)
    {
        PhysicsHit result = new PhysicsHit();
        if (m_world == null)
        {
            return result;
        }

        if (m_world.RayCast(from, direction, maxDistance, out RayHit hit, groupMask, false,
            IgnoredWord(ignore)))
        {
            FillHit(ref result, hit, maxDistance);
        }

        return result;
    }

    public bool CastRay(Float3 origin, Float3 direction, float maxDistance, uint groupMask,
        out SceneRayHit outHit)
    {
        outHit = new SceneRayHit();
        if (m_world == null)
        {
            return false;
        }

        if (!m_world.RayCast(origin, direction, maxDistance, out RayHit hit, groupMask, true))
        {
            return false;
        }

        outHit.Distance = hit.Fraction * maxDistance;
        outHit.Position = hit.Position;
        outHit.Normal = hit.Normal;
        return true;
    }

    /// A swept SPHERE from `from` along `direction`, answering the closest hit. Like RayCast with a
    /// volume: the ray that slips through a gap a fat projectile cannot.
    public PhysicsHit SphereCast(Float3 from, Float3 direction, float maxDistance, float radius,
        uint groupMask = 0xFFFFFFFF, EntityHandle ignore = default)
    {
        PhysicsHit result = new PhysicsHit();
        if (m_world == null)
        {
            return result;
        }

        QueryShape shape = new QueryShape
        {
            Kind = ShapeKind.Sphere,
            Radius = radius,
        };
        if (m_world.ShapeCast(shape, from, Quaternion.Identity, direction, maxDistance,
            out RayHit hit, groupMask, IgnoredWord(ignore)))
        {
            FillHit(ref result, hit, maxDistance);
        }

        return result;
    }

    /// The body NEAREST `center` whose shape overlaps a sphere of `radius` there, or Hit false.
    ///
    /// One handle rather than a list, because "act on the closest thing in range" is what a caller
    /// asks far more often than "act on all of them", and the group mask does the category
    /// filtering. Nearest is by body ORIGIN, and Position is that origin; an overlap has no contact
    /// surface, so Normal is zero.
    public PhysicsHit NearestOverlap(Float3 center, float radius, uint groupMask = 0xFFFFFFFF)
    {
        PhysicsHit result = new PhysicsHit();
        if (m_world == null)
        {
            return result;
        }

        QueryShape shape = new QueryShape
        {
            Kind = ShapeKind.Sphere,
            Radius = radius,
        };
        List<BodyId> bodies = [];
        m_world.ShapeOverlap(shape, center, Quaternion.Identity, bodies, groupMask);

        float bestSq = float.MaxValue;
        foreach (BodyId body in bodies)
        {
            m_world.GetBodyTransform(body, out Float3 position, out _);
            Float3 d = position - center;
            float dSq = Dot(d, d);
            if (dSq < bestSq)
            {
                bestSq = dSq;
                result.Hit = true;
                result.Entity = PhysicsEntityPacking.UnpackEntity(m_world.UserData(body));
                result.Position = position;
            }
        }

        if (result.Hit)
        {
            result.Distance = Sqrt(bestSq);
            result.Material = MaterialOf(result.Entity);
        }

        return result;
    }

    /// Every entity whose body overlaps a sphere of `radius` at `center`, filtered to the group
    /// mask. Bodies carrying no live entity are left out rather than answered as Invalid.
    public void OverlapSphere(Float3 center, float radius, List<EntityHandle> outEntities,
        uint groupMask = 0xFFFFFFFF)
    {
        ArgumentNullException.ThrowIfNull(outEntities);

        outEntities.Clear();
        if ((m_world == null) || (Scene == null))
        {
            return;
        }

        QueryShape shape = new QueryShape
        {
            Kind = ShapeKind.Sphere,
            Radius = radius,
        };
        List<BodyId> bodies = [];
        m_world.ShapeOverlap(shape, center, Quaternion.Identity, bodies, groupMask);
        foreach (BodyId body in bodies)
        {
            EntityHandle entity = PhysicsEntityPacking.UnpackEntity(m_world.UserData(body));
            if (Scene.IsValid(entity))
            {
                outEntities.Add(entity);
            }
        }
    }

    /// Launches a body, QUEUEING the impulse when the body does not exist yet.
    ///
    /// Spawning a thing and throwing it in the same frame is the case: the world exists but this
    /// body is not assembled until the next step, and applying the impulse straight to a missing
    /// body would drop it silently and leave the thing to fall. The queue is flushed once, where
    /// the body is created.
    ///
    /// It lives here rather than on a facade, because it is the world that makes it possible and a
    /// facade would only forward.
    public void ApplyImpulse(EntityHandle entity, Float3 impulse)
    {
        ref RigidBodyComponent component = ref BodyOf(entity);
        if (Unsafe.IsNullRef(ref component))
        {
            return;
        }

        if ((m_world != null) && component.Body.IsValid)
        {
            m_world.AddImpulse(component.Body, impulse);
            return;
        }

        component.PendingImpulse += impulse;
    }

    /// Sets the entity's body moving at `velocity` (m/s) now: a launch, a dash, a hard stop. A body
    /// not built yet (spawned this frame) takes it when it is, as an impulse does.
    public void SetVelocity(EntityHandle entity, Float3 velocity)
    {
        ref RigidBodyComponent component = ref BodyOf(entity);
        if (Unsafe.IsNullRef(ref component))
        {
            return;
        }

        if ((m_world != null) && component.Body.IsValid)
        {
            m_world.SetLinearVelocity(component.Body, velocity);
            return;
        }

        component.PendingVelocity = velocity;
        component.HasPendingVelocity = true;
    }

    /// The body's velocity in m/s; zero without a built body.
    public Float3 Velocity(EntityHandle entity)
    {
        ref RigidBodyComponent component = ref BodyOf(entity);
        return (!Unsafe.IsNullRef(ref component) && (m_world != null) && component.Body.IsValid)
            ? m_world.LinearVelocity(component.Body)
            : new Float3(0, 0, 0);
    }

    /// Holds a steady force (newtons) on the entity's dynamic body, every physics step until it is
    /// set again (zero lets go): thrust, wind, a tractor beam. Holding it is what makes it right at
    /// any frame rate; a per frame push would land on whichever step came next, or none.
    public void SetForce(EntityHandle entity, Float3 force)
    {
        ref RigidBodyComponent component = ref BodyOf(entity);
        if (!Unsafe.IsNullRef(ref component))
        {
            component.HeldForce = force;
        }
    }

    // ---- the play lifecycle ----

    public override void OnSceneStarted()
    {
        // The world matrices are current before this fires, so the bodies build from the AUTHORED
        // layout rather than from identity matrices no update has touched yet.
        PhysicsWorldSettings settings = new PhysicsWorldSettings
        {
            Gravity = m_settings.Gravity,
            MaxBodies = System.Math.Max(m_settings.MaxBodies, 1u),
            MaxBodyPairs = System.Math.Max(m_settings.MaxBodyPairs, 1u),
            MaxContactConstraints =
                System.Math.Max(m_settings.MaxContactConstraints, 1u),
        };

        int rows = System.Math.Min(m_settings.GroupCollides.Count,
            PhysicsWorldSettings.CollisionGroupCount);
        for (int i = 0; i < rows; i++)
        {
            settings.GroupCollides[i] = m_settings.GroupCollides[i];
        }

        IPhysicsBackend? backend = PhysicsScene.ActiveBackend();
        if (backend == null)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Physics: no physics backend is registered: the scene runs without physics");
            return;
        }

        m_world = backend.CreateWorld(settings);
        m_backendId = backend.Id;
        m_features = backend.Features;
        if (m_world == null)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Physics: the '{backend.Id}' physics backend made no world: the scene runs without physics");
            return;
        }

        // A component removed while the world runs gives back what it held.
        SetReleasers(this);

        BuildBodies();
        BuildStaticCapsules();
        BuildJoints();
        BuildCharacters();
    }

    public override void OnSceneStopped()
    {
        // What the world held goes with it.
        SetReleasers(null);
        m_releasedBodies.Clear();
        m_releasedCharacters.Clear();
        m_releasedJoints.Clear();

        if (Scene != null)
        {
            Scene.GetSystem<RigidBodyComponentManager>()?.ForEachEdit(
                (ref RigidBodyComponent component, EntityHandle entity) =>
                {
                    component.Body = new BodyId();
                    component.SimActive = false;

                    // The queue belongs to the RUN: an impulse queued in the last frame before a
                    // stop must not fire as an unexplained kick at the next play.
                    component.PendingImpulse = new Float3(0, 0, 0);
                    component.HasPendingVelocity = false;
                    component.HeldForce = new Float3(0, 0, 0);
                });

            Scene.GetSystem<JointComponentManager>()?.ForEachEdit(
                (ref JointComponent component, EntityHandle entity) =>
                {
                    component.Joint = default;
                    component.SimActive = false;
                });

            Scene.GetSystem<CharacterComponentManager>()?.ForEachEdit(
                (ref CharacterComponent component, EntityHandle entity) =>
                {
                    component.Character = default;
                    component.SimActive = false;
                });
        }

        m_events.Clear();

        // The capsule bodies drop with the world.
        m_pendingCapsuleSources.Clear();
        m_capsuleWait = 0.0f;
        m_warnedCapsules = false;
        ReleaseSharedShapes(true); // the world's shapes go with it
        m_world?.Dispose();
        m_world = null;
    }

    // ---- the fixed step ----

    public override void OnFixedUpdate(float fixedDeltaTime)
    {
        if ((m_world == null) || (Scene == null))
        {
            return;
        }

        // A source still resolving at the start is solid once it is ready.
        RetryStaticCapsules(fixedDeltaTime);

        RigidBodyComponentManager? bodies = Scene.GetSystem<RigidBodyComponentManager>();
        if (bodies == null)
        {
            return;
        }

        using (ProfileScope("Physics.Step"))
        {
            // The active edges settle BEFORE this step simulates, so a body that just went away
            // does not take one more step first.
            ReconcileActiveState();

            // A dynamic body whose entity was moved by someone else since the last write (a
            // caller, the editor's gizmo) is moved there: a teleport, its velocity kept.
            bodies.ForEachEdit((ref RigidBodyComponent component, EntityHandle entity) =>
            {
                if (!component.Body.IsValid || (component.EffectiveMotion != MotionKind.Dynamic))
                {
                    return;
                }

                if (!Decompose(Scene.GetWorldMatrix(entity), out Float3 position,
                    out Quaternion rotation, out _))
                {
                    return;
                }

                Float3 moved = position - component.WrittenPosition;

                // 1: the same rotation.
                float turn = Abs(Dot(rotation, component.WrittenRotation));
                if ((Dot(moved, moved) <= 1e-6f) && (turn >= 0.99999f))
                {
                    return;
                }

                m_world.SetBodyTransform(component.Body, position, rotation);
                component.PrevPosition = position;
                component.CurrPosition = position;
                component.WrittenPosition = position;
                component.PrevRotation = rotation;
                component.CurrRotation = rotation;
                component.WrittenRotation = rotation;
            });

            // A KINEMATIC body follows the scene, moved by velocity toward this step's target
            // rather than teleported, so what it pushes is pushed rather than penetrated.
            bodies.ForEach((in RigidBodyComponent component, EntityHandle entity) =>
            {
                if (!component.Body.IsValid
                    || (component.EffectiveMotion != MotionKind.Kinematic))
                {
                    return;
                }

                if (Decompose(Scene.GetWorldMatrix(entity), out Float3 position,
                    out Quaternion rotation, out _))
                {
                    m_world.MoveKinematic(component.Body, position, rotation, fixedDeltaTime);
                }
            });

            // Held forces (SetForce): the world clears a force after each step, so a force a
            // caller holds is added again before every step it should act in.
            bodies.ForEach((in RigidBodyComponent component, EntityHandle entity) =>
            {
                if (component.Body.IsValid && (component.EffectiveMotion == MotionKind.Dynamic)
                    && ((component.HeldForce.X != 0.0f) || (component.HeldForce.Y != 0.0f)
                        || (component.HeldForce.Z != 0.0f)))
                {
                    m_world.AddForce(component.Body, component.HeldForce);
                }
            });

            // The motor fields are LIVE, so an inspector edit or a gameplay change applies on the
            // next step rather than at the next rebuild.
            Scene.GetSystem<JointComponentManager>()?.ForEach(
                (in JointComponent component, EntityHandle entity) =>
                {
                    if (component.Joint.IsValid)
                    {
                        m_world.SetJointMotor(component.Joint, component.MotorEnabled,
                            component.MotorTargetVelocity);
                    }
                });

            m_world.Step(fixedDeltaTime,
                (m_settings.CollisionSteps < 1) ? 1 : m_settings.CollisionSteps);

            m_events.Clear();
            m_world.DrainContacts(m_events);

            // Posted here, at the tick. The list clears every substep, so a frame with several
            // substeps would lose all but the last if it were read once a frame. A safe top level,
            // not nested in any call out: the sinks only queue.
            PostContacts();

            StepCharacters(fixedDeltaTime);

            // The dynamic poses into the double buffer, which is what the interpolation reads.
            bodies.ForEachEdit((ref RigidBodyComponent component, EntityHandle entity) =>
            {
                if (!component.Body.IsValid || (component.EffectiveMotion != MotionKind.Dynamic))
                {
                    return;
                }

                component.PrevPosition = component.CurrPosition;
                component.PrevRotation = component.CurrRotation;
                m_world.GetBodyTransform(component.Body, out component.CurrPosition,
                    out component.CurrRotation);
            });
        }
    }

    /// The render frame's interpolation, driven by the subsystem with the scene's own alpha.
    ///
    /// It writes WORLD poses converted back to local against the current parent, because the scene
    /// stores local transforms and physics works in world.
    public void ApplyInterpolation(float alpha)
    {
        if ((m_world == null) || (Scene == null) || !Scene.SimulationEnabled)
        {
            return;
        }

        RigidBodyComponentManager? bodies = Scene.GetSystem<RigidBodyComponentManager>();
        if (bodies == null)
        {
            return;
        }

        bodies.ForEachEdit((ref RigidBodyComponent component, EntityHandle entity) =>
        {
            if (!component.Body.IsValid || (component.EffectiveMotion != MotionKind.Dynamic))
            {
                return;
            }

            Float3 position = Lerp(component.PrevPosition, component.CurrPosition, alpha);
            Quaternion rotation = Slerp(component.PrevRotation, component.CurrRotation, alpha);

            // What the entity holds now: the teleport check's base.
            component.WrittenPosition = position;
            component.WrittenRotation = rotation;
            WriteWorldPose(entity, position, rotation, true);
        });

        Scene.GetSystem<CharacterComponentManager>()?.ForEach(
            (in CharacterComponent component, EntityHandle entity) =>
            {
                if (!component.Character.IsValid)
                {
                    return;
                }

                Float3 position = Lerp(component.PrevPosition, component.CurrPosition, alpha);

                // The ROTATION stays the scene's: which way a character faces is gameplay.
                WriteWorldPose(entity, position, Scene.GetLocalTransform(entity).Rotation, false);
            });
    }

    /// The user word of `entity`'s bodies, to pass them over in a query; none for an unassigned
    /// one.
    private static ulong? IgnoredWord(EntityHandle entity) =>
        entity.IsAssigned ? PhysicsEntityPacking.PackEntity(entity) : null;

    private static bool Moved(float now, float built) =>
        Abs(now - built) > (1e-4f * Max(Abs(built), 1.0f));

    /// What a body is built from besides its entity's scale: its authored fields and resources.
    ///
    /// The Beef folded each field's BYTES in with a pointer cast and took a resource's identity
    /// from its object address. The port mixes the same values through their hash codes, a
    /// reference's being its identity: the number is not the Beef's, and nothing compares it
    /// across builds, only against the one this build stored.
    private static ulong BuiltSignature(ref RigidBodyComponent component)
    {
        ulong hash = 1469598103934665603UL;
        Mix(ref hash, (byte)component.Motion);
        Mix(ref hash, (byte)component.Layer);
        Mix(ref hash, (byte)component.Shape);
        Mix(ref hash, component.HalfExtents.X);
        Mix(ref hash, component.HalfExtents.Y);
        Mix(ref hash, component.HalfExtents.Z);
        Mix(ref hash, component.Radius);
        Mix(ref hash, component.HalfHeight);
        Mix(ref hash, component.PlaneHalfExtent);
        Mix(ref hash, component.Friction);
        Mix(ref hash, component.Restitution);
        Mix(ref hash, component.LinearDamping);
        Mix(ref hash, component.AngularDamping);
        Mix(ref hash, component.IsTrigger ? 1 : 0);
        Mix(ref hash, component.ContinuousCollision ? 1 : 0);
        Mix(ref hash, component.Mass);
        Mix(ref hash, component.CollisionGroup);
        MixReference(ref hash, component.CollisionShape.Get);
        MixReference(ref hash, component.Heightfield.Get);
        MixReference(ref hash, component.Material.Get);
        return hash;
    }

    /// Folds a value's bytes into an FNV-1a hash.
    private static void Mix<T>(ref ulong hash, T value)
        where T : struct
    {
        Span<byte> bytes = MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref value, 1));
        foreach (byte b in bytes)
        {
            hash = (hash ^ b) * 1099511628211UL;
        }
    }

    /// A referenced object's IDENTITY, which is what the Beef mixed as its address.
    private static void MixReference(ref ulong hash, object? value) =>
        Mix(ref hash, (value != null) ? RuntimeHelpers.GetHashCode(value) : 0);

    private ref RigidBodyComponent BodyOf(EntityHandle entity)
    {
        RigidBodyComponentManager? bodies = Scene?.GetSystem<RigidBodyComponentManager>();
        if (bodies == null)
        {
            return ref Unsafe.NullRef<RigidBodyComponent>();
        }

        return ref bodies.Edit(entity);
    }

    private void FillHit(ref PhysicsHit result, RayHit hit, float maxDistance)
    {
        result.Hit = true;
        result.Entity = PhysicsEntityPacking.UnpackEntity(hit.UserData);
        result.Distance = hit.Fraction * maxDistance;
        result.Position = hit.Position;
        result.Normal = hit.Normal;
        result.Surface = (int)hit.Surface;
        result.Material = MaterialOf(result.Entity);
    }

    /// The physical material an entity's rigid body names, or nil without one.
    private Guid MaterialOf(EntityHandle entity)
    {
        RigidBodyComponentManager? bodies = Scene?.GetSystem<RigidBodyComponentManager>();
        if (bodies == null)
        {
            return Guid.Empty;
        }

        ref readonly RigidBodyComponent component = ref bodies.Get(entity);
        return Unsafe.IsNullRef(in component) ? Guid.Empty : component.Material.Id;
    }

    /// The standard recipe: grounded is a planar move plus a one shot jump, and airborne keeps the
    /// fall gravity has integrated while still steering horizontally.
    private void StepCharacters(float fixedDeltaTime)
    {
        CharacterComponentManager? characters = Scene!.GetSystem<CharacterComponentManager>();
        if (characters == null)
        {
            return;
        }

        Float3 gravity = m_world!.Gravity;
        characters.ForEachEdit((ref CharacterComponent component, EntityHandle entity) =>
        {
            if (!component.Character.IsValid)
            {
                return;
            }

            // A teleport snaps the character, drops its momentum and SKIPS this step's
            // integration so the snap is exact. The interpolation snaps with it, both ends of the
            // buffer being the destination, and the ground re-evaluates next step.
            if (component.TeleportPending)
            {
                m_world.SetCharacterPosition(component.Character, component.TeleportTo);
                m_world.SetCharacterVelocity(component.Character, new Float3(0, 0, 0));
                component.MoveVelocity = new Float3(0, 0, 0);
                component.DriveVelocity = new Float3(0, 0, 0);
                component.Velocity = new Float3(0, 0, 0);
                component.GroundNormal = new Float3(0, 1, 0);
                component.JumpSpeed = 0.0f;
                component.LaunchPending = false;
                component.PrevPosition = component.TeleportTo;
                component.CurrPosition = component.TeleportTo;
                component.Ground = CharacterGround.InAir;
                component.TeleportPending = false;
                return;
            }

            Float3 current = m_world.CharacterVelocity(component.Character);
            Float3 velocity =
                new Float3(component.MoveVelocity.X, 0.0f, component.MoveVelocity.Z);

            if (component.Driving)
            {
                // The caller's velocity as it is: it integrates gravity itself.
                velocity = component.DriveVelocity;
                component.LaunchPending = false;
                component.JumpSpeed = 0.0f;
            }
            else if (component.LaunchPending)
            {
                // A launch sets the vertical speed wherever the character is.
                velocity.Y = component.LaunchSpeed;
                component.LaunchPending = false;
                component.JumpSpeed = 0.0f;
            }
            else if (component.Ground == CharacterGround.OnGround)
            {
                if (component.JumpSpeed > 0.0f)
                {
                    velocity.Y = component.JumpSpeed;
                    component.JumpSpeed = 0.0f;
                }
            }
            else
            {
                velocity.Y = current.Y + (gravity.Y * fixedDeltaTime);
            }

            // The push force is live as well.
            m_world.SetCharacterStrength(component.Character, component.MaxStrength);
            m_world.SetCharacterVelocity(component.Character, velocity);
            m_world.UpdateCharacter(component.Character, fixedDeltaTime);

            component.Ground = m_world.GetCharacterGround(component.Character);
            component.PrevPosition = component.CurrPosition;
            component.CurrPosition = m_world.CharacterPosition(component.Character);
            component.GroundNormal = m_world.CharacterGroundNormal(component.Character);
            component.Velocity = (component.CurrPosition - component.PrevPosition)
                * (1.0f / fixedDeltaTime);
        });
    }

    /// Writes a world pose back as a local one against the current parent. The SCALE is left as
    /// authored: physics never scales a body, so taking it from here would quietly reset it.
    private void WriteWorldPose(EntityHandle entity, Float3 position, Quaternion rotation,
        bool writeRotation)
    {
        Transform local = Scene!.GetLocalTransform(entity);
        EntityHandle parent = Scene.GetParent(entity);

        if (parent.IsAssigned)
        {
            Float4x4 world =
                new Transform(position, rotation, new Float3(1, 1, 1)).ToMatrix();
            Float4x4 parentInverse = Inverse(Scene.GetWorldMatrix(parent));
            if (Decompose(world * parentInverse, out Float3 localPosition,
                out Quaternion localRotation, out _))
            {
                local.Position = localPosition;
                if (writeRotation)
                {
                    local.Rotation = localRotation;
                }
            }
        }
        else
        {
            local.Position = position;
            if (writeRotation)
            {
                local.Rotation = rotation;
            }
        }

        Scene.SetLocalTransform(entity, local);
    }

    // ---- building ----

    private void BuildBodies()
    {
        RigidBodyComponentManager? bodies = Scene!.GetSystem<RigidBodyComponentManager>();
        bodies?.ForEachEdit((ref RigidBodyComponent component, EntityHandle entity) =>
        {
            // An effectively inactive entity enters the world with NO body: the reconcile creates
            // one on the activation edge, so a scene that starts with the entity inactive never
            // simulates it at all.
            if (!Scene.IsEffectivelyActive(entity))
            {
                component.SimActive = false;
                return;
            }

            component.SimActive = true;
            CreateBodyForEntity(ref component, entity);
        });
    }

    /// Static content without an entity per piece (a forest's trunks): every system that is an
    /// IStaticColliderSource gives its capsules, one static body each in its group, owned by no
    /// entity. A source not ready yet is asked again each step.
    private void BuildStaticCapsules()
    {
        foreach (SceneSystem system in Scene!.Systems)
        {
            IStaticColliderSource? source = system.AsStaticColliderSource;
            if (source != null)
            {
                CollectCapsules(source);
            }
        }
    }

    private void CollectCapsules(IStaticColliderSource source)
    {
        List<StaticCapsule> capsules = [];
        if (!source.CollectStaticCapsules(Scene!, capsules))
        {
            m_pendingCapsuleSources.Add(source);
            return;
        }

        foreach (StaticCapsule capsule in capsules)
        {
            CreateCapsuleBody(capsule);
        }
    }

    private void RetryStaticCapsules(float fixedDeltaTime)
    {
        if (m_pendingCapsuleSources.Count == 0)
        {
            return;
        }

        List<IStaticColliderSource> pending = [.. m_pendingCapsuleSources];
        m_pendingCapsuleSources.Clear();
        foreach (IStaticColliderSource source in pending)
        {
            CollectCapsules(source);
        }

        m_capsuleWait += fixedDeltaTime;
        if ((m_pendingCapsuleSources.Count != 0) && (m_capsuleWait > 5.0f) && !m_warnedCapsules)
        {
            m_warnedCapsules = true;
            string why = "still not ready after 5 s: their content is not solid until it is";
            GlobalLogger.Log(LogLevel.Warning,
                $"Physics: {m_pendingCapsuleSources.Count} static collider source(s) {why}");
        }
    }

    /// An upright capsule from its foot up its height (the whole capsule; the cylinder between the
    /// caps is height - 2 radius, at least 0: a short one is a sphere sitting on the foot). It
    /// carries no entity, so a query that finds it reports none.
    private void CreateCapsuleBody(StaticCapsule capsule)
    {
        if (capsule.Radius <= 0.0f)
        {
            return;
        }

        BodyDesc desc = new BodyDesc
        {
            Motion = MotionKind.Static,
            Layer = PhysicsLayer.Static,
            Group = capsule.Group,

            // The invalid handle says "none" outright. Nought would unpack as (0, 0), which no live
            // entity holds only because a slot's generation is bumped before its first use.
            UserData = PhysicsEntityPacking.PackEntity(EntityHandle.Invalid),
        };
        float cylinder = Max(capsule.Height - (2.0f * capsule.Radius), 0.0f);
        desc.Shapes.Add(new ShapeDesc
        {
            Kind = (cylinder > 0.0f) ? ShapeKind.Capsule : ShapeKind.Sphere,
            Radius = capsule.Radius,
            HalfHeight = cylinder * 0.5f,
        });
        desc.Position = capsule.Foot
            + new Float3(0.0f, capsule.Radius + (cylinder * 0.5f), 0.0f);
        _ = m_world!.CreateBody(desc);
    }

    /// The entity's world scale, the body built at.
    private Float3 WorldScale(EntityHandle entity) =>
        Decompose(Scene!.GetWorldMatrix(entity), out _, out _, out Float3 scale)
            ? scale
            : new Float3(1, 1, 1);

    /// Whether the entity's scale moved off the one the body was built at. Compared with a
    /// tolerance: a decomposed matrix's scale wavers in its last bits from frame to frame (1.0,
    /// then 0.9999999), and a body rebuilt for that lost its joints, made again at the body's pose
    /// then, so a hinged flag slid down its pole a little each time.
    private bool Rescaled(ref RigidBodyComponent component, EntityHandle entity)
    {
        Float3 scale = WorldScale(entity);
        Float3 built = component.BuiltScale;
        return Moved(scale.X, built.X) || Moved(scale.Y, built.Y) || Moved(scale.Z, built.Z);
    }

    /// One entity's body, shared by the scene's start and the activation edge.
    ///
    /// It reads the entity's CURRENT world transform, so a body rebuilt on reactivation starts
    /// where the entity is NOW and with no velocity.
    private void CreateBodyForEntity(ref RigidBodyComponent component, EntityHandle entity)
    {
        // The sample buffers live until the body is created, which is where the backend copies
        // them.
        m_bodyBuffers.Clear();
        StringBuilder unsupported = new StringBuilder();
        PhysicsUnsupported.RigidBody(m_backendId, m_features, component, unsupported);
        if (unsupported.Length != 0)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Physics: '{Scene!.GetEntityName(entity)}': {unsupported}");
            if (PhysicsUnsupported.LacksShape(m_features, component.Shape))
            {
                return; // its own shape is one the backend lacks
            }
        }

        BodyDesc desc = new BodyDesc();
        if (!PhysicsBodies.Describe(Scene!, in component, entity, desc, m_bodyBuffers, this,
            m_features))
        {
            return;
        }

        if (!m_features.ContinuousCollision)
        {
            desc.ContinuousCollision = false;
        }

        Float3 position = desc.Position;
        Quaternion rotation = desc.Rotation;

        component.Body = m_world!.CreateBody(desc);

        // Static for a moving body over a static only shape.
        component.EffectiveMotion = m_world.MotionOf(component.Body);
        component.PrevPosition = position;
        component.CurrPosition = position;
        component.WrittenPosition = position;
        component.PrevRotation = rotation;
        component.CurrRotation = rotation;
        component.WrittenRotation = rotation;
        component.BuiltSignature = BuiltSignature(ref component);
        component.BuiltScale = WorldScale(entity);

        if (!component.Body.IsValid)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Physics: the body for '{Scene!.GetEntityName(entity)}' could not be created");
            return;
        }

        // Flush an impulse queued BEFORE the body existed, which is what spawning a thing and
        // launching it in the same frame produces.
        if ((component.PendingImpulse.X != 0.0f) || (component.PendingImpulse.Y != 0.0f)
            || (component.PendingImpulse.Z != 0.0f))
        {
            m_world.AddImpulse(component.Body, component.PendingImpulse);
            component.PendingImpulse = new Float3(0, 0, 0);
        }

        if (component.HasPendingVelocity)
        {
            m_world.SetLinearVelocity(component.Body, component.PendingVelocity);
            component.HasPendingVelocity = false;
        }
    }

    private void BuildCharacters()
    {
        CharacterComponentManager? characters = Scene!.GetSystem<CharacterComponentManager>();
        characters?.ForEachEdit((ref CharacterComponent component, EntityHandle entity) =>
        {
            if (!Scene.IsEffectivelyActive(entity))
            {
                // Built on the activation edge instead.
                component.SimActive = false;
                return;
            }

            component.SimActive = true;
            CreateCharacterForEntity(ref component, entity);
        });
    }

    /// A rebuilt character starts at the CURRENT pose with no momentum, which is the same toggle
    /// behaviour a body has.
    private void CreateCharacterForEntity(ref CharacterComponent component, EntityHandle entity)
    {
        StringBuilder unsupported = new StringBuilder();
        PhysicsUnsupported.Character(m_backendId, m_features, unsupported);
        if (unsupported.Length != 0)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Physics: '{Scene!.GetEntityName(entity)}': {unsupported}");
            return;
        }

        if (!Decompose(Scene!.GetWorldMatrix(entity), out Float3 position, out _,
            out _))
        {
            return;
        }

        CharacterDesc desc = new CharacterDesc
        {
            CapsuleRadius = component.Radius,
            CapsuleHalfHeight = component.HalfHeight,
            MaxSlopeDegrees = component.MaxSlopeDegrees,
            Mass = component.Mass,
            MaxStrength = component.MaxStrength,
            StepUp = component.StepUp,
            StepDown = component.StepDown,
            Position = position,
            UserData = PhysicsEntityPacking.PackEntity(entity),
        };

        component.Character = m_world!.CreateCharacter(desc);
        component.Ground = CharacterGround.InAir;
        component.PrevPosition = position;
        component.CurrPosition = position;
        component.MoveVelocity = new Float3(0, 0, 0);
        component.JumpSpeed = 0.0f;
        component.LaunchPending = false;
        component.TeleportPending = false;
    }

    /// AFTER the bodies: a joint references bodies that already exist.
    private void BuildJoints()
    {
        JointComponentManager? joints = Scene!.GetSystem<JointComponentManager>();
        if ((joints == null) || (Scene.GetSystem<RigidBodyComponentManager>() == null))
        {
            return;
        }

        joints.ForEachEdit((ref JointComponent component, EntityHandle entity) =>
        {
            if (!Scene.IsEffectivelyActive(entity))
            {
                component.SimActive = false;
                return;
            }

            component.SimActive = true;
            CreateJointForEntity(ref component, entity, true);
        });
    }

    /// One entity's joint.
    ///
    /// `logFailures` is on for the scene's start only. The reconcile retries SILENTLY, because a
    /// missing endpoint there usually means the target is inactive right now, which is a state
    /// rather than a mistake.
    private void CreateJointForEntity(ref JointComponent component, EntityHandle entity,
        bool logFailures)
    {
        StringBuilder unsupported = new StringBuilder();
        PhysicsUnsupported.Joint(m_backendId, m_features, component, unsupported);
        if (unsupported.Length != 0)
        {
            if (logFailures)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Physics: '{Scene!.GetEntityName(entity)}': {unsupported}");
            }

            return;
        }

        RigidBodyComponentManager? bodies = Scene!.GetSystem<RigidBodyComponentManager>();
        if (bodies == null)
        {
            return;
        }

        ref readonly RigidBodyComponent own = ref bodies.Get(entity);
        if (Unsafe.IsNullRef(in own))
        {
            if (logFailures)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Physics: '{Scene.GetEntityName(entity)}' has a joint but no rigid body on its entity");
            }

            return;
        }

        // The body is pending, so the reconcile will retry.
        if (!own.Body.IsValid)
        {
            return;
        }

        // An invalid target is an attachment to the WORLD.
        BodyId target = new BodyId();

        if (!component.TargetEntity.IsNil)
        {
            EntityHandle named = Scene.FindEntity(component.TargetEntity.Id);
            ref readonly RigidBodyComponent targetBody = ref Unsafe.NullRef<RigidBodyComponent>();
            if (named.IsAssigned)
            {
                targetBody = ref bodies.Get(named);
            }

            if (Unsafe.IsNullRef(in targetBody))
            {
                if (logFailures)
                {
                    string why = "names a joint target with no rigid body, so the joint was "
                        + "skipped";
                    GlobalLogger.Log(LogLevel.Warning,
                        $"Physics: '{Scene.GetEntityName(entity)}' {why}");
                }

                return;
            }

            // Inactive right now, so it is rebuilt when the target returns.
            if (!targetBody.Body.IsValid)
            {
                return;
            }

            target = targetBody.Body;
        }
        else
        {
            // The nearest ANCESTOR with a body, or the world.
            EntityHandle parent = Scene.GetParent(entity);
            while (parent.IsAssigned)
            {
                ref readonly RigidBodyComponent parentBody = ref bodies.Get(parent);
                if (!Unsafe.IsNullRef(in parentBody) && parentBody.Body.IsValid)
                {
                    target = parentBody.Body;
                    break;
                }

                parent = Scene.GetParent(parent);
            }
        }

        Float4x4 world = Scene.GetWorldMatrix(entity);

        JointDesc desc = new JointDesc
        {
            Kind = component.Kind,
            BodyA = own.Body,
            BodyB = target,
            Anchor = TransformPoint(component.LocalAnchor, world),
            Axis = Decompose(world, out _, out Quaternion rotation, out _)
                ? RotateVector(rotation, component.LocalAxis)
                : component.LocalAxis,
            LimitMin = component.LimitMin,
            LimitMax = component.LimitMax,
            MinDistance = component.MinDistance,
            MaxDistance = component.MaxDistance,
            MotorEnabled = component.MotorEnabled,
            MotorTargetVelocity = component.MotorTargetVelocity,
            MotorLimit = component.MotorLimit,
        };

        component.Joint = m_world!.CreateJoint(desc);
        if (!component.Joint.IsValid && logFailures)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Physics: the joint on '{Scene.GetEntityName(entity)}' could not be created");
        }
    }

    /// Whether the joint's own body is there and live: its rigid body may have been taken off.
    private bool JointBodyReady(EntityHandle entity)
    {
        RigidBodyComponentManager? bodies = Scene!.GetSystem<RigidBodyComponentManager>();
        if (bodies == null)
        {
            return false;
        }

        ref readonly RigidBodyComponent own = ref bodies.Get(entity);
        return !Unsafe.IsNullRef(in own) && own.Body.IsValid;
    }

    /// Destroys the joints that hold `body`, leaving their components without one: the joint pass
    /// makes each again once its bodies are ready.
    private void DropJointsHolding(BodyId body)
    {
        JointComponentManager? joints = Scene!.GetSystem<JointComponentManager>();
        joints?.ForEachEdit((ref JointComponent component, EntityHandle entity) =>
        {
            if (component.Joint.IsValid && m_world!.JointHolds(component.Joint, body))
            {
                m_world.DestroyJoint(component.Joint);
                component.Joint = default;
            }
        });
    }

    /// Whether the joint holds a body released this reconcile. An explicit target or the joint's
    /// own body is caught by the readiness checks, its component being gone; an ANCESTOR the joint
    /// resolved to is not, so it is asked of the world.
    private bool JointHoldsReleasedBody(JointId joint)
    {
        if (!joint.IsValid)
        {
            return false;
        }

        foreach (BodyId body in m_releasedBodies)
        {
            if (m_world!.JointHolds(joint, body))
            {
                return true;
            }
        }

        return false;
    }

    /// The managers hand back what removed components held to `releaser`: this while the world
    /// runs, null when there is none.
    private void SetReleasers(IPhysicsReleaser? releaser)
    {
        if (Scene == null)
        {
            return;
        }

        Scene.GetSystem<RigidBodyComponentManager>()?.SetReleaser(releaser!);
        Scene.GetSystem<CharacterComponentManager>()?.SetReleaser(releaser!);
        Scene.GetSystem<JointComponentManager>()?.SetReleaser(releaser!);
    }

    /// Whether an explicitly named target is ready.
    ///
    /// The EFFECTIVE ACTIVE term matters because joints reconcile BEFORE bodies: on the tick a
    /// target deactivates, its body is still alive during the joint pass, so gating on the body
    /// alone would keep the joint one tick past the body it references. Activation is the mirror
    /// image: the rebuilt body appears a pass later, so the joint returns on the tick after,
    /// through the silent retry.
    private bool JointTargetReady(ref JointComponent component)
    {
        if (component.TargetEntity.IsNil)
        {
            return true;
        }

        EntityHandle target = Scene!.FindEntity(component.TargetEntity.Id);
        if (!target.IsAssigned || !Scene.IsEffectivelyActive(target))
        {
            return false;
        }

        RigidBodyComponentManager? bodies = Scene.GetSystem<RigidBodyComponentManager>();
        if (bodies == null)
        {
            return false;
        }

        ref readonly RigidBodyComponent body = ref bodies.Get(target);
        return !Unsafe.IsNullRef(in body) && body.Body.IsValid;
    }

    /// Reconciles the world against the effective active EDGES, one latch per component.
    ///
    /// Latching per component makes this order independent and self healing: it does not matter
    /// which pass runs first or whether a component arrived before the scene loaded.
    ///
    /// Deactivation DESTROYS the body, character or joint rather than skipping its sync: the
    /// backend steps everything in its world, so a skipped sync would leave the thing simulating
    /// invisibly. Activation rebuilds from the current pose with no momentum.
    private void ReconcileActiveState()
    {
        // What removed components held: the joints now, the bodies and characters after the joint
        // pass below has let go of any joint still holding one.
        foreach (JointId joint in m_releasedJoints)
        {
            m_world!.DestroyJoint(joint);
        }

        m_releasedJoints.Clear();

        // JOINTS FIRST, which is the reverse of the start's build order: a joint whose referenced
        // body dies THIS reconcile must go while both bodies are still alive, so the surviving
        // side gets its wake.
        //
        // A joint reconciles on the full comparison rather than on its own entity's edge alone: an
        // ACTIVE entity's joint must also drop when its explicit target deactivates, because that
        // body is gone, and return when the target does.
        Scene!.GetSystem<JointComponentManager>()?.ForEachEdit(
            (ref JointComponent component, EntityHandle entity) =>
            {
                bool effective = Scene.IsEffectivelyActive(entity);
                component.SimActive = effective;

                // A joint kind the backend lacks is never made (said once, at start).
                bool want = effective && m_features.HasJoint(component.Kind)
                    && JointBodyReady(entity) && JointTargetReady(ref component)
                    && !JointHoldsReleasedBody(component.Joint);
                bool have = component.Joint.IsValid;
                if (want == have)
                {
                    return;
                }

                if (!want)
                {
                    m_world!.DestroyJoint(component.Joint);
                    component.Joint = default;
                }
                else
                {
                    CreateJointForEntity(ref component, entity, false);
                }
            });

        foreach (BodyId body in m_releasedBodies)
        {
            m_world!.DestroyBody(body);
        }

        m_releasedBodies.Clear();
        foreach (CharacterId character in m_releasedCharacters)
        {
            m_world!.DestroyCharacter(character);
        }

        m_releasedCharacters.Clear();
        ReleaseSharedShapes(false);

        Scene.GetSystem<RigidBodyComponentManager>()?.ForEachEdit(
            (ref RigidBodyComponent component, EntityHandle entity) =>
            {
                bool effective = Scene.IsEffectivelyActive(entity);
                if ((effective == component.SimActive) && component.Body.IsValid
                    && ((BuiltSignature(ref component) != component.BuiltSignature)
                        || Rescaled(ref component, entity)))
                {
                    // Edited while live (an inspector field, a caller, a rescale): built again
                    // from what it is now, keeping its motion.
                    Float3 velocity = m_world!.LinearVelocity(component.Body);

                    // A joint on the old body goes first, which the backend needs, and is made
                    // again on the new body by the next reconcile's joint pass.
                    DropJointsHolding(component.Body);
                    m_world.DestroyBody(component.Body);
                    component.Body = new BodyId();
                    CreateBodyForEntity(ref component, entity);
                    if (component.Body.IsValid
                        && (component.EffectiveMotion == MotionKind.Dynamic))
                    {
                        m_world.SetLinearVelocity(component.Body, velocity);
                    }

                    return;
                }

                if (effective == component.SimActive)
                {
                    // A queued impulse lives only until the assembly right after it was queued. If
                    // the body is STILL not valid here, the build failed or the entity is inactive,
                    // so the queue drops: a caller doing this every frame would otherwise
                    // accumulate an unbounded launch that fires whenever the body finally appears.
                    if (!component.Body.IsValid)
                    {
                        component.PendingImpulse = new Float3(0, 0, 0);
                        component.HasPendingVelocity = false;
                    }

                    return;
                }

                component.SimActive = effective;

                if (!effective)
                {
                    if (component.Body.IsValid)
                    {
                        m_world!.DestroyBody(component.Body);
                        component.Body = new BodyId();
                    }

                    // An impulse queued while active dies with the body, so coming back does not
                    // launch a sum accumulated across the dark window.
                    component.PendingImpulse = new Float3(0, 0, 0);
                    component.HasPendingVelocity = false;
                }
                else if (!component.Body.IsValid)
                {
                    CreateBodyForEntity(ref component, entity);
                }
            });

        Scene.GetSystem<CharacterComponentManager>()?.ForEachEdit(
            (ref CharacterComponent component, EntityHandle entity) =>
            {
                bool effective = Scene.IsEffectivelyActive(entity);
                if (effective == component.SimActive)
                {
                    return;
                }

                component.SimActive = effective;

                if (!effective)
                {
                    if (component.Character.IsValid)
                    {
                        m_world!.DestroyCharacter(component.Character);
                        component.Character = default;
                    }
                }
                else if (!component.Character.IsValid)
                {
                    CreateCharacterForEntity(ref component, entity);
                }
            });
    }

    /// Resolves each drained contact's packed word back to a live entity and pushes the result to
    /// every listener.
    ///
    /// A side that does not resolve, because its body was destroyed or its slot went stale, arrives
    /// unassigned; a contact with NEITHER side live is dropped, having nothing to say.
    private void PostContacts()
    {
        if ((Scene == null) || !Scene.WantsEntityEvents)
        {
            return;
        }

        foreach (ContactEvent contact in m_events)
        {
            EntityHandle unpackedA = PhysicsEntityPacking.UnpackEntity(contact.UserA);
            EntityHandle unpackedB = PhysicsEntityPacking.UnpackEntity(contact.UserB);
            EntityHandle a = Scene.IsValid(unpackedA) ? unpackedA : default;
            EntityHandle b = Scene.IsValid(unpackedB) ? unpackedB : default;
            string name;
            bool trigger = false;
            switch (contact.Kind)
            {
                case ContactKind.Begin:
                    name = PhysicsEntityEvents.ContactBegin;
                    break;

                case ContactKind.End:
                    name = PhysicsEntityEvents.ContactEnd;
                    break;

                case ContactKind.TriggerEnter:
                    name = PhysicsEntityEvents.TriggerEnter;
                    trigger = true;
                    break;

                default:
                    name = PhysicsEntityEvents.TriggerExit;
                    trigger = true;
                    break;
            }

            PostContactSide(a, b, name, contact, trigger);
            PostContactSide(b, a, name, contact, trigger);
        }
    }

    /// One side's event: a side that does not resolve (a destroyed body, a stale slot) gets none and
    /// is the other side's unassigned entity.
    private void PostContactSide(EntityHandle self, EntityHandle other, string name,
        ContactEvent contact, bool trigger)
    {
        if (!self.IsAssigned)
        {
            return;
        }

        Span<EntityEventArg> args =
        [
            EntityEventArg.FromEntity(other),
            EntityEventArg.FromFloat3(contact.Point),
            EntityEventArg.FromFloat3(contact.Normal),
            EntityEventArg.FromFloat(contact.Speed),
        ];
        Scene!.PostEntityEvent(new EntityEvent(self, name, args[..(trigger ? 1 : 4)]));
    }
}
