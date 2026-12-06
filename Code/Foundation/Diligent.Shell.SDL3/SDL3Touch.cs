using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.Shell.SDL3;

/// The touch points currently down.
///
/// A list rather than a fixed set of slots, because a point's id is assigned by the driver
/// and is not an index: two fingers can carry ids that are far apart.
public sealed class SDL3Touch : ITouch
{
    private readonly List<TouchPoint> m_points = [];

    public int TouchCount => m_points.Count;

    public bool HasTouch => m_points.Count > 0;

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

    /// Updates in place when the id is already down, so a finger that moves stays ONE point
    /// rather than becoming a second one.
    public void AddOrUpdate(TouchPoint point)
    {
        Span<TouchPoint> points = CollectionsMarshal.AsSpan(m_points);
        for (int i = 0; i < points.Length; i++)
        {
            if (points[i].Id == point.Id)
            {
                points[i] = point;
                return;
            }
        }

        m_points.Add(point);
    }

    public void Remove(ulong id)
    {
        for (int i = m_points.Count - 1; i >= 0; i--)
        {
            if (m_points[i].Id == id)
            {
                m_points.RemoveAt(i);
            }
        }
    }
}
