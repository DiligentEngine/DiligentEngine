using System;

namespace Diligent.Core.Serialization;

/// Keeps a field OUT of the body [Serializable] generates.
///
/// For state that is not part of what the object IS: a handle resolved after loading, a cache
/// rebuilt from the rest, or bulk that travels beside the envelope rather than inside it. A baked
/// navmesh is the second kind, and writing megabytes of it into a text envelope is what this
/// exists to prevent.
///
/// FIELD ORDER IS THE BINARY FORMAT, so adding or removing this on an existing type changes what
/// old data means exactly as inserting a field would.
/// It applies to a PROPERTY as well, which the Beef's did not need to: a generated body walks
/// fields, so a C# auto-property on a serialized type would be data that is silently not stored.
/// The generator reports one (DLG0003), and this is how a property says it was meant to be left
/// out.
[AttributeUsage(
    AttributeTargets.Field | AttributeTargets.Property,
    AllowMultiple = false,
    Inherited = false)]
public sealed class NotSerializedAttribute : Attribute
{
}
