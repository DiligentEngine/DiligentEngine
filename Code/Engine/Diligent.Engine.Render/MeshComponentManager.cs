using System;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Render;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Diligent.Engine.Render;

/// The pool of drawable meshes.
///
/// It creates and clears each component's material lists through the pool's lifecycle hooks,
/// which is where the pool says a component has arrived or gone.
///
/// It measures its entities for the scene (ISceneEntityBounds): a mesh's bounds through the
/// entity's world matrix, once the mesh is loaded. And it answers rays against its meshes'
/// triangles (ISceneSurfaceQuery; a skinned mesh in its bind pose, the pose its CPU vertices
/// hold).
public class MeshComponentManager : ResourceBindingComponentManager<MeshComponent>,
    ISceneEntityBounds, ISceneSurfaceQuery
{
    public override ISceneEntityBounds AsEntityBounds => this;

    public override ISceneSurfaceQuery AsSurfaceQuery => this;

    public bool RaycastSurface(Scene scene, Float3 origin, Float3 direction, float maxDistance,
        Func<EntityHandle, bool>? accept, out SceneSurfaceHit outHit)
    {
        ArgumentNullException.ThrowIfNull(scene);

        SceneSurfaceHit found = new SceneSurfaceHit();
        bool any = false;
        float reach = maxDistance;
        ForEach((in MeshComponent component, EntityHandle entity) =>
        {
            StaticMesh? mesh = component.Mesh.Get;
            if ((mesh == null) || (mesh.Vertices.Count == 0) || !scene.IsEffectivelyActive(entity))
            {
                return;
            }

            if ((accept != null) && !accept(entity))
            {
                return;
            }

            // The ray in the mesh's space, its direction NOT normalized: distances along it
            // stay world distances along the world ray.
            Float4x4 world = scene.GetWorldMatrix(entity);
            Float4x4 toLocal = Inverse(world);
            Float3 localOrigin = TransformPoint(origin, toLocal);
            Float3 localDirection = TransformDirection(direction, toLocal);
            if (mesh.Bounds.IsValid() && !RayMeetsBox(localOrigin, localDirection, mesh.Bounds, reach))
            {
                return;
            }

            if (!MeshRaycast.Raycast(mesh, localOrigin, localDirection, reach, out MeshRayHit hit))
            {
                return;
            }

            reach = hit.Distance;
            any = true;
            found.Entity = entity;
            found.Distance = hit.Distance;
            found.Position = TransformPoint(hit.Position, world);
            Float3 normal = TransformDirection(hit.Normal, Transpose(toLocal));
            found.Normal = (LengthSquared(normal) > 0.0f) ? Normalized(normal) : Float3.UnitY;

            // The corner nearest the hit, measured in the world (a scaled mesh's nearest
            // corner in its own space need not be the nearest on screen).
            float best = -1.0f;
            for (int corner = 0; corner < 3; corner++)
            {
                Float3 at = TransformPoint(hit.Corner(corner), world);
                float d = LengthSquared(at - found.Position);
                if ((best < 0.0f) || (d < best))
                {
                    best = d;
                    found.Vertex = at;
                }
            }
        });
        outHit = found;
        return any;
    }

    public bool EntityBounds(Scene scene, EntityHandle entity, out AABB outBounds)
    {
        ArgumentNullException.ThrowIfNull(scene);

        outBounds = AABB.Empty();
        ref readonly MeshComponent component = ref Get(entity);
        StaticMesh? mesh = !Unsafe.IsNullRef(in component) ? component.Mesh.Get : null;
        if ((mesh == null) || !mesh.Bounds.IsValid())
        {
            return false;
        }

        outBounds = TransformAABB(mesh.Bounds, scene.GetWorldMatrix(entity));
        return true;
    }

    /// Points the entity's mesh at a resource ID and binds it through the manager the scene
    /// was resolved with, so the swap takes effect live.
    ///
    /// It belongs here, where the components already are, rather than on a script facade.
    /// Before any resolve there is no manager: the id is set and nothing binds, which is what
    /// a bare tool gets.
    public bool SetMesh(EntityHandle entity, Guid id)
    {
        ref MeshComponent component = ref Edit(entity);
        if (Unsafe.IsNullRef(ref component))
        {
            return false;
        }

        component.Mesh.SetId(id);
        component.Mesh.Rebind(Resources);

        return true;
    }

    /// Points one of the entity's material slots at a resource ID and binds it.
    ///
    /// The counterpart to SetMesh. Slot 0 is the whole-mesh slot a single material mesh uses,
    /// so it is the default; the list grows to reach a higher slot, because a mesh may be
    /// bound before its materials are.
    public bool SetMaterial(EntityHandle entity, Guid id, int slot = 0)
    {
        ref MeshComponent component = ref Edit(entity);
        if (Unsafe.IsNullRef(ref component) || (slot < 0) || (component.Materials == null))
        {
            return false;
        }

        while (component.Materials.Count <= slot)
        {
            component.Materials.Add(new Ref<Material>(Guid.Empty));
        }

        // Read, modify, WRITE BACK: the list hands out a copy of the reference, where the Beef
        // indexed it in place.
        Ref<Material> reference = component.Materials[slot];
        reference.SetId(id);
        reference.Rebind(Resources);
        component.Materials[slot] = reference;

        return true;
    }

    /// Sets one of the entity's material properties for it alone: the material in `slot`
    /// draws with `value` for the property `name` (as the material editor shows it: Roughness,
    /// EmissiveColor), every other mesh using that material unchanged. `size` is 4 for a float,
    /// 16 for a Float4. A name the material does not have, or a value wider than the property,
    /// changes nothing when drawn. Runtime only: not saved with the scene. False for an entity
    /// without a mesh or a negative slot.
    public bool SetMaterialProperty(EntityHandle entity, int slot, string name, Float4 value,
        uint size)
    {
        ref MeshComponent component = ref Edit(entity);
        if (Unsafe.IsNullRef(ref component) || (slot < 0))
        {
            return false;
        }

        component.SetMaterialProperty((uint)slot, name, value, size);
        return true;
    }

    /// SetMaterialProperty for a float property (Roughness, an effect's Wind.Strength).
    public bool SetMaterialFloat(EntityHandle entity, int slot, string name, float value) =>
        SetMaterialProperty(entity, slot, name, new Float4(value, 0.0f, 0.0f, 0.0f), sizeof(float));

    /// SetMaterialProperty for a colour or a vector: a colour as authored, sRGB rgba, and an HDR
    /// colour (EmissiveColor) sRGB rgb with its intensity in w.
    public bool SetMaterialFloat4(EntityHandle entity, int slot, string name, Float4 value) =>
        SetMaterialProperty(entity, slot, name, value, 16);

    /// The material the entity's mesh draws `slot` with, or null (no mesh, no such slot, not
    /// loaded yet).
    public Material? MaterialIn(EntityHandle entity, int slot)
    {
        ref MeshComponent component = ref Find(entity);
        if (Unsafe.IsNullRef(ref component) || (component.Materials == null) || (slot < 0)
            || (slot >= component.Materials.Count))
        {
            return null;
        }

        return component.Materials[slot].Get;
    }

    /// Puts a property set by SetMaterialProperty back to the material's own value; false if
    /// it was not set.
    public bool ClearMaterialProperty(EntityHandle entity, int slot, string name)
    {
        ref MeshComponent component = ref Edit(entity);
        return !Unsafe.IsNullRef(ref component) && (slot >= 0)
            && component.ClearMaterialProperty((uint)slot, name);
    }

    protected override void OnComponentCreated(ref MeshComponent component, EntityHandle entity)
    {
        component.Materials = [];
        component.MaterialCache = [];
        component.MaterialOverrides = [];
        component.OverrideView = null;
        component.OverrideViewVersion = 0;
    }

    /// The Beef deleted the lists and each override's name here, since nothing else would. A C#
    /// list and the strings in it go when nothing names them, so the hook drops the references.
    protected override void OnComponentDestroyed(ref MeshComponent component, EntityHandle entity)
    {
        component.Materials = null;
        component.MaterialCache = null;
        component.MaterialOverrides = null;
        component.OverrideView = null;
    }

    /// Whether the ray (any direction length) meets `bounds` before `reach`, in its units.
    private static bool RayMeetsBox(Float3 origin, Float3 direction, AABB bounds, float reach)
    {
        float enter = 0.0f;
        float leave = reach;
        Span<float> o = [origin.X, origin.Y, origin.Z];
        Span<float> d = [direction.X, direction.Y, direction.Z];
        Span<float> lo = [bounds.Min.X, bounds.Min.Y, bounds.Min.Z];
        Span<float> hi = [bounds.Max.X, bounds.Max.Y, bounds.Max.Z];
        for (int axis = 0; axis < 3; axis++)
        {
            if (Abs(d[axis]) < 1e-12f)
            {
                if ((o[axis] < lo[axis]) || (o[axis] > hi[axis]))
                {
                    // Parallel to the slab and outside it.
                    return false;
                }

                continue;
            }

            float t0 = (lo[axis] - o[axis]) / d[axis];
            float t1 = (hi[axis] - o[axis]) / d[axis];
            if (t0 > t1)
            {
                (t0, t1) = (t1, t0);
            }

            enter = Max(enter, t0);
            leave = Min(leave, t1);
            if (enter > leave)
            {
                return false;
            }
        }

        return true;
    }
}
