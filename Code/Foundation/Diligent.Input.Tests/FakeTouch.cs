using System.Collections.Generic;
using Diligent.Shell;

namespace Diligent.Input.Tests;

/// A touch device a test moves fingers on by id.
internal sealed class FakeTouch : ITouch
{
    private readonly List<TouchPoint> m_points = [];

    public int TouchCount => m_points.Count;

    public bool HasTouch => m_points.Count > 0;

    public bool GetTouchPoint(int index, out TouchPoint point)
    {
        point = default;
        if ((index < 0) || (index >= m_points.Count))
        {
            return false;
        }

        point = m_points[index];
        return true;
    }

    /// Moves the contact with this id, or starts it where it is put.
    ///
    /// The Beef wrote through `mPoints[i].X`; a struct in a C# List is a copy, so the point is
    /// read out, moved, and put back.
    public void Set(ulong id, float x, float y)
    {
        for (int i = 0; i < m_points.Count; i++)
        {
            if (m_points[i].Id != id)
            {
                continue;
            }

            TouchPoint point = m_points[i];
            point.X = x;
            point.Y = y;
            m_points[i] = point;
            return;
        }

        m_points.Add(new TouchPoint(id, x, y));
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
}
