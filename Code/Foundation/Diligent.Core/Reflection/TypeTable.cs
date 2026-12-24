using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Diligent.Core.Reflection;

/// The types generated code describes (each with field accessors, FieldAccessors) and the types
/// their fields hold, found by their full name and made by their default constructor: what the editor would otherwise do with
/// Type.GetType, Assembly.GetTypes and Activator.CreateInstance, none of which hold under
/// NativeAOT once the trimmer has stripped the types it saw no code name.
///
/// Registered from each assembly's module initializer beside its accessors; a lookup by type runs
/// that initializer first (GeneratedRegistration), a lookup by name or base finds the types of
/// assemblies that have run code. WEAK IN ITS KEYS: a project's own types go with their
/// collectible context.
public static class TypeTable
{
    private static readonly ConditionalWeakTable<Type, Entry> Types = new();

    private sealed class Entry(Func<object>? make, bool containsReferences)
    {
        public Func<object>? Make { get; } = make;

        public bool ContainsReferences { get; } = containsReferences;
    }

    /// Registers a type, how to make one (null when it cannot be: abstract, or no public
    /// constructor taking nothing), and whether it is or holds a reference
    /// (RuntimeHelpers.IsReferenceOrContainsReferences, which generated code asks of the type),
    /// unless it is registered.
    public static void Register(Type type, Func<object>? make, bool containsReferences)
    {
        ArgumentNullException.ThrowIfNull(type);
        _ = Types.TryAdd(type, new Entry(make, containsReferences));
    }

    /// Whether the type is a reference or a value holding one, its private fields included;
    /// null when it is not registered.
    public static bool? ContainsReferences(Type? type) => EntryOf(type)?.ContainsReferences;

    /// Whether generated code describes the type.
    public static bool Has(Type? type) => EntryOf(type) != null;

    /// Whether Make can make one.
    public static bool CanMake(Type? type) => EntryOf(type)?.Make != null;

    /// A new instance by the type's constructor taking nothing (a struct's default), or null
    /// when it has none or is not registered.
    public static object? Make(Type? type) => EntryOf(type)?.Make?.Invoke();

    // A miss runs the type's module initializer and asks again (GeneratedRegistration).
    private static Entry? EntryOf(Type? type)
    {
        if (type is null)
        {
            return null;
        }

        if (!Types.TryGetValue(type, out Entry? entry))
        {
            GeneratedRegistration.Ensure(type);
            _ = Types.TryGetValue(type, out entry);
        }

        return entry;
    }

    /// A registered type by its full name (Type.FullName), or null.
    public static Type? Find(string? fullName) =>
        string.IsNullOrEmpty(fullName) ? null : Find(type => type.FullName == fullName);

    /// The first registered type `match` takes, in no set order, or null.
    public static Type? Find(Predicate<Type> match)
    {
        ArgumentNullException.ThrowIfNull(match);
        foreach (KeyValuePair<Type, Entry> registered in Types)
        {
            if (match(registered.Key))
            {
                return registered.Key;
            }
        }

        return null;
    }

    /// Every registered type assignable to `baseType` that Make can make, appended in no set order.
    public static void Makeable(Type baseType, List<Type> outTypes)
    {
        ArgumentNullException.ThrowIfNull(baseType);
        ArgumentNullException.ThrowIfNull(outTypes);
        foreach (KeyValuePair<Type, Entry> registered in Types)
        {
            if ((registered.Value.Make != null) && registered.Key.IsAssignableTo(baseType))
            {
                outTypes.Add(registered.Key);
            }
        }
    }
}
