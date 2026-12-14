using System;
using System.Collections.Generic;
using System.Threading;
using Diligent.Content;
using Diligent.Models;
using Diligent.Models.Resource;
using Diligent.Pipeline.Importer;

namespace Diligent.ModelImporter;

/// One mesh of the model being imported, as a contributor sees it.
public sealed class ContributedMesh
{
    /// Its place in the manifest's MeshGuid.
    public int Index;

    /// The mesh asset's.
    public Guid Id;

    /// Deformed by the model's skeleton.
    public bool Skinned;

    /// The mesh's base name in the plan ("Crate"), the key of what is made from it.
    public string SourceName = string.Empty;

    /// The mesh asset's name as imported (it differs when renamed).
    public string AssetName = string.Empty;
}

/// What a contributor's Import is given.
public sealed class ModelContribution
{
    /// The model's own group.
    public required Group Group { get; init; }

    /// The import's options (its selection: which parts are kept, renamed).
    public required ImportOptions Options { get; init; }

    /// The contributor's settings (CreateSettings), or null.
    public object? Settings { get; set; }

    /// Every mesh the model imported, in manifest order.
    public required List<ContributedMesh> Meshes { get; init; }

    /// The manifest, which it records what it made in (ModelManifestSource.AddExtra).
    public required ModelManifestSource Manifest { get; init; }

    /// An instance named after `name` of type `typeName` in the model's group: one an earlier
    /// import of this model made (its guid kept), else a new one; null when none can be had.
    public required Func<string, string, Instance?> Claim { get; init; }
}

/// What else a model import makes for its meshes, from outside the model importer: a plugin's
/// pipeline part registers one (physics' collision shapes), and the import asks each for its
/// settings, the parts it would make and what they are, and then to make them. What it made is
/// recorded in the manifest under its id, for the scene half (ModelSceneContributor) to build
/// into the model's prefab. Nothing in the model importer names a contributor: without one
/// registered, a model imports with no such parts and offers no settings for them.
public abstract class ModelImportContributor
{
    /// Stable id, recorded in manifests beside what it made ("physics.collision").
    public abstract string Id { get; }

    /// The kind its parts are in the import's plan (ImportResourceKinds.Register).
    public abstract ImportResourceKind Kind { get; }

    /// Its settings for one import, a reflected object (defaults set), added to the import's
    /// options under its id; null when it has none.
    public abstract object? CreateSettings();

    /// The parts it would make from `mesh` (`sourceName` its base name in the plan) under
    /// `settings`, their names in the plan, appended; none when its settings make none.
    public abstract void PlanMesh(ModelMesh mesh, string sourceName, bool skinned,
        object? settings, List<string> outParts);

    /// What part `part` (one PlanMesh named for `mesh`) is, a fact each, appended.
    public abstract void DescribePart(ModelMesh mesh, string sourceName, object? settings,
        string part, List<ImportPartFact> outFacts);

    /// Makes its parts (those the selection keeps) and records each in the manifest.
    public abstract void Import(ModelContribution contribution);
}

/// The contributors registered with model import.
///
/// LOCKED where the Beef's list was not, as ImportResourceKinds is: xunit runs test classes in
/// parallel, and one that registers would otherwise change the list under another reading it.
public static class ModelImportContributors
{
    /// In the order registered.
    private static readonly List<ModelImportContributor> s_contributors = [];

    private static readonly Lock s_lock = new Lock();

    /// Adds `contributor`, replacing one with its id.
    public static void Register(ModelImportContributor? contributor)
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
    public static ModelImportContributor? Find(string id)
    {
        lock (s_lock)
        {
            foreach (ModelImportContributor contributor in s_contributors)
            {
                if (contributor.Id == id)
                {
                    return contributor;
                }
            }

            return null;
        }
    }

    /// The contributor whose parts are of `kind`, or null.
    public static ModelImportContributor? ForKind(ImportResourceKind kind)
    {
        lock (s_lock)
        {
            foreach (ModelImportContributor contributor in s_contributors)
            {
                if (contributor.Kind == kind)
                {
                    return contributor;
                }
            }

            return null;
        }
    }

    /// Every contributor, in the order they were registered: a copy, so a caller walks it while
    /// another registers.
    public static ModelImportContributor[] All
    {
        get
        {
            lock (s_lock)
            {
                return s_contributors.ToArray();
            }
        }
    }
}
