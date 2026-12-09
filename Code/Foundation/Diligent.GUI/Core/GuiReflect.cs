using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// The GUI's reflection: a property written down once, with its CSS name and its flags, serving the
// style applier (a sheet sets any property it names), the markup loader (an element built by its
// tag, its attributes set by name), bindings (a property found by either name), tweening, the
// selector and accessibility. What an inspector reads of a member rides in the same records: a
// display name, a description, a range and when it shows, and what a value is beyond its type,
// which is an enum's cases, a value struct's fields, or a list's elements.
//
// WHERE THE GENERATION WENT. In the Beef, [GuiReflect] was an IComptimeTypeApply attribute: it ran
// in the compiler and emitted each type's table from the declaration, so the two could not drift
// and nothing was reflected at run time. C# has no comptime, so the same job is done by a Roslyn
// source generator in Diligent.Core.Generators, beside ReflectCatalogGenerator, which already does
// it for Core's own [Reflect] types. The reason is the same one that generator gives: the player
// is NativeAOT, the trimmer removes what no code names, and generated code is code like any other,
// so the trimmer keeps what it names where Assembly.GetTypes would answer with the survivors.
// A generator sees only its own project's syntax, so each project that declares [GuiReflect] types
// gets its own generated tables; a type's chain to the nearest reflected base still crosses
// assemblies, that base's table being a public static.
//
// WHAT THE RECORDS LOOK LIKE NOW. The Beef built a table by mutation: GuiTypeInfo kept a private
// Add, GuiMemberInfo a protected Describe and SetRange, and the generated code reached them
// through [System.Friend]. C# has no friend access, and the generated code for Toolkit or Docking
// is in another assembly, so a mutating builder would have to be public and the records would be
// writable by anyone. They are IMMUTABLE instead, built by constructor, which is Core's
// TypeDescriptor pattern for exactly this and is also the right shape for a table that many
// threads read. The generator emits one constructor call per type with its properties as a
// collection expression, which is the same information in one expression rather than a statement
// per property.

/// What a reflected property is to the GUI beyond its name.
[Flags]
public enum GuiPropertyFlags : byte
{
    None = 0,

    /// Its text is a translation key's (`@key` in markup binds it to the string table).
    Translatable = 1,

    /// A binding to it writes back (`value="{{volume}}"` on a slider moves `volume`).
    TwoWay = 2,

    /// An enum read as flags: any of its cases' bits, rather than one of them.
    BitFlags = 4,

    /// A colour whose alpha an inspector does not edit.
    NoAlpha = 8,

    /// A Float4 that is an HDR colour: sRGB rgb, with a linear intensity in w.
    HdrColor = 16,

    /// A Float4 that is a colour, which is how a runtime keeps its tints: one colour, as a Color
    /// is, its alpha hidden with NoAlpha.
    Color = 32,
}

/// Marks a property the GUI reflects: by its CSS name where it has one (`[GuiProperty("page")]`),
/// and for bindings and markup by its own name either way. On a public field of a struct it makes
/// the struct a value group of its marked fields.
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class GuiPropertyAttribute : Attribute
{
    /// `css`: the kebab-case name a sheet sets it by, empty when a sheet does not. `access`: what
    /// accessibility reports it as (a slider's value as its value), empty when nothing.
    public GuiPropertyAttribute(string css = "", GuiPropertyFlags flags = GuiPropertyFlags.None,
        string access = "")
    {
        Css = css;
        Flags = flags;
        Access = access;
    }

    public string Css { get; }

    public GuiPropertyFlags Flags { get; }

    public string Access { get; }
}

/// What a list member holds beyond its element type, beside [GuiProperty]: the most elements it
/// takes (0: no limit), and for a list of objects the types an add makes, by name and comma
/// separated (`[GuiList(0, "BloomEffect, VignetteEffect")]`). Each of those is a [GuiReflect] type
/// with a creator, its name resolved where the reflected class holding the list is declared.
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class GuiListAttribute : Attribute
{
    public GuiListAttribute(int maxCount, string types = "")
    {
        MaxCount = maxCount;
        Types = types;
    }

    public int MaxCount { get; }

    public string Types { get; }
}

/// What a Guid member is the id of, beside [GuiProperty]: the type it points at, by name
/// (`[GuiReference("Mesh")]`), resolved where the reflected type holding it is declared, so a name
/// no type has fails the build. An inspector offers what can fill it.
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class GuiReferenceAttribute : Attribute
{
    public GuiReferenceAttribute(string typeName)
    {
        TypeName = typeName;
    }

    public string TypeName { get; }
}

