using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Diligent.Core.Reflection;

/// What a reference walk is told of each reference it meets, by the reference's id, which it may
/// change: a resource reference (a Ref&lt;T&gt;), an entity reference (an EntityRef), and an id
/// reference ([IdReference], an asset named by its guid that nothing binds: a SceneRef). Each is
/// named by its guid alone, so this module needs none of the types.
public interface IReferenceVisitor
{
    void Resource(ref Guid id);

    void Entity(ref Guid id);

    void IdReference(ref Guid id);
}

/// A generated walk over one type's references: its own fields, the structs they hold and the
/// elements of its lists, each id passed by reference so a visitor can change it in place.
public delegate void ReferenceWalker<T>(ref T value, IReferenceVisitor visitor);

/// Says that an assembly registers a reference walker for a type. The generator writes one per
/// walked type, and reads them off the assemblies a project references, so a project walks into
/// another assembly's struct exactly when that assembly walks it, private fields included.
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true, Inherited = false)]
public sealed class ReferenceWalkedAttribute : Attribute
{
    public ReferenceWalkedAttribute(Type type) => Type = type;

    public Type Type { get; }
}

/// The reference walks every project's generated code registers (ReferenceWalkGenerator), and
/// the calls that run them.
///
/// GENERATED RATHER THAN REFLECTED, because the player is NativeAOT, where the trimmer strips the
/// field metadata a reflected walk reads: the walk then finds no fields and says nothing, and a
/// prefab instance's references stay the template's. Generated code names each field, so the
/// trimmer keeps what it reads, private fields included (through UnsafeAccessor).
///
/// Registered from each assembly's module initializer, which runs before any of its types is
/// used: at startup under NativeAOT, as the assembly loads under the JIT, a project's code in the
/// editor among them. A type with no walker registered holds no references, and walking it does
/// nothing.
public static class ReferenceWalk
{
    // WEAK IN ITS KEYS: a type of a project's own code, loaded into a collectible context, is let
    // go of with that context.
    private static readonly ConditionalWeakTable<Type, Action<object, IReferenceVisitor>> Objects =
        new();

    /// Registers a struct's walker; the generated module initializers call this. Walked in its
    /// box by WalkObject, so the change is the box's, and a caller writes the box back.
    public static void RegisterStruct<T>(ReferenceWalker<T> walker)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(walker);
        Walkers<T>.Walker = walker;
        Objects.AddOrUpdate(typeof(T),
            (value, visitor) => walker(ref Unsafe.Unbox<T>(value), visitor));
    }

    /// Registers a class's walker, as RegisterStruct does a struct's.
    public static void RegisterClass<T>(ReferenceWalker<T> walker)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(walker);
        Walkers<T>.Walker = walker;
        Objects.AddOrUpdate(typeof(T), (value, visitor) =>
        {
            T typed = (T)value;
            walker(ref typed, visitor);
        });
    }

    /// Whether T has a walker of its own (a type that holds no references has none).
    public static bool Has<T>() => Walkers<T>.Walker is not null;

    /// Walks a value of T as T: a struct in place, an object (a null one does nothing) by its
    /// declared type's walker.
    public static void Walk<T>(ref T value, IReferenceVisitor visitor)
    {
        ReferenceWalker<T>? walker = Walkers<T>.Walker;
        if ((walker is not null) && (value is not null))
        {
            walker(ref value, visitor);
        }
    }

    /// Walks an object by what it IS: its runtime type's walker, else the nearest base type's
    /// that has one. A boxed struct is walked in its box. Null does nothing.
    public static void WalkObject(object? value, IReferenceVisitor visitor)
    {
        if (value is null)
        {
            return;
        }

        for (Type? type = value.GetType(); type is not null; type = type.BaseType)
        {
            if (Objects.TryGetValue(type, out Action<object, IReferenceVisitor>? walker))
            {
                walker(value, visitor);
                return;
            }
        }
    }

    /// Walks every element of a list of structs, each written back.
    public static void WalkList<T>(List<T>? list, IReferenceVisitor visitor)
        where T : struct
    {
        ReferenceWalker<T>? walker = Walkers<T>.Walker;
        if ((list is null) || (walker is null))
        {
            return;
        }

        for (int i = 0; i < list.Count; i++)
        {
            T element = list[i];
            walker(ref element, visitor);
            list[i] = element;
        }
    }

    /// Walks every element of a list of objects by what each one is.
    public static void WalkObjects<T>(List<T>? list, IReferenceVisitor visitor)
        where T : class?
    {
        if (list is null)
        {
            return;
        }

        for (int i = 0; i < list.Count; i++)
        {
            WalkObject(list[i], visitor);
        }
    }

    private static class Walkers<T>
    {
        public static ReferenceWalker<T>? Walker;
    }
}
