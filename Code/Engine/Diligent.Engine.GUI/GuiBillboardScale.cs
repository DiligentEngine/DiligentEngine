namespace Diligent.Engine.GUI;

/// Whether a billboard's size follows its distance from the camera.
public enum GuiBillboardScale : byte
{
    /// The same size at any distance.
    Fixed = 0,

    /// The reference distance over the distance, within the minimum and maximum scale.
    Distance,
}
