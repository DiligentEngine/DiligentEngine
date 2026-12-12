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

/// A mesh asset, centred, in a default PBR material.
public sealed class MeshThumbnailGenerator : ISceneThumbnailGenerator
{
    private readonly ThumbnailStageEntities m_entities = new ThumbnailStageEntities();
    private Proxy<StaticMesh> m_proxy;

    /// What the stage draws, held while it is staged: the stage reads the product directly, so no
    /// reference names it.
    private ResourceHold? m_hold;
    private Material? m_material;

    public void AssetTypeNames(List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);

        outNames.Add("StaticMeshAsset");
        outNames.Add("SkinnedMeshAsset");
    }

    public bool NeedsPrivateScene => false;

    public ThumbnailStageStep Stage(Guid id, Diligent.Scenes.Scene scene,
        ResourceManager resources, ref ThumbnailFraming outFraming)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(resources);

        ref MeshComponent component = ref m_entities.Ensure(scene, "ThumbMesh");
        if (Unsafe.IsNullRef(ref component))
        {
            return ThumbnailStageStep.Failed;
        }

        m_proxy = resources.Bind<StaticMesh>(id);
        StaticMesh? mesh = m_proxy.Get;
        if (mesh == null)
        {
            return ThumbnailStaging.StepForPending(m_proxy);
        }

        if ((m_hold == null) || !ReferenceEquals(m_hold.Handle, m_proxy.Handle))
        {
            ResourceHold.Replace(ref m_hold, m_proxy.Handle);
        }

        component.Mesh.SetId(Guid.Empty);

        // The cooked product, directly.
        component.Mesh.SetDirect(mesh);
        m_material ??= MaterialPresets.CreatePbr("ThumbMeshDefault");
        component.SetMaterial(m_material);

        Transform t = new Transform
        {
            Position = Float3.Zero - mesh.Bounds.Center(),
        };

        scene.SetLocalTransform(m_entities.Display, t);
        outFraming.Radius = System.Math.Max(Length(mesh.Bounds.Extents()), 0.05f);
        return ThumbnailStageStep.Ready;
    }

    public void Unstage(Diligent.Scenes.Scene scene)
    {
        ThumbnailStaging.ClearDisplayMesh(scene, m_entities.Display);
        m_proxy = default;
        ResourceHold.Drop(ref m_hold);
        m_entities.Deactivate(scene);
    }
}
