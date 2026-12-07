using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Resource;

namespace Diligent.Scenes.Resource;

/// A whole scene in memory, to be put back later.
///
/// What entering play in an editor is built on: snapshot, run, restore. Serialized EXPANDED,
/// so an instance's members are written flat and its state verbatim, and restoring needs no
/// prefab payload to resolve. A snapshot has to be self contained: the thing it protects
/// against is the project changing underneath while the game runs.
///
/// Restoring deserializes back INTO THE SAME scene object, so a page, an edit context or a
/// selection that borrowed it stays valid. Entity guids come back as they were, so a
/// selection by id survives too.
///
/// A record kept unresolved from a text scene (its plugin was not loaded) cannot be written
/// into the binary snapshot, since re-encoding it needs its type. The snapshot holds copies of
/// those records beside its blob instead, and Restore gives them back, resolving each whose
/// plugin has arrived since (a plugin reload between the two).
public sealed class SceneSnapshot
{
    private readonly List<byte> m_blob = [];

    /// The records kept unresolved from a text scene, copies the snapshot owns.
    private readonly List<UnresolvedComponent> m_textComponents = [];
    private readonly List<UnresolvedSettings> m_textSettings = [];

    private SceneSnapshot()
    {
    }

    /// Captures <paramref name="scene"/>. Null when the scene could not be serialized, which
    /// leaves the caller to decide rather than handing back a snapshot that would restore a ruin.
    public static SceneSnapshot? Capture(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        // The text-captured records stand aside for the write, so it drops none, and go back.
        List<UnresolvedComponent> components = [];
        List<UnresolvedSettings> settings = [];
        scene.TakeUnresolvedRecords(components, settings);
        foreach (UnresolvedComponent record in components)
        {
            if (!record.Text)
            {
                scene.AddUnresolvedComponent(record);
            }
        }

        foreach (UnresolvedSettings record in settings)
        {
            if (!record.Text)
            {
                scene.AddUnresolvedSettings(record);
            }
        }

        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        BinarySerializer ar = new BinarySerializer(buffer, SerializeMode.Write);
        SceneSerializer.SerializeScene(ar, scene, ScenePrefabMode.Expanded);
        bool written = ar.IsOk;

        // Back as they were, in their order (the binary ones the scene holds are the same
        // records).
        scene.TakeUnresolvedRecords([], []);
        foreach (UnresolvedComponent record in components)
        {
            scene.AddUnresolvedComponent(record);
        }

        foreach (UnresolvedSettings record in settings)
        {
            scene.AddUnresolvedSettings(record);
        }

        if (!written)
        {
            return null;
        }

        SceneSnapshot snapshot = new SceneSnapshot();
        snapshot.m_blob.AddRange(buffer.Bytes);
        foreach (UnresolvedComponent record in components)
        {
            if (record.Text)
            {
                snapshot.m_textComponents.Add(record.Clone());
            }
        }

        foreach (UnresolvedSettings record in settings)
        {
            if (record.Text)
            {
                snapshot.m_textSettings.Add(record.Clone());
            }
        }

        return snapshot;
    }

    /// Drains <paramref name="scene"/> and rebuilds it from the snapshot.
    ///
    /// <paramref name="resources"/> re-binds the component references immediately, which is the
    /// same pass a load runs; leaving it null defers that to the caller.
    [RequiresUnreferencedCode("Resolving a kept prefab override remaps its entity references by "
        + "reflection; see PrefabEntityRefs.")]
    public Result Restore(Scene scene, ResourceManager? resources = null)
    {
        ArgumentNullException.ThrowIfNull(scene);

        // Collect the roots BEFORE destroying any: destroying while walking the entity
        // storage is reading a list something else is rewriting. Destroying a root takes
        // its children with it, so the roots are the whole scene.
        List<EntityHandle> roots = [];
        scene.ForEachEntity(entity =>
        {
            if (!scene.GetParent(entity).IsAssigned)
            {
                roots.Add(entity);
            }
        });

        foreach (EntityHandle root in roots)
        {
            scene.DestroyEntity(root);
        }

        // The snapshot's expanded section repopulates the instance bookkeeping.
        scene.ClearPrefabInstances();

        // The snapshot holds every unresolved record (the binary ones in its blob, the text ones
        // beside it): the scene's own would come back twice.
        scene.ClearUnresolvedComponents();
        scene.ClearUnresolvedSettings();

        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        _ = buffer.Write(CollectionsMarshal.AsSpan(m_blob));
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        BinarySerializer ar = new BinarySerializer(buffer, SerializeMode.Read);
        SceneSerializer.SerializeScene(ar, scene, ScenePrefabMode.Expanded);
        if (!ar.IsOk)
        {
            return ar.Status;
        }

        // The text-captured records back, each resolved where its manager or system is here now.
        foreach (UnresolvedComponent record in m_textComponents)
        {
            scene.AddUnresolvedComponent(record.Clone());
        }

        foreach (UnresolvedSettings record in m_textSettings)
        {
            scene.AddUnresolvedSettings(record.Clone());
        }

        if ((m_textComponents.Count != 0) || (m_textSettings.Count != 0))
        {
            SceneResolve.ResolveAllUnresolvedRecords(scene);
        }

        if (resources != null)
        {
            SceneResolve.ResolveSceneResources(scene, resources);
        }

        return Result.Ok;
    }
}
