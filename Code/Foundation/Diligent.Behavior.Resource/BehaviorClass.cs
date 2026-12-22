using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Behavior.Resource;

/// One tunable a behaviour class exposes, as the asset records it: what an inspector shows and
/// what an instance starts at before any authored override.
///
/// The class itself declares its tunables (BehaviorProperties), so this is a DESCRIPTION, written
/// by whatever produced the asset. It carries the inspector's half too, which the running class
/// does not need: the tooltip, how the row shows and, for an asset reference, which product type
/// the picker filters by.
public sealed class BehaviorPropertyDescriptor : ISerializable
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

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        Serializing.Serialize(ar, "name", ref Name);
        byte kind = (byte)Kind;
        SerializeValue(ar, "type", ref kind);
        Kind = (kind <= (byte)BehaviorValueKind.Asset)
            ? (BehaviorValueKind)kind
            : BehaviorValueKind.None;
        Serializing.Serialize(ar, "assetType", ref AssetType);
        ar.Key("default");
        BehaviorValueIo.Serialize(ar, ref Default);
        Serializing.Serialize(ar, "description", ref Description);
        SerializeValue(ar, "replicated", ref Replicated);
        ar.Key("display");
        ((ISerializable)Display).Serialize(ar);

        // Derived from the name rather than stored: two records that disagreed would key their
        // overrides differently, and the name is the authority.
        Hash = BehaviorPropertyNames.HashOf(Name);
    }
}

/// A behaviour class as an asset: what the engine needs to find the class, refuse it where it does
/// not belong, and start it with the author's values.
///
/// THE BEEF'S CLASS CARRIED ITS SOURCE. It held the script text, the files it included, the handler
/// names the cook harvested, whether it used coroutines, and the language that compiled it, because
/// the asset WAS the program. Here the class is already compiled, into the game's own assembly, and
/// the asset only NAMES it: the registry has the type, the instance declares its handlers and
/// tunables, and the one thing the asset still has to carry is the author's side of the data.
public sealed class BehaviorClass
{
    /// The name the registry knows it by, "Holdout.Turret". Empty for a module: an asset that
    /// names no class, which is not an error and simply has nothing to instantiate.
    public string ClassName = string.Empty;

    /// What the class derives from, as the asset records it. The engine still asks the OBJECT
    /// before it uses one (BehaviorKinds.Of), so a stale record refuses rather than misplaces.
    public BehaviorKind Kind = BehaviorKind.None;

    /// Where the class came from, for a message a person reads: "Turret.cs".
    public string SourceName = string.Empty;

    /// A stable label for the profiler, "Behavior Turret", which keeps the string.
    public string ProfileName = string.Empty;

    public List<BehaviorPropertyDescriptor> Properties { get; } = [];

    /// An asset that names no class: nothing to instantiate.
    public bool IsModule => ClassName.Length == 0;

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

    /// Fills from the cooked record.
    public void From(BehaviorClassSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        ClassName = source.ClassName;
        Kind = source.Kind;
        SourceName = source.SourceName;
        ProfileName = ProfileNameOf(source.ClassName);
        Properties.Clear();
        foreach (BehaviorPropertyDescriptor property in source.Properties)
        {
            Properties.Add(new BehaviorPropertyDescriptor
            {
                Name = property.Name,
                Hash = BehaviorPropertyNames.HashOf(property.Name),
                Kind = property.Kind,
                AssetType = property.AssetType,
                Default = property.Default,
                Description = property.Description,
                Replicated = property.Replicated,
                Display = property.Display,
            });
        }
    }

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
