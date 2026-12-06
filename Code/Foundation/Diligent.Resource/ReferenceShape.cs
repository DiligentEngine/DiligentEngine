using System;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Diligent.Core;

namespace Diligent.Resource;

/// Marks a struct as a reference that is an identity alone: an asset named by its guid that
/// nothing binds or loads through a resource manager (a scene, which a level loads whole). Its
/// `Id` field is the guid; Target is the asset type it names, what a picker offers.
///
/// Tooling reads and writes it through ReferenceShape as it does a Ref&lt;T&gt; (an inspector's
/// picker, an agent's component_set), and a pruned export follows it from a reflected component;
/// a binder that binds each Ref&lt;T&gt; passes it by, since it is no Ref&lt;T&gt;.
[AttributeUsage(AttributeTargets.Struct, Inherited = false, AllowMultiple = false)]
public sealed class IdReferenceAttribute : Attribute
{
    public IdReferenceAttribute(Type target) => Target = target;

    public Type Target { get; }
}

/// A reference-shaped value, a Ref&lt;T&gt; whatever T or an id reference ([IdReference]): its
/// identity is a Guid, and generic tooling (an agent's entity_inspect and component_set) reads
/// and writes THAT instead of the value, through run time reflection, never naming T.
///
/// The Beef took a type and the ADDRESS of the value, as a component field is reached inside a
/// pool. C# reflection has no such address, so these take the value BOXED and mutate the box: a
/// caller reads the field into an object, calls Assign, and writes the box back. The caller has
/// to write it back either way, since a component field holds a copy of the struct.
///
/// Reading a field by NAME off a type nothing names statically is what trimming and NativeAOT
/// cannot see, so the three calls that do it say so: a host that publishes AOT and keeps these
/// paths roots the reference types it uses. The lasting answer is a generator, as Core's
/// [Serialized] bodies already are; see PORT_STATUS, open question 6.
public static class ReferenceShape
{
    [RequiresUnreferencedCode("Reads [IdReference] off a type by reflection.")]
    public static bool Is(Type type) => IsBound(type) || IsIdReference(type);

    /// A Ref&lt;T&gt;: a reference a resource manager binds.
    public static bool IsBound(Type? type) =>
        type is not null && type.IsGenericType
            && type.GetGenericTypeDefinition() == typeof(Ref<>);

    /// An identity alone ([IdReference]): nothing binds it.
    [RequiresUnreferencedCode("Reads [IdReference] off a type by reflection.")]
    public static bool IsIdReference(Type? type) =>
        type is not null && type.IsValueType
            && type.GetCustomAttribute<IdReferenceAttribute>() is not null;

    /// The type the reference points at: T for a Ref&lt;T&gt;, the runtime type the resource
    /// manager keys its factories with; an id reference's declared target, the asset type it
    /// names. What a schema or a picker needs to say WHAT kind of thing the guid names, without
    /// naming the reference type. Null for a type that is no reference.
    [RequiresUnreferencedCode("Reads [IdReference] off a type by reflection.")]
    public static Type? Target(Type? type)
    {
        if (IsBound(type))
        {
            return type!.GetGenericArguments()[0];
        }

        if (type is not null && type.IsValueType)
        {
            IdReferenceAttribute? attribute = type.GetCustomAttribute<IdReferenceAttribute>();
            if (attribute is not null)
            {
                return attribute.Target;
            }
        }

        return null;
    }

    /// The identity inside a boxed reference.
    [RequiresUnreferencedCode("Reads the Id field by name.")]
    public static Result<Guid> Id(object? reference)
    {
        if (reference is null || !Is(reference.GetType()))
        {
            return Result<Guid>.Fail(ErrorCode.InvalidArgument);
        }

        FieldInfo? field = reference.GetType().GetField("Id");
        if (field is null || field.GetValue(reference) is not Guid id)
        {
            return Result<Guid>.Fail(ErrorCode.NotFound);
        }

        return Result<Guid>.Ok(id);
    }

    /// Points the boxed reference at an id, then binds it through a manager (Rebind), or, with no
    /// manager, drops the stale binding so the next resolve binds the new id (ClearBinding). An
    /// id reference takes the id alone.
    ///
    /// The BOX is what changes, so the caller writes it back where it came from.
    [RequiresUnreferencedCode("Reads the Id field and the bind methods by name.")]
    public static Result Assign(object? reference, Guid id, ResourceManager? resources)
    {
        if (reference is null || !Is(reference.GetType()))
        {
            return ErrorCode.InvalidArgument;
        }

        Type type = reference.GetType();

        FieldInfo? field = type.GetField("Id");
        if (field is null)
        {
            return ErrorCode.NotFound;
        }

        field.SetValue(reference, id);

        if (!IsBound(type))
        {
            return Result.Ok;
        }

        string name = resources is not null ? "Rebind" : "ClearBinding";
        MethodInfo? method = resources is not null
            ? type.GetMethod(name, [typeof(ResourceManager)])
            : type.GetMethod(name, Type.EmptyTypes);

        if (method is null)
        {
            return ErrorCode.NotFound;
        }

        _ = method.Invoke(reference, resources is not null ? [resources] : null);
        return Result.Ok;
    }
}
