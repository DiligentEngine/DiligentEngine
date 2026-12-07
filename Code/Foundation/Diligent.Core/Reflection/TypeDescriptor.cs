using System.Collections.Generic;

namespace Diligent.Core.Reflection;

/// One data member of a reflected type, or one parameter of one of its methods.
public sealed class MemberDescriptor
{
    public MemberDescriptor(string name, string typeName)
    {
        Name = name;
        TypeName = typeName;
    }

    public string Name { get; }

    /// The member's type AS AN AGENT WOULD WRITE IT: `int`, `string`, `Float3`, `List&lt;int&gt;`.
    ///
    /// The Beef emitted the runtime's own spelling, so its tools reported `int32`. These names
    /// come from the compiler's own minimally qualified display form, because whoever reads them
    /// is about to write C#.
    public string TypeName { get; }
}

/// One method of a reflected type.
public sealed class MethodDescriptor
{
    private readonly MemberDescriptor[] m_parameters;

    public MethodDescriptor(string name, string returns, MemberDescriptor[] parameters)
    {
        Name = name;
        Returns = returns;
        m_parameters = parameters;
    }

    public string Name { get; }

    /// "void" where there is no return type, spelled out rather than omitted so a reader never
    /// has to infer it.
    public string Returns { get; }

    public IReadOnlyList<MemberDescriptor> Parameters => m_parameters;
}

/// One case of a reflected enum.
///
/// The VALUE matters as much as the name: an agent writing a scene edit emits the number.
public sealed class EnumValueDescriptor
{
    public EnumValueDescriptor(string name, long value)
    {
        Name = name;
        Value = value;
    }

    public string Name { get; }

    public long Value { get; }
}

/// What the engine knows about one reflected type, without reflecting.
///
/// Every field here is a plain string or number the generator wrote at compile time. Nothing in
/// it consults the runtime's metadata, which is the whole point: the player is NativeAOT, where
/// the type a name refers to may have been trimmed away and asking for it either fails or, worse,
/// answers with whatever survived.
public sealed class TypeDescriptor
{
    private readonly MemberDescriptor[] m_properties;
    private readonly MethodDescriptor[] m_methods;
    private readonly EnumValueDescriptor[] m_enumValues;

    public TypeDescriptor(string name, string namespaceName, string? baseName,
        MemberDescriptor[] properties, MethodDescriptor[] methods,
        EnumValueDescriptor[] enumValues)
    {
        Name = name;
        Namespace = namespaceName;
        BaseName = baseName;
        m_properties = properties;
        m_methods = methods;
        m_enumValues = enumValues;
    }

    /// The unqualified name, the generic arity marker dropped: `List`, not `List`1`.
    public string Name { get; }

    public string Namespace { get; }

    /// The base type's unqualified name, or null when it has none worth reporting. Object and
    /// ValueType are left out: everything derives from one of them, so saying so tells a reader
    /// nothing.
    public string? BaseName { get; }

    /// The type's public data members: in C# its FIELDS AND PROPERTIES both.
    ///
    /// The Beef carried fields alone and kept this generic name because "a field is the
    /// reflection of a data member". In C# a type's data members are both, so the name is now
    /// literally accurate rather than a kindness.
    public IReadOnlyList<MemberDescriptor> Properties => m_properties;

    public IReadOnlyList<MethodDescriptor> Methods => m_methods;

    /// The cases, for an enum; empty for anything else.
    public IReadOnlyList<EnumValueDescriptor> EnumValues => m_enumValues;

    public bool IsEnum => m_enumValues.Length != 0;

    /// The fully qualified name, which is what tells two types of the same name apart.
    public string FullName =>
        (Namespace.Length == 0) ? Name : string.Concat(Namespace, ".", Name);
}
