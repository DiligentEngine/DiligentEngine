using System;
using Diligent.Behavior.Resource;
using Diligent.Engine.Domain;
using Diligent.Scenes;

namespace Diligent.Engine.Behavior;

/// The behaviour domain's declaration for the engine composition: its scene content, the
/// resource library it brings, and the catalog that describes its types. Built on first use, so
/// no static initialisation order matters.
public static class BehaviorDomain
{
    private static DomainModule? s_module;

    public static DomainModule Module => s_module ??= new DomainModule("behavior",
        AddBehaviorSceneManagers, [BehaviorResources.Module], BehaviorReflection.RegisterAll);

    /// The scene module: the behaviour component pool and the system that runs it. Inert until a
    /// host wires a run host in.
    public static void AddBehaviorSceneManagers(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        _ = scene.AddSystem<BehaviorComponentManager>();
        _ = scene.AddSystem<BehaviorSystem>();
    }
}
