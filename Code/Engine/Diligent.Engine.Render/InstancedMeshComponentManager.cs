using System;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Scenes;

namespace Diligent.Engine.Render;

/// The pool of instanced sets.
///
/// It creates and clears every list a component points at, for the same reason the mesh pool
/// does: the pool's lifecycle hooks are where a component arriving and going is known.
///
/// It measures its entities for the scene (ISceneEntityBounds): the set's merged world sphere,
/// which extraction keeps current, as a box.
public class InstancedMeshComponentManager
    : ResourceBindingComponentManager<InstancedMeshComponent>, ISceneEntityBounds
{
    public override ISceneEntityBounds AsEntityBounds => this;

    public bool EntityBounds(Scene scene, EntityHandle entity, out AABB outBounds)
    {
        outBounds = AABB.Empty();
        ref readonly InstancedMeshComponent set = ref Get(entity);

        // Empty, or not measured by extraction yet.
        if (Unsafe.IsNullRef(in set) || (set.Count == 0) || (set.CachedRadius <= 0.0f))
        {
            return false;
        }

        float r = set.CachedRadius;
        outBounds = AABB.FromCenterExtents(set.CachedCenter, new Float3(r, r, r));
        return true;
    }

    protected override void OnComponentCreated(ref InstancedMeshComponent component,
        EntityHandle entity)
    {
        component.Materials = [];
        component.MaterialCache = [];
        component.Instances = [];
        component.Tints = [];
        component.PoseIndices = [];
        component.InstanceClips = [];
        component.MemberWorld = [];
        component.MemberClips = [];
        component.MemberTints = [];
        component.DrawTransforms = [];
        component.DrawClips = [];
        component.DrawTints = [];
        component.WorldTransforms = [];
        component.LinearTints = [];


        // ONE identity instance, so a component just added in an editor draws its mesh at the
        // entity's transform straight away. An authored set replaces it.
        component.Instances.Add(Float4x4.Identity());
    }

    /// The Beef deleted each list here, since nothing else would; a C# list goes when nothing
    /// names it, so the hook drops the references.
    protected override void OnComponentDestroyed(ref InstancedMeshComponent component,
        EntityHandle entity)
    {
        component.Materials = null;
        component.MaterialCache = null;
        component.Instances = null;
        component.Tints = null;
        component.PoseIndices = null;
        component.InstanceClips = null;
        component.MemberWorld = null;
        component.MemberClips = null;
        component.MemberTints = null;
        component.DrawTransforms = null;
        component.DrawClips = null;
        component.DrawTints = null;
        component.WorldTransforms = null;
        component.LinearTints = null;
    }
}
