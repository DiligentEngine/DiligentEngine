using Diligent.Render;
using Diligent.Textures.Resource;

namespace Diligent.Engine.Render;

/// One target camera to render: the texture it draws into, and the camera to draw with (its
/// projection at the texture's aspect, its clear colour).
public struct TargetCameraView
{
    /// BORROWED: the camera's reference holds it.
    public Texture? Target;

    /// `new`, not `default`: CameraOverride states its defaults in a constructor, and a C#
    /// default struct runs no field initialiser.
    public CameraOverride Camera = new CameraOverride();

    public TargetCameraView()
    {
    }
}
