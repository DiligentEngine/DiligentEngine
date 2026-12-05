namespace Diligent.Core;

/// How one volume sits relative to another.
public enum ContainmentType : byte
{
    Disjoint,
    Contains,
    Intersects,
}
