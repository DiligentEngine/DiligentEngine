using System;
using Diligent.Core;
using Diligent.Core.Reflection;

namespace Diligent.Resource;

/// Marks a struct as a reference that is an identity alone: an asset named by its guid that
/// nothing binds or loads through a resource manager (a scene, which a level loads whole). Its
/// `Id` field is the guid; Target is the asset type it names, what a picker offers.
///
/// It implements IReferenceId, through which tooling reads and writes it as it does a
/// Ref&lt;T&gt; (an inspector's picker, an agent's component_set); a pruned export follows it
/// through a component's generated walk;
/// a binder that binds each Ref&lt;T&gt; passes it by, since it is no Ref&lt;T&gt;.
///
/// [NeedsAccessors], so a struct carrying it has its attributes registered (TypeAttributeTable), and
/// tooling finds its target without reflection.
[AttributeUsage(AttributeTargets.Struct, Inherited = false, AllowMultiple = false)]
[NeedsAccessors]
public sealed class IdReferenceAttribute : Attribute
{
    public IdReferenceAttribute(Type target) => Target = target;

    public Type Target { get; }
}

/// A reference-shaped value, a Ref&lt;T&gt; whatever T or an id reference ([IdReference]): its
/// identity is a Guid, and generic tooling (an agent's entity_inspect and component_set) reads
/// and writes THAT instead of the value, through IReferenceId, never naming T.
///
/// The Beef took a type and the ADDRESS of the value, as a component field is reached inside a
/// pool. C# reflection has no such address, so these take the value BOXED and mutate the box: a
/// caller reads the field into an object, calls Assign, and writes the box back. The caller has
/// to write it back either way, since a component field holds a copy of the struct.
///
/// It read the Id field and called the bind methods BY NAME, which trimming and NativeAOT cannot
/// see; every reference type implements IReferenceId instead. An id reference's [IdReference] is
/// read from its generated registration (TypeAttributeTable), not off the type.
public static class ReferenceShape
{
    public static bool Is(Type type) => IsBound(type) || IsIdReference(type);

    /// A Ref&lt;T&gt;: a reference a resource manager binds.
    public static bool IsBound(Type? type) =>
        type is not null && type.IsGenericType
            && type.GetGenericTypeDefinition() == typeof(Ref<>);

    /// An identity alone ([IdReference]): nothing binds it.
    public static bool IsIdReference(Type? type) =>
        type is not null && type.IsValueType
            && TypeAttributeTable.Get<IdReferenceAttribute>(type) is not null;

    /// The type the reference points at: T for a Ref&lt;T&gt;, the runtime type the resource
    /// manager keys its factories with; an id reference's declared target, the asset type it
    /// names. What a schema or a picker needs to say WHAT kind of thing the guid names, without
    /// naming the reference type. Null for a type that is no reference.
    public static Type? Target(Type? type)
    {
        if (IsBound(type))
        {
            return type!.GetGenericArguments()[0];
        }

        if (type is not null && type.IsValueType)
        {
            IdReferenceAttribute? attribute = TypeAttributeTable.Get<IdReferenceAttribute>(type);
            if (attribute is not null)
            {
                return attribute.Target;
            }
        }

        return null;
    }

    /// The identity inside a boxed reference.
    public static Result<Guid> Id(object? reference) =>
        (reference is IReferenceId shaped)
            ? Result<Guid>.Ok(shaped.ReferenceId)
            : Result<Guid>.Fail(ErrorCode.InvalidArgument);

    /// Points the boxed reference at an id, then binds it through a manager, or, with no manager,
    /// drops the stale binding so the next resolve binds the new id. An id reference takes the id
    /// alone.
    ///
    /// The BOX is what changes, so the caller writes it back where it came from.
    public static Result Assign(object? reference, Guid id, ResourceManager? resources)
    {
        if (reference is not IReferenceId shaped)
        {
            return ErrorCode.InvalidArgument;
        }

        shaped.Point(id, resources);
        return Result.Ok;
    }
}
