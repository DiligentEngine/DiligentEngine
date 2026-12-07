using System;
using System.Collections.Generic;

namespace Diligent.Scenes;

/// One domain's declarative account of how to build a scene.
///
/// DependsOn states cross domain CONSTRUCTION order as data. Not tick order, which is a system's
/// UpdateOrder and a different question entirely.
///
/// A CLASS, where the Beef had a struct whose dependencies were a span of POINTERS to modules a
/// caller might hold on the stack. That span was the reason the Beef's composition
/// copied each module by value and dropped it: a retained pointer would dangle. A C# module is a
/// reference, which cannot, so the dependencies are plain references and a composition holds the
/// modules themselves. The declaration order problem a mutual dependency poses is answered the
/// same way either language does it: hand in a list and fill it afterwards.
public sealed class SceneModule
{
    private readonly Action<Scene>? m_install;
    private readonly Action? m_registerReflection;

    public SceneModule(string id, Action<Scene>? install, Action? registerReflection,
        IReadOnlyList<SceneModule>? dependsOn = null)
    {
        Id = id;
        m_install = install;
        m_registerReflection = registerReflection;
        DependsOn = dependsOn ?? [];
    }

    public string Id { get; }

    /// BUILD TIME data only, consulted by SceneComposition.Build and never used after it.
    public IReadOnlyList<SceneModule> DependsOn { get; }

    public bool HasInstall => m_install != null;

    public void Install(Scene scene) => m_install?.Invoke(scene);

    public void RegisterReflection() => m_registerReflection?.Invoke();
}

/// A module contributed at RUNTIME, by a game's native plugin.
///
/// Keyed by the installed system's type, one manager type per contribution, so a removal can find
/// it again in a live scene.
///
/// The Beef keyed on a `uint64` hash of the system type's name, which is what its reflection could
/// produce; the key here is the `Type`, as `Scene.RemoveSystem` now takes.
public struct SceneModuleContribution
{
    public string Id;
    public Action<Scene>? Install;
    public Action? RegisterReflection;

    /// The live removal key.
    public Type? SystemType;

    public SceneModuleContribution()
    {
        Id = string.Empty;
        Install = null;
        RegisterReflection = null;
        SystemType = null;
    }

    public SceneModuleContribution(string id, Action<Scene>? install, Action? registerReflection,
        Type? systemType)
    {
        Id = id;
        Install = install;
        RegisterReflection = registerReflection;
        SystemType = systemType;
    }
}