/// Marks a type the GUI reflects: the generator emits its table from the [GuiProperty] properties
/// it declares, chained to the nearest reflected base's, and an override of GuiType where an
/// ancestor declares one.
///
/// A plain marker here, where the Beef's did the generating itself.
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class GuiReflectAttribute : Attribute
{
    /// `creator`: markup may build one by its tag, it having a public constructor taking nothing.
    /// `tag`: the element name markup builds it by (empty: the type's own name).
    public GuiReflectAttribute(bool creator = false, string tag = "")
    {
        Creator = creator;
        Tag = tag;
    }

    public bool Creator { get; }

    public string Tag { get; }
}

// The thunks a table holds. They are named delegates rather than Func and Action: these are the
// signatures the generated code is written against and the inspector calls, and
// `GuiListSetAt` says what it is where `Func<object, int, object?, bool>` says only its shape.
// A value is an `object?` throughout, where the Beef had System.Variant: a boxed value or a
// reference, with none of the Beef's ownership, since the collector frees what nothing holds.

/// Reads a property from an instance of the type it belongs to, or one derived.
public delegate object? GuiPropertyGetter(object target);

/// Writes a property, converting the value to its type first; false when it cannot be.
public delegate bool GuiPropertySetter(object target, object? value);

/// Reads a field of a value struct out of a boxed copy of that struct.
public delegate object? GuiFieldGetter(object data);

/// Writes a field into a boxed copy of a value struct, replacing the box with the changed struct.
///
/// The Beef took a `void*` at the reader's own copy and wrote through it. Unboxing in C# copies,
/// so a setter that took the box by value would set a field on a copy and throw the result away;
/// taking it by reference and putting the changed struct back is the same operation with the
/// copying made explicit. Either way the reader writes the whole struct back through the
/// property's own setter afterwards, which is what the Beef's comment described.
public delegate bool GuiFieldSetter(ref object data, object? value);

public delegate int GuiListCount(object list);

public delegate object? GuiListGetAt(object list, int index);

public delegate bool GuiListSetAt(object list, int index, object? value);

public delegate bool GuiListInsert(object list, int index);

public delegate bool GuiListInsertObject(object list, int index, object made);

public delegate void GuiListRemoveAt(object list, int index);

public delegate void GuiListMove(object list, int from, int to);

/// A reflected type's table, named so the generated code can refer to a base's by it.
public delegate GuiTypeInfo? GuiTableOf();

/// What an inspector reads of a member beyond its name and type, all of it optional. One record
/// rather than eight constructor parameters, because most members carry none of it and the
/// generated code then writes nothing.
public readonly struct GuiMemberMarks : IEquatable<GuiMemberMarks>
{
    // Backing fields with coalescing readers, because `default(GuiMemberMarks)` runs no
    // constructor: a member that carries no marks at all is spelt `default` by the generated code
    // and by every caller below, and its three strings have to read as empty rather than as null.
    private readonly string? m_displayName;
    private readonly string? m_description;
    private readonly string? m_visibleWhen;

    public GuiMemberMarks(string? displayName = null, string? description = null,
        string? visibleWhen = null, bool hasRange = false, float min = 0.0f, float max = 0.0f,
        float step = 0.0f, Type? referenceType = null)
    {
        m_displayName = displayName;
        m_description = description;
        m_visibleWhen = visibleWhen;
        HasRange = hasRange;
        Min = min;
        Max = max;
        Step = step;
        ReferenceType = referenceType;
    }

    /// Its [DisplayName]; empty: none, and a reader makes one from its name.
    public string DisplayName => m_displayName ?? string.Empty;

    /// Its [Description]; empty: none.
    public string Description => m_description ?? string.Empty;

    /// Its [VisibleWhen] ("Kind=1", naming a sibling); empty: always shown.
    public string VisibleWhen => m_visibleWhen ?? string.Empty;

    /// Whether it carries a [Range]. Its bounds and step are 0 for the reader's own.
    public bool HasRange { get; }

    public float Min { get; }

    public float Max { get; }

    public float Step { get; }

    /// What a Guid member is the id of ([GuiReference]); null when it says not.
    public Type? ReferenceType { get; }

    public bool Equals(GuiMemberMarks other) =>
        string.Equals(DisplayName, other.DisplayName, StringComparison.Ordinal)
        && string.Equals(Description, other.Description, StringComparison.Ordinal)
        && string.Equals(VisibleWhen, other.VisibleWhen, StringComparison.Ordinal)
        && (HasRange == other.HasRange) && (Min == other.Min) && (Max == other.Max)
        && (Step == other.Step) && (ReferenceType == other.ReferenceType);

    public override bool Equals(object? obj) => (obj is GuiMemberMarks other) && Equals(other);

    public override int GetHashCode() => HashCode.Combine(DisplayName, Description, VisibleWhen,
        HasRange, Min, Max, Step, ReferenceType);

    public static bool operator ==(GuiMemberMarks a, GuiMemberMarks b) => a.Equals(b);

    public static bool operator !=(GuiMemberMarks a, GuiMemberMarks b) => !a.Equals(b);
}

