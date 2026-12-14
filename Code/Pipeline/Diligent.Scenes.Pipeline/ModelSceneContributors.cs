using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Diligent.Core.Logging;
using Diligent.Models.Resource;

namespace Diligent.Scenes.Pipeline;

/// A model's scene as its prefab is being built, for a contributor to add to.
public sealed class ModelSceneBuild
{
    public required Scene Scene { get; init; }

    public required ModelManifestSource Manifest { get; init; }

    /// An entity per manifest node, in its order.
    public required List<EntityHandle> Nodes { get; init; }

    /// The model's root, the nodes' parent.
    public EntityHandle Root { get; init; }
}

/// One of a manifest's contributor records: its mesh (an index into MeshGuid) and the id of what
/// the contributor made for it.
public readonly struct ModelMeshExtra
{
    public ModelMeshExtra(int mesh, Guid id)
    {
        Mesh = mesh;
        Id = id;
    }

    public int Mesh { get; }

    public Guid Id { get; }
}

/// The scene half of a model import's contributors (the model importer's
/// ModelImportContributor): when a model's prefab or scene is built, each contributor whose
/// records the manifest holds adds the components that use what it made (physics' colliders and
/// the root's static body). A manifest's records for a contributor not registered are skipped,
/// and kept in the manifest, so the prefab gets them again when it is back.
public abstract class ModelSceneContributor
{
    /// The id of the import contributor whose records it builds from ("physics.collision").
    public abstract string Id { get; }

    /// Adds what uses `mine` (the manifest's records under its id, at least one) to the build.
    public abstract void Build(ModelSceneBuild build, ReadOnlySpan<ModelMeshExtra> mine);
}

/// The scene contributors registered.
///
/// LOCKED where the Beef's list was not, as the import contributors are: xunit runs test classes
/// in parallel, and one that registers would otherwise change the list under another reading it.
public static class ModelSceneContributors
{
    /// In the order registered.
    private static readonly List<ModelSceneContributor> s_contributors = [];

    private static readonly Lock s_lock = new Lock();

    /// Adds `contributor`, replacing one with its id.
    public static void Register(ModelSceneContributor? contributor)
    {
        if (contributor == null)
        {
            return;
        }

        lock (s_lock)
        {
            for (int i = 0; i < s_contributors.Count; i++)
            {
                if (s_contributors[i].Id == contributor.Id)
                {
                    s_contributors[i] = contributor;
                    return;
                }
            }

            s_contributors.Add(contributor);
        }
    }

    /// Removes the contributor `id`; false when there is none.
    public static bool Unregister(string id)
    {
        lock (s_lock)
        {
            for (int i = 0; i < s_contributors.Count; i++)
            {
                if (s_contributors[i].Id == id)
                {
                    s_contributors.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }
    }

    /// The contributor `id`, or null.
    public static ModelSceneContributor? Find(string id)
    {
        lock (s_lock)
        {
            foreach (ModelSceneContributor contributor in s_contributors)
            {
                if (contributor.Id == id)
                {
                    return contributor;
                }
            }

            return null;
        }
    }

    /// Runs every contributor the manifest has records for over `build`, in the order the records
    /// first name them; the records of one not registered are left as they are.
    public static void BuildAll(ModelSceneBuild build)
    {
        ArgumentNullException.ThrowIfNull(build);

        ModelManifestSource manifest = build.Manifest;
        List<string> done = [];
        List<ModelMeshExtra> mine = [];
        for (int r = 0; r < manifest.ExtraCount; r++)
        {
            string id = manifest.ExtraContributor[r];
            if (done.Contains(id))
            {
                continue;
            }

            done.Add(id);
            ModelSceneContributor? contributor = Find(id);
            if (contributor == null)
            {
                GlobalLogger.Log(LogLevel.Information,
                    $"Import: model prefab: no '{id}' here, its parts left out");
                continue;
            }

            mine.Clear();
            for (int e = 0; e < manifest.ExtraCount; e++)
            {
                if (manifest.ExtraContributor[e] == id)
                {
                    mine.Add(new ModelMeshExtra(manifest.ExtraMesh[e], manifest.ExtraGuid[e]));
                }
            }

            contributor.Build(build, CollectionsMarshal.AsSpan(mine));
        }
    }
}
