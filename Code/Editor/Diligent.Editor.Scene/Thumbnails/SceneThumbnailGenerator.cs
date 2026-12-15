using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.Camera;
using Diligent.Editor.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Resource;
using Diligent.Scenes.Resource;
using static Diligent.Core.Hashing;

namespace Diligent.Editor.Scene;

/// A scene loaded into a private stage, viewed as its page last showed it (the editor camera the
/// page saved when it closed), else in perspective from above, far enough back to hold its bounds.
/// A scene's own camera is often placed by a script at play time, so in the editor it can look at
/// nothing.
public sealed class SceneThumbnailGenerator : ISceneThumbnailGenerator
{
    private readonly EditorContext m_context;
    private readonly ShownAssetScans m_scans = new ShownAssetScans();
    private bool m_loaded;

    public SceneThumbnailGenerator(EditorContext context) => m_context = context;

    public void AssetTypeNames(List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);

        outNames.Add("SceneDocument");
    }

    public bool NeedsPrivateScene => true;

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A scene document's components are read by reflection; the editor is not trimmed.")]
    public ThumbnailStageStep Stage(Guid id, Diligent.Scenes.Scene scene,
        ResourceManager resources, ref ThumbnailFraming outFraming)
    {
        ArgumentNullException.ThrowIfNull(scene);

        if (!m_loaded)
        {
            Instance? instance = ThumbnailStaging.SourceInstance(m_context, id);
            if ((instance != null) && m_scans.WaitForUncooked(m_context, instance))
            {
                return ThumbnailStageStep.WaitingForCook;
            }

            if ((instance == null) || !SceneStorage.LoadScene(instance, scene).IsOk)
            {
                return ThumbnailStageStep.Failed;
            }

            ScenePrefabs.ResolveScenePrefabs(scene,
                ThumbnailStaging.PayloadResolver(m_context));
            SceneResolve.ResolveSceneResources(scene, resources);
            if (m_scans.WaitForRevealed(m_context, instance, resources))
            {
                return ThumbnailStageStep.WaitingForCook;
            }

            m_loaded = true;
        }

        if (!ThumbnailStaging.MeshRefsSettled(scene))
        {
            return ThumbnailStageStep.Pending;
        }

        scene.UpdateTransforms();

        AABB bounds = AABB.Empty();
        if (SceneLoading.SceneWorldBounds(scene, out AABB measured))
        {
            bounds = measured;
        }

        ThumbnailStaging.FrameFromBounds(bounds, ref outFraming);

        EditorCamera camera = new EditorCamera();
        if (!SceneViewState.RestoreCamera(SavedView(id), camera))
        {
            // Never viewed: the whole scene, as its page first shows it.
            _ = SceneViewState.FrameWhole(bounds, camera);
        }

        outFraming.HasView = true;
        outFraming.Eye = camera.DrawEye;
        outFraming.View = Float4x4.LookAtRH(outFraming.Eye, outFraming.Eye + camera.Forward,
            camera.Up);

        // The thumbnail is square.
        outFraming.Projection = camera.Projection(1.0f);
        outFraming.FarZ = camera.DrawFar;
        return ThumbnailStageStep.Ready;
    }

    /// The scene is per job.
    public void Unstage(Diligent.Scenes.Scene scene) => m_loaded = false;

    /// No builder cooks a scene document: its envelope and scene stream name its thumbnail, with
    /// the view it is shown from, so a new view is a new thumbnail.
    public ulong ContentHash(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        ulong hash = ThumbnailStaging.DocumentHash(instance);
        SceneViewPref? view = SavedView(instance.Id);
        if ((view != null) && view.HasCamera)
        {
            SceneViewCamera camera = view.Camera;
            float[] numbers =
            [
                camera.Position.X, camera.Position.Y, camera.Position.Z, camera.Yaw, camera.Pitch,
                camera.FocusDistance, camera.Orthographic ? 1.0f : 0.0f,
            ];

            hash = HashBytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(
                new ReadOnlySpan<float>(numbers)), hash);
        }

        return (hash != 0) ? hash : 1;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The reference scan reads a document by reflection; the editor is not trimmed.")]
    public void Dependencies(Instance instance, List<Guid> outIds) =>
        m_scans.Collect(m_context, instance, outIds);

    /// The view the scene's page saved when it last closed, BORROWED; null when none was.
    private SceneViewPref? SavedView(Guid id) =>
        SceneViewPrefs.Find(m_context.ProjectEditorSettings, id);
}
