namespace Particles;

using Diligent.Core.Reflection;

[Reflect]
public enum EmissionShapeType : byte
{
    Point,
    Sphere,
    Hemisphere,
    Box,
    Cone,
    Ring,
    Circle,
    Edge,
}
