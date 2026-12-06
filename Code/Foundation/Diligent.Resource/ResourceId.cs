using System;

namespace Diligent.Resource;

/// A Guid that also says what it names.
///
/// A bare Guid is a resource of unknown type: every bind has to be told the product type
/// separately, and nothing checks that the two agree. Carrying the type in the id means a field
/// declares what it points at, and a bind of the wrong type does not compile.
public struct ResourceId<T> : IEquatable<ResourceId<T>>
    where T : class
{
    public Guid Id;

    public ResourceId()
    {
        Id = default;
    }

    public ResourceId(Guid id)
    {
        Id = id;
    }

    /// A nil id is the unset reference, not a broken one.
    public bool IsNull => Id == default;

    public bool Equals(ResourceId<T> other) => Id == other.Id;

    public override bool Equals(object? obj) => obj is ResourceId<T> other && Equals(other);

    public override int GetHashCode() => Id.GetHashCode();

    public static bool operator ==(ResourceId<T> a, ResourceId<T> b) => a.Equals(b);

    public static bool operator !=(ResourceId<T> a, ResourceId<T> b) => !a.Equals(b);

    public override string ToString() => Id.ToString();
}
