using System.Globalization;
using Diligent.Core;
using Diligent.Engine.Render;
using Diligent.Render;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// The viewport's frame rate readout.
public static class FrameRateOverlay
{
    /// One sample window's readout, "60 fps  16.7 ms", the frame time being the window's mean. A
    /// window with no frames in it yet reads as "-- fps".
    public static string Text(double windowSeconds, uint frames)
    {
        if ((frames == 0) || (windowSeconds <= 0.0))
        {
            return "-- fps";
        }

        double fps = frames / windowSeconds;
        double ms = windowSeconds * 1000.0 / frames;

        // One decimal, rounded.
        long tenths = (long)((ms * 10.0) + 0.5);
        return string.Create(CultureInfo.InvariantCulture,
            $"{(long)(fps + 0.5)} fps  {tenths / 10}.{tenths % 10} ms");
    }
}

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
