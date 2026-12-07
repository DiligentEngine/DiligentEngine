using Diligent.Core;

namespace Diligent.Render;

/// An explicit camera for one render, in place of the scene's own.
///
/// What an editor viewport or a camera preview renders through: the scene has one primary
/// camera, and a second view of it needs its own without changing the scene.
///
/// CONSTRUCT IT WITH `new`: both fields have a non-zero default.
public struct CameraOverride
{
    public ViewCamera Camera = new ViewCamera();

    /// The view's backdrop, LINEAR like all render data (an authored colour is decoded with
    /// ToLinear before it lands here); cornflower blue's sRGB, decoded.
    public Color ClearColor = new Color(0.127f, 0.300f, 0.846f, 1.0f);

    public CameraOverride()
    {
    }
}
