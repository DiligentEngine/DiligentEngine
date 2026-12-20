using Diligent.Core.Reflection;

namespace Particles;

/// How a trail ribbon lays its texture out.
[Reflect]
public enum TrailTextureMode : byte
{
    /// The texture's centre column along the ribbon and its height across it: a soft dot
    /// draws a ribbon soft at its edges and even along its length.
    Column,

    /// The texture's width stretched along the ribbon, newest end to oldest, and its height
    /// across it: a streak or a gradient drawn once over the whole trail.
    Stretch,
}
