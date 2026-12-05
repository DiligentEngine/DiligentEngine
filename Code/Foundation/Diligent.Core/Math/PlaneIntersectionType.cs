namespace Diligent.Core;

/// Which side of a plane a volume falls on. Front is the normal's positive side.
public enum PlaneIntersectionType : byte
{
    Front,
    Back,
    Intersecting,
}