/// A reflected member, a type's property or a value struct's field: its name, its value's type and
/// flags, what an inspector reads of it, and what its value is beyond its type.
public abstract class GuiMemberInfo
{
    protected GuiMemberInfo(string name, Type valueType, GuiPropertyFlags flags,
        GuiMemberMarks marks, GuiValueInfo? value)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(valueType);

        Name = name;
        ValueType = valueType;
        Flags = flags;
        Marks = marks;
        Value = value;
    }

    /// Its declared name (`Page`).
    public string Name { get; }

    public Type ValueType { get; }

    public GuiPropertyFlags Flags { get; }

    /// What an inspector reads of it.
    public GuiMemberMarks Marks { get; }

    /// What its value is beyond its type; null when it is only its type.
    public GuiValueInfo? Value { get; }

    public bool IsTranslatable => (Flags & GuiPropertyFlags.Translatable) != 0;

    public bool IsTwoWay => (Flags & GuiPropertyFlags.TwoWay) != 0;
}

/// One reflected property: its names, its type, its flags, and how to read and write it.
public sealed class GuiPropertyInfo : GuiMemberInfo
{
    private readonly GuiPropertyGetter m_get;
    private readonly GuiPropertySetter? m_set;

    public GuiPropertyInfo(string name, string css, Type valueType, GuiPropertyFlags flags,
        string access, GuiPropertyGetter get, GuiPropertySetter? set = null,
        GuiMemberMarks marks = default, GuiValueInfo? value = null)
        : base(name, valueType, flags, marks, value)
    {
        ArgumentNullException.ThrowIfNull(css);
        ArgumentNullException.ThrowIfNull(access);
        ArgumentNullException.ThrowIfNull(get);

        Css = css;
        Access = access;
        m_get = get;
        m_set = set;
    }

    /// The kebab-case name a sheet sets it by; empty when a sheet does not.
    public string Css { get; }

    /// What accessibility reports it as; empty when nothing.
    public string Access { get; }

    public bool CanWrite => m_set != null;

    /// Whether `name` names it: its CSS name exactly, or its own name in any case, so that
    /// markup's `maxLength` and a binding's `MaxLength` both find it.
    public bool Matches(ReadOnlySpan<char> name) =>
        ((Css.Length != 0) && name.Equals(Css, StringComparison.Ordinal))
        || name.Equals(Name, StringComparison.OrdinalIgnoreCase);

    /// Its value on `target`, an instance of the type it belongs to or one derived.
    public object? Get(object target)
    {
        ArgumentNullException.ThrowIfNull(target);

        return m_get(target);
    }

    /// Writes `value`, converted to its type first; false when it cannot be, which is a read only
    /// property or a value that does not convert.
    public bool Set(object target, object? value)
    {
        ArgumentNullException.ThrowIfNull(target);

        return (m_set != null) && m_set(target, value);
    }
}

/// One field of a value struct, read and written through a boxed copy of the struct, which
/// whatever holds the struct writes back whole afterwards.
public sealed class GuiFieldInfo : GuiMemberInfo
{
    private readonly GuiFieldGetter m_get;
    private readonly GuiFieldSetter? m_set;

    public GuiFieldInfo(string name, Type valueType, GuiPropertyFlags flags, GuiFieldGetter get,
        GuiFieldSetter? set = null, GuiMemberMarks marks = default, GuiValueInfo? value = null)
        : base(name, valueType, flags, marks, value)
    {
        ArgumentNullException.ThrowIfNull(get);

        m_get = get;
        m_set = set;
    }

    /// False for an object the struct holds, such as a list, which is changed in place and never
    /// replaced.
    public bool CanWrite => m_set != null;

