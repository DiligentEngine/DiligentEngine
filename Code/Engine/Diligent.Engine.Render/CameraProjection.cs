namespace Diligent.Engine.Render;

/// How a camera maps view space to the screen.
public enum CameraProjection : byte
{
    /// A frustum widening with depth (FovYRadians).
    Perspective = 0,

    /// A box of fixed size (OrthoHeight): a top-down map, an isometric view.
    Orthographic = 1,
}
