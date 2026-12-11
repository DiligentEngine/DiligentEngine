using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;

using System.Diagnostics.CodeAnalysis;

namespace Diligent.Engine.Composition;

/// What an export needs from the full scene composition, for every host that exports: the scene
/// streams transcoded to the binary wire, and a scene's direct references. Both load over EVERY
/// manager, since a hand kept set silently drops the records it does not cover.
public static class SceneExportSupport
{
    public const string SceneStream = "scene";

    /// Whether a content instance is a scene or a prefab document.
    public static bool IsSceneLike(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        string name = instance.TypeName;
        return name.EndsWith(".SceneDocument", StringComparison.Ordinal)
            || name.EndsWith(".PrefabDocument", StringComparison.Ordinal);
    }

    /// Every scene's and prefab's TEXT source under `group` transcoded to the binary wire, by
    /// guid; a prefab without its settings, a scene with.
    public static void CollectSceneStreams(Group group, Dictionary<Guid, List<byte>> outStreams)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(outStreams);

        foreach (Instance instance in group.Instances)
        {
            if (!IsSceneLike(instance))
            {
                continue;
            }

            IStream? stream = instance.ReadData(SceneStream);
            if (stream == null)
            {
                continue;
            }

            try
            {
                using Scene scratch = new Scene("__export_transcode");
                EngineSceneComposition.AddAllSceneManagers(scratch);
                List<byte> bytes = [];
                if (SceneTranscode.ToBinary(stream, scratch, bytes,
                    instance.TypeName.EndsWith(".SceneDocument", StringComparison.Ordinal)).IsOk)
                {
                    outStreams[instance.Id] = bytes;
                }
            }
            finally
            {
                (stream as IDisposable)?.Dispose();
            }
        }

        foreach (Group child in group.Groups)
        {
            CollectSceneStreams(child, outStreams);
        }
    }

    /// A scene's or prefab's DIRECT references: the component resource Refs, through a factory less
    /// ResourceManager whose every bind lands unresolved, and the ids its systems name without
    /// binding, into `outResources`; the parked prefab instance ids into `outPrefabs`. False when
    /// the stored stream does not load.
    ///
    /// The placed prefab instances are spawned from `db` before the scan, with the scene's
    /// overrides applied, so what an instance's override names (a mesh swapped, a property set on
    /// one placement) is a reference of the scene's. What the prefab itself names comes along too,
    /// which its own scan also finds. A prefab missing from `db` is skipped with the warning a
    /// scene load gives.
    [RequiresUnreferencedCode(
        "Respawns prefab instances and walks every manager's components by reflection; see open question 6.")]
    public static bool ScanSceneReferences(Instance instance, ContentDatabase db,
        List<Guid> outResources, List<Guid> outPrefabs)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(outResources);
        ArgumentNullException.ThrowIfNull(outPrefabs);

        using Scene scratch = new Scene("__export_scan");
        EngineSceneComposition.AddAllSceneManagers(scratch);
        if (SceneStorage.LoadScene(instance, scratch).IsError)
        {
            return false;
        }

        // The placed ids first: the spawn below takes the parked records.
        scratch.ForEachPendingPrefabInstance(pending => outPrefabs.Add(pending.PrefabId));
        if (scratch.PendingPrefabInstanceCount > 0)
        {
            // A nested prefab resolves through the same reader, one level at a time.
            ScenePrefabs.ResolveScenePrefabs(scratch,
                prefabId => db.GetInstance(prefabId)?.ReadData(SceneStream));
        }

        using ResourceManager collector = new ResourceManager(db)
        {
            // Unresolved is the answer here: each bind would otherwise log a missing factory.
            ReportsMissingFactories = false,
        };
        SceneResolve.ResolveSceneResources(scratch, collector);
        collector.CollectUnresolved(outResources);
        List<Guid> unbound = [];
        foreach (SceneSystem system in scratch.Systems)
        {
            system.CollectUnboundReferences(unbound);
        }

        foreach (Guid id in unbound)
        {
            if (!outResources.Contains(id))
            {
                outResources.Add(id);
            }
        }

        return true;
    }
}