    /// Its value in the struct boxed in `data`.
    public object? Get(object data)
    {
        ArgumentNullException.ThrowIfNull(data);

        return m_get(data);
    }

    /// Writes `value`, converted to its type, into the struct boxed in `data`, replacing the box
    /// with the changed struct; false when it cannot be.
    public bool TrySet(ref object data, object? value)
    {
        ArgumentNullException.ThrowIfNull(data);

        return (m_set != null) && m_set(ref data, value);
    }
}

/// An enum's case, by its declared name.
public sealed class GuiEnumCase
{
    public GuiEnumCase(string name, long value)
    {
        ArgumentNullException.ThrowIfNull(name);

        Name = name;
        Value = value;
    }

    public string Name { get; }

    public long Value { get; }
}

/// What a reflected value is beyond its type: an enum's cases, a value struct's fields, or a
/// list's elements.
public sealed class GuiValueInfo
{
    private readonly GuiEnumCase[] m_cases;
    private readonly GuiFieldInfo[] m_fields;

    public GuiValueInfo(Type type, GuiEnumCase[]? cases = null, GuiFieldInfo[]? fields = null,
        GuiListInfo? list = null)
    {
        ArgumentNullException.ThrowIfNull(type);

        Type = type;
        m_cases = cases ?? [];
        m_fields = fields ?? [];
        ListInfo = list;
    }

    public Type Type { get; }

    /// An enum's cases, in their declared order.
    public IReadOnlyList<GuiEnumCase> Cases => m_cases;

    /// A value struct's [GuiProperty] fields, in their declared order.
    public IReadOnlyList<GuiFieldInfo> Fields => m_fields;

    /// A list's elements; null for anything else.
    public GuiListInfo? ListInfo { get; }

    public bool IsStruct => m_fields.Length != 0;

    /// The field `name` names, in any case; null when none does.
    public GuiFieldInfo? FindField(ReadOnlySpan<char> name)
    {
        foreach (GuiFieldInfo field in m_fields)
        {
            if (name.Equals(field.Name, StringComparison.OrdinalIgnoreCase))
            {
                return field;
            }
        }

        return null;
    }
}

/// A list member's elements: its count, each read and written by index, and one made, removed or
/// moved, all through typed thunks over the list. A list of values makes its type's default; a
/// list of objects takes an object an add made, of the types it names, each a [GuiReflect] type
/// with a creator.
///
/// The Beef's ReleaseElement is gone with the rest of the ownership: an element a list lets go of
/// is collected when nothing holds it, where the Beef had to release a counted one and delete any
/// other.
public sealed class GuiListInfo
{
    private readonly GuiTableOf[] m_types;
    private readonly GuiTableOf? m_elementTable;
    private readonly GuiListCount m_count;
    private readonly GuiListGetAt m_getAt;
    private readonly GuiListSetAt? m_setAt;
    private readonly GuiListInsert? m_insert;
    private readonly GuiListInsertObject? m_insertObject;
    private readonly GuiListRemoveAt m_removeAt;
    private readonly GuiListMove m_move;

    public GuiListInfo(Type elementType, int maxCount, GuiListCount count, GuiListGetAt getAt,
        GuiListRemoveAt removeAt, GuiListMove move, GuiListSetAt? setAt = null,
        GuiListInsert? insert = null, GuiListInsertObject? insertObject = null,
        GuiValueInfo? element = null, GuiTableOf? elementTable = null, GuiTableOf[]? types = null)
    {
        ArgumentNullException.ThrowIfNull(elementType);
        ArgumentNullException.ThrowIfNull(count);
        ArgumentNullException.ThrowIfNull(getAt);
        ArgumentNullException.ThrowIfNull(removeAt);
        ArgumentNullException.ThrowIfNull(move);

        ElementType = elementType;
        MaxCount = maxCount;
        Element = element;
        m_count = count;
        m_getAt = getAt;
        m_removeAt = removeAt;
        m_move = move;
        m_setAt = setAt;
        m_insert = insert;
        m_insertObject = insertObject;
        m_elementTable = elementTable;
        m_types = types ?? [];
    }

    public Type ElementType { get; }

    /// The most elements it takes; 0: no limit.
    public int MaxCount { get; }

    /// Whether its elements are objects of their own, each a group of its table.
    public bool HoldsObjects => !ElementType.IsValueType;

    /// What an element is beyond its type; null when it is only its type.
    public GuiValueInfo? Element { get; }

    /// Its element type's table, for a list of [GuiReflect] objects; null otherwise.
    public GuiTypeInfo? ElementTable => m_elementTable?.Invoke();

