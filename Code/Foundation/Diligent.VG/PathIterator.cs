using System;
using Diligent.Core;

namespace Diligent.VG;

/// Walks a path's parallel command and point streams together.
///
/// A struct, so iterating costs no allocation: a tessellator walks a path several times per frame
/// and a heap iterator per walk would be pure overhead. A `ref struct` in C#, because its two
/// streams are borrowed spans into the path's own storage, which is what the Beef's spans were.
public ref struct PathIterator
{
    private readonly ReadOnlySpan<PathCommand> m_commands;
    private readonly ReadOnlySpan<Float2> m_points;
    private int m_commandIndex;
    private int m_pointIndex;
    private Float2 m_currentPoint;
    private Float2 m_subPathStart;

    public PathIterator(ReadOnlySpan<PathCommand> commands, ReadOnlySpan<Float2> points)
    {
        m_commands = commands;
        m_points = points;
    }

    /// The next segment, or false once the path is walked.
    public bool GetNext(out PathSegment segment)
    {
        segment = default;

        if (m_commandIndex >= m_commands.Length)
        {
            return false;
        }

        PathCommand command = m_commands[m_commandIndex];
        segment.Command = command;
        segment.StartPoint = m_currentPoint;

        switch (command)
        {
            case PathCommand.MoveTo:
                segment.Points = m_points.Slice(m_pointIndex, 1);
                m_currentPoint = m_points[m_pointIndex];

                // Remembered so a Close knows where to go back to.
                m_subPathStart = m_currentPoint;
                m_pointIndex += 1;
                break;

            case PathCommand.LineTo:
                segment.Points = m_points.Slice(m_pointIndex, 1);
                m_currentPoint = m_points[m_pointIndex];
                m_pointIndex += 1;
                break;

            case PathCommand.QuadTo:
                segment.Points = m_points.Slice(m_pointIndex, 2);
                m_currentPoint = m_points[m_pointIndex + 1];
                m_pointIndex += 2;
                break;

            case PathCommand.CubicTo:
                segment.Points = m_points.Slice(m_pointIndex, 3);
                m_currentPoint = m_points[m_pointIndex + 2];
                m_pointIndex += 3;
                break;

            case PathCommand.Close:
                // No points of its own: the pen returns to where the subpath started.
                segment.Points = default;
                m_currentPoint = m_subPathStart;
                break;

            default:
                // A command no member declares cannot be placed in the point stream at all,
                // because the number of points each consumes is what the two streams are walked
                // by: guessing would silently reinterpret everything after it. The command is not
                // an argument of this method, so it is said in the message rather than named.
                throw new InvalidOperationException(
                    $"A path holds command {(int)command}, which no PathCommand declares.");
        }

        m_commandIndex++;
        return true;
    }
}
