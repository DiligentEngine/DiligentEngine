using System;

namespace Diligent.Core;

/// Lifts <see cref="NoAllocAttribute"/> for one member of a type that carries it, with the reason
/// written down.
///
/// A type is the natural place to make the claim: `Math` does arithmetic, `FixedList` exists so
/// that a bounded list costs nothing, `Path` answers questions about text. But each such type has
/// a member or two whose job is to build something, a `ToString`, a `Join` that returns a string.
/// Without this, either the claim moves onto a dozen members one at a time, or the exceptions
/// hide behind pragmas that look like suppressions of a bug.
///
/// This is where Raptor's allocator allowlist lands. There the exemption is a path in a pinned
/// file, because a text scan cannot tell why a file names the allocator. Here it is an attribute
/// on the member, carrying the reason, which is the same discipline with the entry next to the
/// thing it describes.
///
/// It exempts the WHOLE member, so use it where allocating is what the member is for. Where a
/// member otherwise holds and one expression inside it allocates, a conditional buffer for an
/// unusually long input, that one expression takes a `#pragma warning disable DLG1001` with its
/// reason instead, and the rest of the member stays checked.
[AttributeUsage(
    AttributeTargets.Method | AttributeTargets.Constructor | AttributeTargets.Property,
    Inherited = false,
    AllowMultiple = false)]
public sealed class MayAllocAttribute : Attribute
{
    public MayAllocAttribute(string reason)
    {
        Reason = reason;
    }

    /// Why this member is allowed to allocate. It is read by people, not by code.
    public string Reason { get; }
}
