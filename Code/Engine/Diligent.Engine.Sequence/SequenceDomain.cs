namespace Diligent.Engine.Sequence;

using System;
using Diligent.Core.Reflection;
using Diligent.Engine.Domain;
using Diligent.Scene;
using Diligent.Sequence.Resource;

/// The sequence domain: the scene's player of sequences, the sequence resource, and the catalogs
/// that describe what a sequence is made of.
public static class SequenceDomain
{
    private static DomainModule? s_module;

    public static DomainModule Module => s_module ??= new DomainModule("sequence",
        AddSequenceSceneSystems, [SequenceResources.Module], RegisterReflection);

    /// THREE catalogs, because the sequencing types are in three projects and only this one has
    /// a domain: the model a sequence is (Diligent.Sequence), the nested track that plays
    /// another sequence (Diligent.Sequence.Resource), and this module's own. A generator sees
    /// one project, so there is a catalog per project and the domain that owns them composes
    /// them.
    private static void RegisterReflection(TypeCatalog catalog)
    {
        Diligent.Sequence.SequencingReflection.RegisterAll(catalog);
        SequencingResourceReflection.RegisterAll(catalog);
        SequencingReflection.RegisterAll(catalog);
    }

    /// The scene install: the player of sequences and the components that start plays from
    /// entities.
    public static void AddSequenceSceneSystems(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        _ = scene.AddSystem<SequenceSystem>();
        _ = scene.AddSystem<SequenceComponentManager>();
    }
}
