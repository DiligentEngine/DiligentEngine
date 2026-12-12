using System.Globalization;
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
