using System.Globalization;

namespace Diligent.Editor.Scene;

/// A round length at the focus and the pixels it spans on screen.
public struct ScaleBar
{
    public float Metres;
    public float Pixels;

    public ScaleBar()
    {
    }

    public ScaleBar(float metres, float pixels)
    {
        Metres = metres;
        Pixels = pixels;
    }
}

/// The scene view's measurement overlay while zooming: a wheel dolly shows, for a moment, how far
/// the camera is from its focus, what a grid cell measures, and a scale bar of a round length at the
/// focus, then fades once the zoom stops. The pure parts live here (when it shows, the bar's length,
/// the words for a length) so they are testable without a viewport; the page draws them.
public sealed class ZoomReadout
{
    /// Shown whole for this long after the last notch.
    public const float HoldSeconds = 1.0f;

    /// Then gone over this long.
    public const float FadeSeconds = 0.5f;

    private bool m_shown;
    private float m_sinceZoom;

    /// One while held, falling to nought over the fade, nought when hidden.
    public float Opacity
    {
        get
        {
            if (!m_shown)
            {
                return 0.0f;
            }

            if (m_sinceZoom <= HoldSeconds)
            {
                return 1.0f;
            }

            return System.Math.Clamp(1.0f - ((m_sinceZoom - HoldSeconds) / FadeSeconds), 0.0f,
                1.0f);
        }
    }

    /// The longest round length (1, 2 or 5 times a power of ten) that spans at most `targetPixels`
    /// at `distance` in front of a perspective camera of vertical field of view `fovY` (radians)
    /// drawn `viewportHeight` pixels tall. Zero for a degenerate view.
    public static ScaleBar ScaleBarAt(float distance, float fovY, float viewportHeight,
        float targetPixels = 120.0f)
    {
        if ((distance <= 0.0f) || (fovY <= 0.0f) || (viewportHeight <= 0.0f)
            || (targetPixels <= 0.0f))
        {
            return default;
        }

        // The height of the view at the focus, spread over the viewport's pixels.
        float metresPerPixel = 2.0f * distance * System.MathF.Tan(0.5f * fovY) / viewportHeight;
        float target = targetPixels * metresPerPixel;

        float decade = 1.0f;
        while ((decade * 10.0f) <= target)
        {
            decade *= 10.0f;
        }

        while (decade > target)
        {
            decade *= 0.1f;
        }

        float metres = decade;
        if ((decade * 5.0f) <= target)
        {
            metres = decade * 5.0f;
        }
        else if ((decade * 2.0f) <= target)
        {
            metres = decade * 2.0f;
        }

        return new ScaleBar(metres, metres / metresPerPixel);
    }

    /// A length in words: millimetres and centimetres below a metre, metres (one decimal below ten)
    /// below a kilometre, kilometres (one decimal) above. "5 cm", "2.5 m", "12 m", "1.2 km".
    public static string FormatMetres(float metres)
    {
        if (metres < 0.01f)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{(long)((metres * 1000.0f) + 0.5f)} mm");
        }

        if (metres < 1.0f)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{(long)((metres * 100.0f) + 0.5f)} cm");
        }

        if (metres < 10.0f)
        {
            return OneDecimal(metres, "m");
        }

        if (metres < 1000.0f)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{(long)(metres + 0.5f)} m");
        }

        return OneDecimal(metres * 0.001f, "km");
    }

    /// A zoom happened this frame: show it (again) from the start.
    public void Zoomed()
    {
        m_shown = true;
        m_sinceZoom = 0.0f;
    }

    public void Advance(float dt)
    {
        if (!m_shown)
        {
            return;
        }

        m_sinceZoom += dt;
        m_shown = m_sinceZoom < (HoldSeconds + FadeSeconds);
    }

    private static string OneDecimal(float value, string unit)
    {
        long tenths = (long)((value * 10.0f) + 0.5f);
        return ((tenths % 10) == 0)
            ? string.Create(CultureInfo.InvariantCulture, $"{tenths / 10} {unit}")
            : string.Create(CultureInfo.InvariantCulture,
                $"{tenths / 10}.{tenths % 10} {unit}");
    }
}
