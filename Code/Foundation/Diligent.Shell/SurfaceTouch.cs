using Diligent.Core;

namespace Diligent.Shell;

/// The surface's touch: raw points transformed into NORMALISED content space, and only those that
/// land inside the surface.
///
/// Filtering as well as transforming, so the index a caller iterates is an index among the
/// touches on THIS surface. A point outside it is not reported at all rather than reported with
/// coordinates outside the range.
internal sealed class SurfaceTouch : ITouch
{
    private readonly InputSurface m_surface;

    public SurfaceTouch(InputSurface surface) => m_surface = surface;

    public int TouchCount
    {
        get
        {
            ITouch? raw = m_surface.Raw?.Touch;
            if (raw is null)
            {
                return 0;
            }

            int count = 0;
            int total = raw.TouchCount;
            for (int i = 0; i < total; i++)
            {
                if (raw.GetTouchPoint(i, out TouchPoint point) && Transform(point, out _))
                {
                    count++;
                }
            }

            return count;
        }
    }

    public bool GetTouchPoint(int index, out TouchPoint point)
    {
        point = default;

        ITouch? raw = m_surface.Raw?.Touch;
        if (raw is null || index < 0)
        {
            return false;
        }

        int seen = 0;
        int total = raw.TouchCount;
        for (int i = 0; i < total; i++)
        {
            if (!raw.GetTouchPoint(i, out TouchPoint candidate))
            {
                continue;
            }

            if (!Transform(candidate, out TouchPoint mapped))
            {
                continue;
            }

            if (seen == index)
            {
                point = mapped;
                return true;
            }

            seen++;
        }

        return false;
    }

    public bool HasTouch => TouchCount > 0;

    /// Raw normalised window coordinates to normalised content coordinates, or false when the
    /// point is outside the surface.
    private bool Transform(TouchPoint raw, out TouchPoint mapped)
    {
        mapped = default;

        Float2 window = m_surface.WindowSize;
        Float2 content = m_surface.Fit.ContentSize;

        // A zero sized window or content would divide by zero, and a surface that has not been
        // told its window size yet is the ordinary case at startup.
        if (window.X <= 0.0f || window.Y <= 0.0f)
        {
            return false;
        }

        if (content.X <= 0.0f || content.Y <= 0.0f)
        {
            return false;
        }

        // Touch arrives normalised to the window, so it is scaled up to window pixels before the
        // fit maps it, then back down to normalised content.
        if (!m_surface.Fit.ToContent(new Float2(raw.X * window.X, raw.Y * window.Y),
            out Float2 inContent))
        {
            return false;
        }

        // And in the surface's pointer space, content pixels, where its mouse reports.
        mapped = new TouchPoint(raw.Id, inContent.X / content.X, inContent.Y / content.Y,
            raw.Pressure, inContent.X, inContent.Y);
        return true;
    }
}
