using System.Collections.Generic;

namespace Diligent.Behavior.Resource;

/// One tunable a behaviour class exposes, as its generated description records it: what an
/// inspector shows and what an instance starts at before any authored override.
///
/// The class itself declares its tunables (BehaviorProperties), so this is a DESCRIPTION. It
/// carries the inspector's half too, which the running class
/// does not need: the tooltip, how the row shows and, for an asset reference, which product type
/// the picker filters by.
public sealed class BehaviorPropertyDescriptor
{
    public string Name = string.Empty;

    /// A stable hash of the name: what an override is keyed by, so a rename is detectable rather
    /// than silently orphaning the value.
    public ulong Hash;

    public BehaviorValueKind Kind = BehaviorValueKind.None;

    /// Asset only: the product type's full name; empty when the property does not say.
    public string AssetType = string.Empty;

    public BehaviorValue Default = BehaviorValue.None;

    /// The inspector tooltip.
    public string Description = string.Empty;

    /// Kept the same on every peer of a networked game: the host sends the live value of a
    /// networked entity's behaviour and peers write it in. Numbers, bools, text and vectors; an
    /// entity or asset reference means nothing on another machine.
    public bool Replicated;

    public BehaviorPropertyDisplay Display = new BehaviorPropertyDisplay();
}

/// A behaviour class as the game's code declares it: what the engine needs to find the class,
/// refuse it where it does not belong, and start it with the author's values.
///
/// DESCRIBED FROM THE CLASS ITSELF (BehaviorClassCatalog): the registry makes one by its full type
/// name and reads its kind and tunables, so the description always matches the code loaded.
public sealed class BehaviorClass
{
    /// The name the registry knows it by, "Holdout.Turret".
    public string ClassName = string.Empty;

    /// What the class derives from. The engine still asks the OBJECT before it uses one
    /// (BehaviorKinds.Of), so a stale description refuses rather than misplaces.
    public BehaviorKind Kind = BehaviorKind.None;

    /// A stable label for the profiler, "Behavior Turret", which keeps the string.
    public string ProfileName = string.Empty;

    public List<BehaviorPropertyDescriptor> Properties { get; } = [];

    public BehaviorPropertyDescriptor? FindProperty(ulong hash)
    {
        foreach (BehaviorPropertyDescriptor property in Properties)
        {
            if (property.Hash == hash)
            {
                return property;
            }
        }

        return null;
    }

    public BehaviorPropertyDescriptor? FindProperty(string name) =>
        FindProperty(BehaviorPropertyNames.HashOf(name));

    /// The profiler's label for the class `className`: "Behavior Turret".
    public static string ProfileNameOf(string className) =>
        string.IsNullOrEmpty(className) ? "Behavior" : $"Behavior {ShortName(className)}";

    /// "Holdout.Turret" reads as "Turret" in a profile label and a log line.
    private static string ShortName(string className)
    {
        int dot = className.LastIndexOf('.');
        return (dot >= 0) ? className[(dot + 1)..] : className;
    }
}
