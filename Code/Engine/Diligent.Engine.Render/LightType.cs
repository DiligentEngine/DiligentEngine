namespace Diligent.Engine.Render;

/// What a light is, which decides what its entity transform MEANS.
///
/// Directional reads the entity's forward, which is -Z; point and spot read its world position,
/// and a range with it.
public enum LightType : uint
{
    Directional = 0,
    Point = 1,
    Spot = 2,
}
