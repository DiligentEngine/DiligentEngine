using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Engine.Animation;
using Diligent.Engine.Render;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using static Diligent.Core.Hashing;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// What the scene thumbnail generators share: reaching the project's source assets, waiting on
/// mesh references, posing skinned meshes, and framing what was staged.
public static class ThumbnailStaging
{
    /// What a scene's or a prefab's thumbnail shows, as a hash: its envelope and its "scene"
    /// stream. No builder cooks these documents, so the cook keeps no recipe for them.
    public static ulong DocumentHash(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        ulong hash = HashBytes(ReadOnlySpan<byte>.Empty);
        byte[] chunk = new byte[16 * 1024];

        void Fold(IStream? stream)
        {
            if (stream == null)
            {
                // Absent differs from empty.
                hash = HashBytes("-"u8, hash);
                return;
            }

            while (true)
            {
                int read = stream.Read(chunk);
                if (read <= 0)
                {
                    break;
                }

                hash = HashBytes(new ReadOnlySpan<byte>(chunk, 0, read), hash);
            }
        }

        IStream? envelope = instance.OpenEnvelope();
        Fold(envelope);
        (envelope as IDisposable)?.Dispose();

        IStream? body = instance.ReadData("scene");
        Fold(body);
        (body as IDisposable)?.Dispose();

        // Nought means unknown to the service.
        return (hash != 0) ? hash : 1;
    }

    /// Pending while a bind is still loading; failed once the handle says so, or when there is no
    /// handle at all.
    public static ThumbnailStageStep StepForPending<T>(Proxy<T> proxy)
        where T : class
    {
        ResourceHandle? handle = proxy.Handle;
        return ((handle == null) || (handle.State == ResourceState.Failed))
            ? ThumbnailStageStep.Failed
            : ThumbnailStageStep.Pending;
    }

    public static Instance? SourceInstance(EditorContext? context, Guid id) =>
        context?.Project?.SourceDb.GetInstance(id);

    /// A resolver over the project's source database.
    public static ScenePrefabs.PayloadResolver PayloadResolver(EditorContext? context) =>
        prefabId => SourceInstance(context, prefabId)?.ReadData("scene");

    /// Whether every mesh reference has either resolved or failed, which is when the stage can be
    /// framed.
    public static bool MeshRefsSettled(Diligent.Scenes.Scene stage)
    {
        ArgumentNullException.ThrowIfNull(stage);

        MeshComponentManager? meshes = stage.GetSystem<MeshComponentManager>();
        if (meshes == null)
        {
            return true;
        }

        bool settled = true;
        meshes.ForEach((ref MeshComponent c, EntityHandle owner) =>
        {
            if ((c.Mesh.Id == Guid.Empty) || (c.Mesh.Get != null))
            {
                return;
            }

            if (c.Mesh.IsBound && (c.Mesh.State != ResourceState.Failed))
            {
                settled = false;
            }
        });

        return settled;
    }

    /// Whether the reference has loaded or failed, as MeshRefsSettled asks of a mesh.
    private static bool RefSettled<T>(Ref<T> reference)
        where T : class
    {
        if ((reference.Id == Guid.Empty) || (reference.Get != null))
        {
            return true;
        }

        return !reference.IsBound || (reference.State == ResourceState.Failed);
    }

    /// A skinned mesh draws in its rig's rest pose only once an animator feeds it a palette, and
    /// the stage never ticks the scene: once the animators' skeletons have loaded, one tick with
    /// the simulation off feeds it (time stands still, so no clip plays). False while a skeleton is
    /// still loading.
    public static bool PoseSkinnedMeshes(Diligent.Scenes.Scene stage)
    {
        ArgumentNullException.ThrowIfNull(stage);

        bool any = false;
        bool settled = true;

        SkeletalAnimationComponentManager? clips =
            stage.GetSystem<SkeletalAnimationComponentManager>();
        clips?.ForEach((ref SkeletalAnimationComponent c, EntityHandle owner) =>
        {
            any = true;
            settled = settled && RefSettled(c.Skeleton);
        });

        AnimationGraphComponentManager? graphs = stage.GetSystem<AnimationGraphComponentManager>();
        graphs?.ForEach((ref AnimationGraphComponent c, EntityHandle owner) =>
        {
            any = true;
            settled = settled && RefSettled(c.Skeleton) && RefSettled(c.Graph);
        });

        if (!settled)
        {
            return false;
        }

        if (any)
        {
            stage.SetSimulationEnabled(false);
            stage.Update(0.0f);
        }

        return true;
    }

    /// The world bounds of every resolved mesh on the stage.
    public static AABB WorldMeshBounds(Diligent.Scenes.Scene stage)
    {
        ArgumentNullException.ThrowIfNull(stage);

        AABB bounds = AABB.Empty();
        MeshComponentManager? meshes = stage.GetSystem<MeshComponentManager>();
        if (meshes == null)
        {
            return bounds;
        }

        meshes.ForEach((ref MeshComponent c, EntityHandle entity) =>
        {
            Geometry.StaticMesh? mesh = c.Mesh.Get;
            if ((mesh == null) || !mesh.Bounds.IsValid())
            {
                return;
            }

            Float4x4 world = stage.GetWorldMatrix(entity);
            Float3 mn = mesh.Bounds.Min;
            Float3 mx = mesh.Bounds.Max;
            for (uint i = 0; i < 8; i++)
            {
                Float3 corner = new Float3(((i & 1) != 0) ? mx.X : mn.X,
                    ((i & 2) != 0) ? mx.Y : mn.Y, ((i & 4) != 0) ? mx.Z : mn.Z);
                bounds.Expand(TransformPoint(corner, world));
            }
        });

        return bounds;
    }

