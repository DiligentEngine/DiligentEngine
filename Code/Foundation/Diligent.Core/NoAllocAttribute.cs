using System;

namespace Diligent.Core;

/// This body must not allocate on the managed heap, and an analyzer holds it to that.
///
/// It is the C# answer to Raptor's allocator discipline, which the C++ enforces by threading the
/// owner's allocator and pinning every reference to the ambient default in a list. Neither half
/// of that transfers: C# has no ambient allocator to name, `new` of a struct costs nothing while
/// `new` of a class costs a heap block, and the expensive allocations are the invisible ones, a
/// box, a closure, an interpolated string, a LINQ enumerator. There is no token to grep for, so
/// the rule is carried by this attribute and checked by reading the body.
///
/// Put it on the paths where an allocation is a frame hitch or a leak of pressure into a loop
/// that runs per entity, per frame or per job, and nowhere else. It is a claim about the body, so
/// it belongs where someone would otherwise have to take the claim on trust.
///
/// What the analyzer sees is the body's OWN allocations, not its callees'. A call into unmarked
/// code is not reported, because that would mean reporting most of the framework and the warning
/// would be ignored within a day. Marking the callee is how the guarantee extends.
///
/// On a type it covers every member the type declares, which is how a whole hot helper is marked
/// at once. On a single member it covers that member, including a property's accessors.
[AttributeUsage(
    AttributeTargets.Method | AttributeTargets.Constructor | AttributeTargets.Property
        | AttributeTargets.Class | AttributeTargets.Struct,
    Inherited = false,
    AllowMultiple = false)]
public sealed class NoAllocAttribute : Attribute
{
}
