using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Editor.Camera;
using Diligent.Editor.Core;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Resource;
using Diligent.Scenes.Resource;
using static Diligent.Core.Hashing;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// A material on a unit sphere.
public sealed class MaterialThumbnailGenerator : ISceneThumbnailGenerator
{
    private readonly ThumbnailStageEntities m_entities = new ThumbnailStageEntities();
    private Proxy<Material> m_proxy;

    /// What the stage draws, held while it is staged: the stage reads the product directly, so no
    /// reference names it.
    private ResourceHold? m_hold;
    private StaticMesh? m_sphere;

    public void AssetTypeNames(List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);

        outNames.Add("MaterialAsset");
    }

    public bool NeedsPrivateScene => false;

    public ThumbnailStageStep Stage(Guid id, Diligent.Scenes.Scene scene,
        ResourceManager resources, ref ThumbnailFraming outFraming)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(resources);

        ref MeshComponent component = ref m_entities.Ensure(scene, "ThumbSphere");
        if (Unsafe.IsNullRef(ref component))
        {
            return ThumbnailStageStep.Failed;
        }

        m_sphere ??= Primitives.Sphere(1.0f, 48, 24);
        m_proxy = resources.Bind<Material>(id);
        Material? material = m_proxy.Get;
        if (material == null)
        {
            return ThumbnailStaging.StepForPending(m_proxy);
        }

        if ((m_hold == null) || !ReferenceEquals(m_hold.Handle, m_proxy.Handle))
        {
            ResourceHold.Replace(ref m_hold, m_proxy.Handle);
        }

        component.Mesh.SetId(Guid.Empty);
        component.Mesh.SetDirect(m_sphere);
        component.SetMaterial(material);
        scene.SetLocalTransform(m_entities.Display, new Transform());
        outFraming.Radius = 1.0f;
        return ThumbnailStageStep.Ready;
    }

    public void Unstage(Diligent.Scenes.Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();
        if (meshes != null)
        {
            ref MeshComponent component = ref meshes.Edit(m_entities.Display);
            if (!Unsafe.IsNullRef(ref component))
            {
                component.Mesh.SetId(Guid.Empty);
                component.Mesh.SetDirect(null);
                component.Materials?.Clear();
                component.MaterialCache = null;
            }
        }

        m_proxy = default;
        ResourceHold.Drop(ref m_hold);
        m_entities.Deactivate(scene);
    }
}