    public static void FrameFromBounds(AABB bounds, ref ThumbnailFraming outFraming)
    {
        if (bounds.IsValid())
        {
            outFraming.Center = bounds.Center();
            outFraming.Radius = System.Math.Max(Length(bounds.Extents()), 0.05f);
        }
    }

    /// A key light for a stage that spawned its own content.
    public static void AddSun(Diligent.Scenes.Scene stage)
    {
        ArgumentNullException.ThrowIfNull(stage);

        LightComponentManager? lights = stage.GetSystem<LightComponentManager>();
        if (lights == null)
        {
            return;
        }

        EntityHandle sun = stage.CreateEntity("ThumbSun");
        Transform t = new Transform
        {
            Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), 0.35f)
                * Quaternion.FromAxisAngle(new Float3(1, 0, 0), -1.05f),
        };

        stage.SetLocalTransform(sun, t);
        lights.Add(sun).CastsShadows = false;
    }

    /// Drops the display entity's direct mesh so the shared stage holds nothing of the job.
    public static void ClearDisplayMesh(Diligent.Scenes.Scene stage, EntityHandle display)
    {
        ArgumentNullException.ThrowIfNull(stage);

        MeshComponentManager? meshes = stage.GetSystem<MeshComponentManager>();
        if (meshes == null)
        {
            return;
        }

        ref MeshComponent component = ref meshes.Edit(display);
        if (!Unsafe.IsNullRef(ref component))
        {
            component.Mesh.SetId(Guid.Empty);
            component.Mesh.SetDirect(null);
        }
    }
}

/// The display entity and key light a single object thumbnail is staged with, made once on the
/// shared stage and switched off between jobs.
public sealed class ThumbnailStageEntities
{
    public EntityHandle Display = EntityHandle.Invalid;
    public EntityHandle Sun = EntityHandle.Invalid;

    /// The display entity's mesh component, creating both entities on first use; a NULL REF (as the
    /// Beef answered a null pointer) when the stage lacks the managers.
    public ref MeshComponent Ensure(Diligent.Scenes.Scene stage, string name)
    {
        ArgumentNullException.ThrowIfNull(stage);

        MeshComponentManager? meshes = stage.GetSystem<MeshComponentManager>();
        LightComponentManager? lights = stage.GetSystem<LightComponentManager>();
        if ((meshes == null) || (lights == null))
        {
            return ref Unsafe.NullRef<MeshComponent>();
        }

        if (!Display.IsAssigned || !stage.IsValid(Display))
        {
            Display = stage.CreateEntity(name);
            _ = meshes.Add(Display);
            Sun = stage.CreateEntity("ThumbSun");

            Transform t = new Transform
            {
                Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), 0.35f)
                    * Quaternion.FromAxisAngle(new Float3(1, 0, 0), -1.05f),
            };

            stage.SetLocalTransform(Sun, t);

            // A lone preview object has nothing to shadow.
            lights.Add(Sun).CastsShadows = false;
        }

        stage.SetActive(Display, true);
        stage.SetActive(Sun, true);
        return ref meshes.Edit(Display);
    }

    public void Deactivate(Diligent.Scenes.Scene stage)
    {
        ArgumentNullException.ThrowIfNull(stage);

        if (Display.IsAssigned && stage.IsValid(Display))
        {
            stage.SetActive(Display, false);
        }

        if (Sun.IsAssigned && stage.IsValid(Sun))
        {
            stage.SetActive(Sun, false);
        }
    }
}

/// The assets a scene's or a prefab's thumbnail shows, as the export's reference scan finds them
/// (the document loaded into a scratch scene, its prefabs spawned, nothing bound or built),
/// remembered per document version, since a scan loads the whole document. One per generator.
public sealed class ShownAssetScans
{
    private sealed class Scan
    {
        /// The document's hash when it was scanned.
        public ulong Document;

        public List<Guid> Assets = [];
    }

    private readonly Dictionary<Guid, Scan> m_scans = [];

    /// Appends what `instance` shows to `outIds`, scanning it again only when it changed. With no
    /// project or no scanner wired, it shows nothing.
    [RequiresUnreferencedCode("The reference scan reads a document's components by reflection.")]
    public void Collect(EditorContext? context, Instance instance, List<Guid> outIds)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(outIds);

        ulong document = ThumbnailStaging.DocumentHash(instance);
        if (!m_scans.TryGetValue(instance.Id, out Scan? known) || (known.Document != document))
        {
            if (known == null)
            {
                known = new Scan();
                m_scans[instance.Id] = known;
            }

            known.Document = document;
            known.Assets.Clear();
            if ((context?.Project != null) && (context.SceneRefScanner != null))
            {
                // Their contents are spawned into the scan already.
                List<Guid> prefabs = [];
                _ = context.SceneRefScanner(instance, context.Project.SourceDb, known.Assets,
                    prefabs);
            }
        }

        outIds.AddRange(known.Assets);
    }

    /// Whether the thumbnail waits for the cook: those of what it shows the cook has not made yet
    /// (none while a cook runs, which settles them) are asked for, since a thumbnail drawn now
    /// would miss them and stay so; it is drawn when the cook finishes.
    [RequiresUnreferencedCode("The reference scan reads a document's components by reflection.")]
    public bool WaitForUncooked(EditorContext? context, Instance instance)
    {
        if (context == null)
        {
            return false;
        }

        List<Guid> shown = [];
        Collect(context, instance, shown);

        List<Guid> waiting = [];
        foreach (Guid id in shown)
        {
            if (context.WaitsForCook(id))
            {
                waiting.Add(id);
            }
        }

        if (waiting.Count == 0)
        {
            return false;
        }

        context.RequestCookFor(waiting);
        return true;
    }
}
