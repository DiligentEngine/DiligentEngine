namespace Diligent.Engine.Render;

/// How a sprite billboard turns to face the world, mirroring the shader's own modes.
public enum SpriteOrientation : uint
{
    /// A full billboard, always square to the camera.
    CameraFacing = 0,

    /// Rotates about world Y only, which is what a tree or a standing character wants.
    CameraFacingY = 1,

    /// Pinned to the world XY plane, for flat art laid onto the scene.
    WorldAligned = 2,

    /// Spanned by the ENTITY's own right and up axes, for a panel placed in the world.
    EntityOriented = 3,
}
