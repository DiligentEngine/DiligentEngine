using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Camera;
using Diligent.Editor.Core;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Resource;
using Diligent.Scenes;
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

public static class SceneThumbnailGenerators
{
    /// Registers the generators for every asset the scene editor can scene. The service owns them;
    /// `context` is read by the ones that reach the project's source assets.
    public static void Register(ThumbnailService service, EditorContext context)
    {
        ArgumentNullException.ThrowIfNull(service);

        service.RegisterSceneGenerator(new MeshThumbnailGenerator());
        service.RegisterSceneGenerator(new MaterialThumbnailGenerator());
        service.RegisterSceneGenerator(new PrefabThumbnailGenerator(context));
        service.RegisterSceneGenerator(new SceneThumbnailGenerator(context));
        service.RegisterSceneGenerator(new SkeletonThumbnailGenerator());
        service.RegisterSceneGenerator(new ModelManifestThumbnailGenerator(context));
    }
}
