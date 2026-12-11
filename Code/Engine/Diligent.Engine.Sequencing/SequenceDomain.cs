using System;
using Diligent.Engine.Domain;
using Diligent.Scenes;
using Diligent.Sequencing.Resource;

namespace Diligent.Engine.Sequencing;

/// The sequence domain: the scene's player of sequences, and the sequence resource.
public static class SequenceDomain
{
    private static DomainModule? s_module;

    public static DomainModule Module => s_module ??= new DomainModule("sequence",
        AddSequenceSceneSystems, [SequenceResources.Module]);

    /// The scene install: the player of sequences and the components that start plays from
    /// entities.
    public static void AddSequenceSceneSystems(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        _ = scene.AddSystem<SequenceSystem>();
        _ = scene.AddSystem<SequenceComponentManager>();
    }
}
