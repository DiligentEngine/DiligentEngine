namespace Diligent.Engine.GUI;

/// What frame a billboard's offset is measured in.
public enum GuiBillboardOrientation : byte
{
    /// The entity's own space, so the offset turns with the entity.
    Screen = 0,

    /// World space, so the offset is a fixed lift above the entity however it turns.
    Cylindrical,
}
