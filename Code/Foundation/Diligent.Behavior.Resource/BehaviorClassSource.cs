using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;

namespace Diligent.Behavior.Resource;

/// The cooked form of a behaviour class: the name of a class in the game's assembly, what it
/// derives from, and the author's side of its tunables.
///
/// VERSION 1 is the port's own, and deliberately not a continuation of the Beef's record. That one
/// carried the script text, its includes, the harvested handler names, the coroutine flag and the
/// language id, none of which exists here; a reader that tried to accept both would be pretending
/// the two are one format. A project's behaviour assets are cooked from its code, so they are
/// reproduced rather than migrated.
///
/// VERSION 2 added how each property shows (BehaviorPropertyDisplay).
[Serialized(2)]
public sealed partial class BehaviorClassSource
{
    /// The class in the game's assembly, by the name its registration uses. Empty for a module.
    public string ClassName = string.Empty;

    /// The file it was declared in, "Turret.cs": what a message about it names.
    public string SourceName = string.Empty;

    /// What it derives from, as whatever cooked it found.
    public BehaviorKind Kind = BehaviorKind.None;

    public List<BehaviorPropertyDescriptor> Properties = [];
}

/// Builds a cooked behaviour class into the one the engine reads. PURELY CPU: a name, a kind and
/// the authored defaults.
public sealed class BehaviorClassFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<BehaviorClass>();

    public Type CookedType => typeof(BehaviorClassSource);

    public bool SupportsAsync => true;

    public object? Create(ResourceManager manager, Instance instance) => Build(instance);

    public object? DecodeStage(Instance instance) => Build(instance);

    public object? FinalizeStage(ResourceManager manager, object decoded) => decoded;

    private static BehaviorClass? Build(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        ISerializable? stored = instance.ReadObject();
        if (stored is not BehaviorClassSource source)
        {
            return null;
        }

        BehaviorClass built = new BehaviorClass();
        built.From(source);
        return built;
    }
}

/// Registration for the behaviour class resource.
[SerializableRegistry]
public static partial class BehaviorResources
{
    private static ResourceModule? s_module;

    /// This library's resource module: its type registration and the factory the engine
    /// composition creates from, built on first use so no static initialisation order matters.
    public static ResourceModule Module => s_module ??= new ResourceModule("behavior",
        () => RegisterAll(),
        [ResourceFactoryDesc.ByDefault<BehaviorClass, BehaviorClassSource, BehaviorClassFactory>()]);

    /// The manager does not take ownership, so the caller keeps the factory alive for as long as
    /// it keeps the manager.
    public static void AddFactories(ResourceManager manager, BehaviorClassFactory classes)
    {
        ArgumentNullException.ThrowIfNull(manager);
        manager.AddFactory(classes);
    }
}
