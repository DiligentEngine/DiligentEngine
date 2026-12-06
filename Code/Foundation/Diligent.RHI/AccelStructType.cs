namespace Diligent.RHI;

/// Which level of the ray tracing hierarchy a structure holds. A bottom level holds
/// geometry; a top level holds instances of bottom levels.
public enum AccelStructType : uint
{
    TopLevel,
    BottomLevel,
}
