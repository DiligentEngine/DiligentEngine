using Diligent.Core;
using Diligent.Engine.Render;
using Diligent.Render;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// The picture in picture preview of a scene camera: which camera shows, and how a camera component
/// becomes the override the preview renders through.
public static class CameraPreview
{
    /// The override for a camera component placed at `world`.
    public static CameraOverride BuildOverride(in CameraComponent camera, Float4x4 world)
    {
        ViewCamera view = new ViewCamera
        {
            View = Inverse(world),
            Projection = camera.MakeProjection(camera.Aspect),
            Position = TransformPoint(new Float3(0, 0, 0), world),
            FarZ = camera.FarZ,
        };

        return new CameraOverride
        {
            Camera = view,

            // Authored sRGB to the render view.
            ClearColor = ToLinear(camera.ClearColor),
        };
    }

    /// A valid pin wins over the selection and survives deselection. A stale pin is cleared, and
    /// the selection shows when it is a camera.
    public static CameraPreviewResolution Resolve(EntityHandle selection, bool selectionIsCamera,
        EntityHandle pinned, bool pinnedValidCamera)
    {
        if (pinned.IsAssigned && pinnedValidCamera)
        {
            return new CameraPreviewResolution(pinned, true, false);
        }

        bool unpin = pinned.IsAssigned;
        return (selection.IsAssigned && selectionIsCamera)
            ? new CameraPreviewResolution(selection, true, unpin)
            : new CameraPreviewResolution(EntityHandle.Invalid, false, unpin);
    }
}
