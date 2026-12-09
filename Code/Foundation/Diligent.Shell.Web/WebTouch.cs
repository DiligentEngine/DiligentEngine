using System.Collections.Generic;

namespace Diligent.Shell.Web;

/// The live fingers, keyed by the browser's touch identifier.
///
/// The identifier is what follows one contact from down to up, so a gesture survives other
/// fingers arriving and leaving mid way. Points are held rather than rebuilt each frame because a
/// touchmove carries only the fingers that moved.
internal sealed class WebTouch : ITouch
{
    private readonly List<TouchPoint> m_points = [];

    public int TouchCount => m_points.Count;

    public bool HasTouch => m_points.Count != 0;

    public bool GetTouchPoint(int index, out TouchPoint point)
    {
        if ((index < 0) || (index >= m_points.Count))
        {
            point = default;
            return false;
        }

        point = m_points[index];
        return true;
    }

    /// A touchstart or touchmove: normalized over the canvas, and in the mouse's backing pixels.
    public void Upsert(TouchPoint point)
    {
        for (int i = 0; i < m_points.Count; i++)
        {
            if (m_points[i].Id == point.Id)
            {
                m_points[i] = point;
                return;
            }
        }

        m_points.Add(point);
    }

    public void Remove(ulong id)
    {
        for (int i = 0; i < m_points.Count; i++)
        {
            if (m_points[i].Id == id)
            {
                m_points.RemoveAt(i);
                return;
            }
        }
    }

    public void Clear() => m_points.Clear();
}
