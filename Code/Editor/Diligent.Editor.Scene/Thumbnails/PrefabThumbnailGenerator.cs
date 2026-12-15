using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// A prefab spawned into a private stage, framed on its meshes once they resolve.
public sealed class PrefabThumbnailGenerator : ISceneThumbnailGenerator
{
    private readonly EditorContext m_context;
    private readonly ShownAssetScans m_scans = new ShownAssetScans();
    private bool m_spawned;

    public PrefabThumbnailGenerator(EditorContext context) => m_context = context;

    public void AssetTypeNames(List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);

        outNames.Add("PrefabDocument");
    }

    public bool NeedsPrivateScene => true;

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A prefab document's components are read by reflection; the editor is not trimmed.")]
    public ThumbnailStageStep Stage(Guid id, Diligent.Scenes.Scene scene,
        ResourceManager resources, ref ThumbnailFraming outFraming)
    {
        ArgumentNullException.ThrowIfNull(scene);

        if (!m_spawned)
        {
            Instance? instance = ThumbnailStaging.SourceInstance(m_context, id);
            if ((instance != null) && m_scans.WaitForUncooked(m_context, instance))
            {
                return ThumbnailStageStep.WaitingForCook;
            }

            IStream? payload = instance?.ReadData("scene");
            if (payload == null)
            {
                return ThumbnailStageStep.Failed;
            }

            EntityHandle root;
            try
            {
                root = PrefabSpawn.Spawn(scene, payload, id, EntityHandle.Invalid, null,
                    ThumbnailStaging.PayloadResolver(m_context));
            }
            finally
            {
                (payload as IDisposable)?.Dispose();
            }

            if (!root.IsAssigned)
            {
                return ThumbnailStageStep.Failed;
            }

            SceneResolve.ResolveSceneResources(scene, resources);
            if (m_scans.WaitForRevealed(m_context, instance!, resources))
            {
                return ThumbnailStageStep.WaitingForCook;
            }

            ThumbnailStaging.AddSun(scene);
            m_spawned = true;
        }

        if (!ThumbnailStaging.MeshRefsSettled(scene) || !ThumbnailStaging.PoseSkinnedMeshes(scene))
        {
            return ThumbnailStageStep.Pending;
        }

        scene.UpdateTransforms();
        ThumbnailStaging.FrameFromBounds(ThumbnailStaging.WorldMeshBounds(scene), ref outFraming);
        return ThumbnailStageStep.Ready;
    }

    /// The scene is per job.
    public void Unstage(Diligent.Scenes.Scene scene) => m_spawned = false;

    /// No builder cooks a prefab document: its envelope and scene stream name its thumbnail.
    public ulong ContentHash(Instance instance) => ThumbnailStaging.DocumentHash(instance);

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The reference scan reads a document by reflection; the editor is not trimmed.")]
    public void Dependencies(Instance instance, List<Guid> outIds) =>
        m_scans.Collect(m_context, instance, outIds);
}