    /// The tables of the types an add makes, those named by [GuiList], appended to `outTypes`.
    public void GetTypes(List<GuiTypeInfo> outTypes)
    {
        ArgumentNullException.ThrowIfNull(outTypes);

        foreach (GuiTableOf table in m_types)
        {
            GuiTypeInfo? made = table();
            if (made != null)
            {
                outTypes.Add(made);
            }
        }
    }

    public int Count(object list)
    {
        ArgumentNullException.ThrowIfNull(list);

        return m_count(list);
    }

    /// Whether it holds as many as it takes.
    public bool IsFull(object list) => (MaxCount > 0) && (Count(list) >= MaxCount);

    /// Element `index`: a value by value, an object by reference.
    public object? GetAt(object list, int index)
    {
        ArgumentNullException.ThrowIfNull(list);

        return m_getAt(list, index);
    }

    /// Writes element `index`, which is a value, an object never being replaced; false when it
    /// cannot be.
    public bool SetAt(object list, int index, object? value)
    {
        ArgumentNullException.ThrowIfNull(list);

        return (m_setAt != null) && m_setAt(list, index, value);
    }

    /// A value list's default element made at `index`; false for a list of objects, or a full one.
    public bool Insert(object list, int index) =>
        (m_insert != null) && !IsFull(list) && m_insert(list, index);

    /// `made`, an object an add made, put at `index`; false when it is not of the list's type or
    /// the list is full.
    public bool InsertObject(object list, int index, object made)
    {
        ArgumentNullException.ThrowIfNull(made);

        return (m_insertObject != null) && !IsFull(list) && m_insertObject(list, index, made);
    }

    public void RemoveAt(object list, int index)
    {
        ArgumentNullException.ThrowIfNull(list);

        m_removeAt(list, index);
    }

    /// Moves element `from` to `to`, which is its place after the move.
    public void Move(object list, int from, int to)
    {
        ArgumentNullException.ThrowIfNull(list);

        m_move(list, from, to);
    }
}

/// A reflected type's table: its own properties, then its base's.
public sealed class GuiTypeInfo
{
    private readonly GuiPropertyInfo[] m_properties;
    private readonly Func<object>? m_create;

    public GuiTypeInfo(Type type, string tag, GuiTypeInfo? baseInfo,
        GuiPropertyInfo[]? properties = null, Func<object>? create = null,
        string? displayName = null)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(tag);

        Type = type;
        Tag = tag;
        Base = baseInfo;
        m_properties = properties ?? [];
        m_create = create;
        DisplayName = displayName ?? string.Empty;
    }

    public Type Type { get; }

    /// The element name markup builds it by.
    public string Tag { get; }

    /// Its [DisplayName], which is what an add of it is called; empty: none.
    public string DisplayName { get; }

    /// The nearest reflected base's table, or null.
    public GuiTypeInfo? Base { get; }

    /// The properties this type declares, not its base's.
    public IReadOnlyList<GuiPropertyInfo> OwnProperties => m_properties;

    /// Whether markup may build one by its tag.
    public bool CanCreate => m_create != null;

    /// A new instance, for markup; null when the type has no creator.
    public object? Create() => m_create?.Invoke();

    /// The property `name` names, its CSS name or its own in any case, this type's first and then
    /// its bases'; null when none does.
    public GuiPropertyInfo? Find(ReadOnlySpan<char> name)
    {
        for (GuiTypeInfo? walk = this; walk != null; walk = walk.Base)
        {
            foreach (GuiPropertyInfo property in walk.m_properties)
            {
                if (property.Matches(name))
                {
                    return property;
                }
            }
        }

        return null;
    }

    /// The property a sheet sets by `css`, this type's first; null when none.
    public GuiPropertyInfo? FindCss(ReadOnlySpan<char> css)
    {
        for (GuiTypeInfo? walk = this; walk != null; walk = walk.Base)
        {
            foreach (GuiPropertyInfo property in walk.m_properties)
            {
                if ((property.Css.Length != 0) && css.Equals(property.Css, StringComparison.Ordinal))
                {
                    return property;
                }
            }
        }

        return null;
    }

    /// Whether this is `other` or derived from it.
    public bool Is(GuiTypeInfo other)
    {
        for (GuiTypeInfo? walk = this; walk != null; walk = walk.Base)
        {
            if (ReferenceEquals(walk, other))
            {
                return true;
            }
        }

        return false;
    }
}
