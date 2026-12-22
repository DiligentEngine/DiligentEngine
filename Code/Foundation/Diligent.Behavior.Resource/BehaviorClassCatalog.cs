using System;
using System.Collections.Generic;
using Diligent.Core.Logging;

namespace Diligent.Behavior.Resource;

/// The description of each class a registry offers, by the name it is registered under: its kind
/// and its properties (name, kind, default, how each shows), learned from the class itself.
///
/// A CLASS DESCRIBES ITSELF. A fresh instance declares its properties and holds their defaults, and
/// what the attributes of a [BehaviorProperty] field say was generated with the field's
/// registration, so a host learns a class without reflection and without a cooked record: the
/// player and the editor read it the same way.
///
/// A description is kept until the registry's generation moves (a rebuilt game, a plugin loaded or
/// unloaded); then each is made again, and an entity bound to the old one can tell it is stale by
/// reference.
public sealed class BehaviorClassCatalog
{
    private readonly BehaviorRegistry m_registry;
    private readonly Dictionary<string, BehaviorClass?> m_classes =
        new Dictionary<string, BehaviorClass?>(StringComparer.Ordinal);

    private ulong m_generation;

    /// The classes of the process's registry, which a host and its game share, as the editor's
    /// inspector and pickers read them.
    public static BehaviorClassCatalog Shared { get; } =
        new BehaviorClassCatalog(BehaviorRegistry.Shared);

    public BehaviorClassCatalog(BehaviorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        m_registry = registry;
        m_generation = registry.Generation;
    }

    public BehaviorRegistry Registry => m_registry;

    /// The class registered as `name`, described; null when none is.
    public BehaviorClass? Find(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (m_generation != m_registry.Generation)
        {
            m_classes.Clear();
            m_generation = m_registry.Generation;
        }

        if (!m_classes.TryGetValue(name, out BehaviorClass? found))
        {
            found = Describe(m_registry, name);
            m_classes.Add(name, found);
        }

        return found;
    }

    /// Every registered class of `kind`, described, in the order they were registered.
    public void ClassesOf(BehaviorKind kind, List<BehaviorClass> outClasses)
    {
        ArgumentNullException.ThrowIfNull(outClasses);
        foreach (string name in m_registry.Names)
        {
            BehaviorClass? found = Find(name);
            if ((found != null) && (found.Kind == kind))
            {
                outClasses.Add(found);
            }
        }
    }

    /// Makes one of the class and asks it; null when `registry` has no class `name`.
    public static BehaviorClass? Describe(BehaviorRegistry registry, string name)
    {
        ArgumentNullException.ThrowIfNull(registry);
        Behavior? instance = (name.Length != 0) ? registry.Create(name) : null;
        if (instance == null)
        {
            return null;
        }

        BehaviorClass described = new BehaviorClass
        {
            ClassName = name,
            Kind = BehaviorKinds.Of(instance),
            ProfileName = BehaviorClass.ProfileNameOf(name),
        };
        foreach (BehaviorPropertyBinding binding in instance.Properties.Bindings)
        {
            // THE DEFAULT IS READ, NOT INFERRED: the getter answers the field the author
            // initialised, which is the only place that value exists.
            BehaviorValue value = BehaviorValue.None;
            try
            {
                value = binding.Read();
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Behavior: '{name}.{binding.Name}' threw reading its default: {e.Message}");
            }

            // What its attributes say was generated with the field; a property bound in code says
            // none of it.
            BehaviorFieldDisplay shown = binding.Field?.Display ?? BehaviorFieldDisplay.Plain;
            described.Properties.Add(new BehaviorPropertyDescriptor
            {
                Name = binding.Name,
                Hash = binding.Hash,
                Kind = binding.Kind,
                AssetType = shown.AssetType,
                Default = value,
                Description = shown.Description,
                Replicated = binding.Replicated,
                Display = BehaviorPropertyDisplay.From(shown),
            });
        }

        return described;
    }
}
