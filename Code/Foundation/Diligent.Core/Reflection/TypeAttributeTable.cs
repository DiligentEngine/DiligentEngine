using System;
using System.Runtime.CompilerServices;

namespace Diligent.Core.Reflection;

/// The attributes a type carries, as every project's generated code registers them
/// (MemberAccessGenerator) for the types it writes field accessors for: what reads a type's
/// attribute (a component's [SerializableComponent], an id reference's [IdReference]) without
/// reflection, which under NativeAOT may find an attribute's type trimmed.
///
/// Registered from each assembly's module initializer, beside the field accessors; the first
/// registration of a type stands, since two projects that both reach a type describe it the
/// same way.
public static class TypeAttributeTable
{
    // WEAK IN ITS KEYS: a project's own types go with their collectible context.
    private static readonly ConditionalWeakTable<Type, Attribute[]> Attributes = new();

    /// Registers a type's attributes, unless it has them.
    public static void Register(Type type, Attribute[] attributes)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(attributes);
        _ = Attributes.TryAdd(type, attributes);
    }

    /// A type's attributes; empty when it has none registered.
    public static ReadOnlySpan<Attribute> Of(Type? type)
    {
        if (type is null)
        {
            return default;
        }

        // A miss runs the type's module initializer and asks again (GeneratedRegistration).
        if (!Attributes.TryGetValue(type, out Attribute[]? attributes))
        {
            GeneratedRegistration.Ensure(type);
            _ = Attributes.TryGetValue(type, out attributes);
        }

        return attributes;
    }

    /// The type's attribute of exactly this type, or null.
    public static TAttribute? Get<TAttribute>(Type? type)
        where TAttribute : Attribute
    {
        foreach (Attribute attribute in Of(type))
        {
            if (attribute.GetType() == typeof(TAttribute))
            {
                return (TAttribute)attribute;
            }
        }

        return null;
    }
}
