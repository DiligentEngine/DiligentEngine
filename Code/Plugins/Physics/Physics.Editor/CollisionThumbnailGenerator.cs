using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Physics.Resource;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Diligent.Editor.Physics;

/// A collision shape's thumbnail: its cooked outline as a lit mesh, centred and framed.
public sealed class CollisionThumbnailGenerator : ISceneThumbnailGenerator
{
    /// The display entity and its light, in the stage, BY THEIR IDS: a code reload restores the
    /// stage by rebuilding its entities, which keeps their ids and not their handles.
    private Guid m_displayId;
    private Guid m_sunId;
    private Proxy<CollisionShape> m_proxy;
    private StaticMesh? m_mesh;
    private Material? m_material;

    public bool NeedsPrivateScene => false;

    public void AssetTypeNames(List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);
        outNames.Add("CollisionShapeAsset");
    }

    public ThumbnailStageStep Stage(Guid id, Diligent.Scenes.Scene scene, ResourceManager resources,
        ref ThumbnailFraming outFraming)
    {
        ArgumentNullException.ThrowIfNull(scene);

        if (!Ensure(scene, out MeshComponentManager? meshes))
        {
            return ThumbnailStageStep.Failed;
        }

        if (resources == null)
        {
            return ThumbnailStageStep.Failed;
        }

        m_proxy = resources.Bind<CollisionShape>(id);
        CollisionShape? shape = m_proxy.Get;
        if (shape == null)
        {
            ResourceHandle? handle = m_proxy.Handle;
            if ((handle == null) || (handle.State == ResourceState.Failed) || (handle.State == ResourceState.Unbuilt))
            {
                return ThumbnailStageStep.Failed;
            }

            return ThumbnailStageStep.Pending;
        }

        m_mesh ??= new StaticMesh();
        if (!CollisionOutlineMesh.Build(shape, m_mesh))
        {
            // Cooked without display triangles.
            return ThumbnailStageStep.Failed;
        }

        EntityHandle display = scene.FindEntity(m_displayId);
        ref MeshComponent component = ref meshes!.Edit(display);
        component.Mesh.SetId(Guid.Empty);
        component.Mesh.SetDirect(m_mesh);
        m_material ??= MaterialPresets.CreatePbr("ThumbCollisionDefault");
        component.SetMaterial(m_material);

        Transform t = new Transform
        {
            Position = Float3.Zero - m_mesh.Bounds.Center(),
        };

        scene.SetLocalTransform(display, t);
        outFraming.Radius = System.Math.Max(Length(m_mesh.Bounds.Extents()), 0.05f);
        return ThumbnailStageStep.Ready;
    }

    public void Unstage(Diligent.Scenes.Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        EntityHandle display = scene.FindEntity(m_displayId);
        EntityHandle sun = scene.FindEntity(m_sunId);
        MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();
        if ((meshes != null) && meshes.Has(display))
        {
            ref MeshComponent component = ref meshes.Edit(display);
            component.Mesh.SetId(Guid.Empty);
            component.Mesh.SetDirect(null);
            component.Materials?.Clear();
            component.MaterialCache = null;
        }

        m_proxy = default;
        if (scene.IsValid(display))
        {
            scene.SetActive(display, false);
        }

        if (scene.IsValid(sun))
        {
            scene.SetActive(sun, false);
        }
    }

    /// The display entity and its mesh component, creating it and a key light on first use; false
    /// when the stage lacks the managers.
    private bool Ensure(Diligent.Scenes.Scene scene, out MeshComponentManager? outMeshes)
    {
        outMeshes = scene.GetSystem<MeshComponentManager>();
        LightComponentManager? lights = scene.GetSystem<LightComponentManager>();
        if ((outMeshes == null) || (lights == null))
        {
            return false;
        }

        EntityHandle display = scene.FindEntity(m_displayId);
        EntityHandle sun = scene.FindEntity(m_sunId);
        if (!scene.IsValid(display) || !scene.IsValid(sun))
        {
            display = scene.CreateEntity("ThumbCollision");
            m_displayId = scene.GetEntityId(display);
            _ = outMeshes.Add(display);
            sun = scene.CreateEntity("ThumbCollisionSun");
            m_sunId = scene.GetEntityId(sun);

            Transform t = new Transform
            {
                Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), 0.35f)
                    * Quaternion.FromAxisAngle(new Float3(1, 0, 0), -1.05f),
            };

            scene.SetLocalTransform(sun, t);
            ref LightComponent light = ref lights.Add(sun);
            light.CastsShadows = false;
        }

        scene.SetActive(display, true);
        scene.SetActive(sun, true);
        return true;
    }
}
