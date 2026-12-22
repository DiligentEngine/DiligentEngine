using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Resource;

namespace Diligent.Behavior;

/// A field of a behaviour, by reference.
public delegate ref TField BehaviorFieldRef<TOwner, TField>(TOwner owner);

/// One [BehaviorProperty] field of a behaviour class, read and written by generated code. One of
/// these serves every instance of the class.
public abstract class BehaviorField
{
    protected BehaviorField(Type ownerType, string fieldName, string name, BehaviorValueKind kind,
        bool replicated)
    {
        OwnerType = ownerType;
        FieldName = fieldName;
        Name = name;
        Kind = kind;
        Replicated = replicated;
        Hash = BehaviorPropertyNames.HashOf(name);
    }

    /// The class that declares the field, which may be a base of the behaviour's own.
    public Type OwnerType { get; }

    /// The field's name in code, "m_maxSpeed": where a tool finds its attributes.
    public string FieldName { get; }

    /// The property's name, "maxSpeed".
    public string Name { get; }

    public ulong Hash { get; }

    public BehaviorValueKind Kind { get; }

    public bool Replicated { get; }

    /// How an inspector shows it, as its attributes say; generated with the field.
    public BehaviorFieldDisplay Display { get; init; } = BehaviorFieldDisplay.Plain;

    public abstract BehaviorValue Read(Behavior owner);

    public abstract void Write(Behavior owner, BehaviorValue value);

    /// Binds the asset the field refers to, and answers its handle; null for a field that is no
    /// Ref&lt;T&gt;, or refers to nothing.
    public virtual ResourceHandle? Bind(Behavior owner, ResourceManager resources) => null;
}

/// A field whose value converts to a BehaviorValue and back.
public sealed class BehaviorField<TOwner, TField> : BehaviorField
    where TOwner : Behavior
{
    private readonly BehaviorFieldRef<TOwner, TField> m_field;
    private readonly Func<TField, BehaviorValue> m_read;
    private readonly Func<BehaviorValue, TField> m_write;

    public BehaviorField(string fieldName, string name, BehaviorValueKind kind, bool replicated,
        BehaviorFieldRef<TOwner, TField> field, Func<TField, BehaviorValue> read,
        Func<BehaviorValue, TField> write)
        : base(typeof(TOwner), fieldName, name, kind, replicated)
    {
        m_field = field;
        m_read = read;
        m_write = write;
    }

    public override BehaviorValue Read(Behavior owner) => m_read(m_field((TOwner)owner));

    public override void Write(Behavior owner, BehaviorValue value) =>
        m_field((TOwner)owner) = m_write(value);
}

/// A Ref&lt;TAsset&gt; field: its value is the asset's id.
public sealed class BehaviorReferenceField<TOwner, TAsset> : BehaviorField
    where TOwner : Behavior
    where TAsset : class
{
    private readonly BehaviorFieldRef<TOwner, Ref<TAsset>> m_field;

    public BehaviorReferenceField(string fieldName, string name, bool replicated,
        BehaviorFieldRef<TOwner, Ref<TAsset>> field)
        : base(typeof(TOwner), fieldName, name, BehaviorValueKind.Asset, replicated)
    {
        m_field = field;
    }

    public override BehaviorValue Read(Behavior owner) =>
        BehaviorValue.FromAsset(m_field((TOwner)owner).Id);

    /// Points it at another asset and lets go of the one it had. The same asset again changes
    /// nothing.
    public override void Write(Behavior owner, BehaviorValue value)
    {
        ref Ref<TAsset> reference = ref m_field((TOwner)owner);
        Guid id = value.AsAsset();
        if (reference.Id == id)
        {
            return;
        }

        reference.ClearBinding();
        reference.SetId(id);
    }

    public override ResourceHandle? Bind(Behavior owner, ResourceManager resources)
    {
        ref Ref<TAsset> reference = ref m_field((TOwner)owner);
        reference.Bind(resources);
        return reference.Handle;
    }
}

/// The [BehaviorProperty] fields of every behaviour class, by the class that declares them:
/// registered by each project's generated code as the project loads.
public static class BehaviorFields
{
    // WEAK IN ITS KEYS: a game's classes go with their collectible context.
    private static readonly ConditionalWeakTable<Type, BehaviorField[]> Fields = new();

    /// Registers the fields `type` itself declares, in order, unless it has them.
    public static void Register(Type type, BehaviorField[] fields)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(fields);
        _ = Fields.TryAdd(type, fields);
    }

    /// Adds the fields of `type` and of its bases to `outFields`, a base's before its own.
    public static void Collect(Type? type, List<BehaviorField> outFields)
    {
        ArgumentNullException.ThrowIfNull(outFields);

        if ((type is null) || (type == typeof(Behavior)))
        {
            return;
        }

        Collect(type.BaseType, outFields);
        if (Fields.TryGetValue(type, out BehaviorField[]? fields))
        {
            outFields.AddRange(fields);
        }
    }
}
