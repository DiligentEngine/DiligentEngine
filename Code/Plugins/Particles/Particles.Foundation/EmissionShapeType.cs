using Diligent.Core.Reflection;

namespace Particles;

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
