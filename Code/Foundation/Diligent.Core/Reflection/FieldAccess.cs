using System;
using System.Runtime.CompilerServices;

namespace Diligent.Core.Reflection;

/// Reads one field of an owner, by reference so a struct owner is not copied.
public delegate TField FieldGetter<TOwner, TField>(ref TOwner owner);

/// Writes one field of an owner, by reference so a struct owner changes where it is.
public delegate void FieldSetter<TOwner, TField>(ref TOwner owner, TField value);

/// One public instance field of a type, read and written by generated code: its name, its type,
/// the attributes it carries (made by the generated code, so their values are there without
/// reflection), and a get and set over a boxed owner (a struct in its box, which the caller
/// stores back; an object as itself).
public abstract class FieldAccessor
{
    private readonly Attribute[] m_attributes;

    protected FieldAccessor(string name, Type fieldType, Attribute[] attributes)
    {
        Name = name;
        FieldType = fieldType;
        m_attributes = attributes;
    }

    public string Name { get; }

    public Type FieldType { get; }

    /// False for a readonly field, which SetBoxed refuses.
    public abstract bool CanWrite { get; }

    /// Whether the field carries an attribute of exactly this type.
    public bool Has(Type attribute)
    {
        foreach (Attribute carried in m_attributes)
        {
            if (carried.GetType() == attribute)
            {
                return true;
            }
        }

        return false;
    }

    public bool Has<TAttribute>() where TAttribute : Attribute => Has(typeof(TAttribute));

    /// The field's attribute of exactly this type, or null.
    public TAttribute? Get<TAttribute>() where TAttribute : Attribute
    {
        foreach (Attribute carried in m_attributes)
        {
            if (carried.GetType() == typeof(TAttribute))
            {
                return (TAttribute)carried;
            }
        }

        return null;
    }

    /// The field's value, boxed, from a boxed owner.
    public abstract object? GetBoxed(object owner);

    /// Writes the field in a boxed owner (the box itself, for a struct); false for a readonly
    /// field or a value of another type.
    public abstract bool SetBoxed(object owner, object? value);
}

/// A field of a struct.
public sealed class StructField<TOwner, TField> : FieldAccessor
    where TOwner : struct
{
    private readonly FieldGetter<TOwner, TField> m_get;
    private readonly FieldSetter<TOwner, TField>? m_set;

    public StructField(string name, FieldGetter<TOwner, TField> get,
        FieldSetter<TOwner, TField>? set, Attribute[] attributes)
        : base(name, typeof(TField), attributes)
    {
        m_get = get;
        m_set = set;
    }

    public override bool CanWrite => m_set is not null;

    public override object? GetBoxed(object owner) => m_get(ref Unsafe.Unbox<TOwner>(owner));

    public override bool SetBoxed(object owner, object? value)
    {
        if ((m_set is null) || (value is not TField typed))
        {
            return false;
        }

        m_set(ref Unsafe.Unbox<TOwner>(owner), typed);
        return true;
    }
}

/// A field of a class.
public sealed class ClassField<TOwner, TField> : FieldAccessor
    where TOwner : class
{
    private readonly FieldGetter<TOwner, TField> m_get;
    private readonly FieldSetter<TOwner, TField>? m_set;

    public ClassField(string name, FieldGetter<TOwner, TField> get,
        FieldSetter<TOwner, TField>? set, Attribute[] attributes)
        : base(name, typeof(TField), attributes)
    {
        m_get = get;
        m_set = set;
    }

    public override bool CanWrite => m_set is not null;

    public override object? GetBoxed(object owner)
    {
        TOwner typed = (TOwner)owner;
        return m_get(ref typed);
    }

    public override bool SetBoxed(object owner, object? value)
    {
        if ((m_set is null) || (value is not TField field))
        {
            return false;
        }

        TOwner typed = (TOwner)owner;
        m_set(ref typed, field);
        return true;
    }
}

/// The field accessors every project's generated code registers (MemberAccessGenerator), by type:
/// what reads or writes a field BY NAME (a property track's path, a replicated field) without
/// reflection, which under NativeAOT finds no fields once the trimmer has stripped them.
///
/// A type has them when it is a component (some ComponentManager&lt;T&gt; names it), when it
/// carries [Reflect], when it or one of its public fields carries an attribute marked
/// [NeedsAccessors], or when it is a struct one of those holds in a public field. Registered
/// from each assembly's module initializer; the first registration of a type stands, since two
/// projects that both reach a struct describe it the same way.
public static class FieldAccessors
{
    // WEAK IN ITS KEYS: a project's own types go with their collectible context.
    private static readonly ConditionalWeakTable<Type, FieldAccessor[]> Fields = new();

    /// Registers a type's public instance fields, in declaration order, unless it has them.
    public static void Register(Type type, FieldAccessor[] fields)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(fields);
        _ = Fields.TryAdd(type, fields);
    }

    /// A type's fields, in declaration order; empty when it has none registered.
    public static ReadOnlySpan<FieldAccessor> Of(Type? type) =>
        ((type is not null) && Fields.TryGetValue(type, out FieldAccessor[]? fields))
            ? fields
            : default;

    /// Whether a type has its fields registered at all.
    public static bool Has(Type? type) => (type is not null) && Fields.TryGetValue(type, out _);

    /// One field of a type by name, or null.
    public static FieldAccessor? Find(Type? type, string name)
    {
        foreach (FieldAccessor field in Of(type))
        {
            if (field.Name == name)
            {
                return field;
            }
        }

        return null;
    }
}
