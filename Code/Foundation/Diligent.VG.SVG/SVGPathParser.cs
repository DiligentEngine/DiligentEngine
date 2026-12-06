using System;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.VG.SVG;

/// Parses a path's data attribute into a builder.
public static class SVGPathParser
{
    public static Result Parse(ReadOnlySpan<char> pathData, PathBuilder builder)
    {
        int pos = 0;
        Float2 current = Float2.Zero;
        Float2 subPathStart = Float2.Zero;

        // Where the previous curve's last control point was, which is what a smooth command
        // reflects to get its own first one.
        Float2 lastControl = Float2.Zero;
        char lastCommand = (char)0;

        while (pos < pathData.Length)
        {
            SVGScan.SkipWhitespaceAndCommas(pathData, ref pos);
            if (pos >= pathData.Length)
            {
                break;
            }

            int commandStart = pos;

            char command = pathData[pos];

            if (IsCommand(command))
            {
                pos++;
            }
            else if (SVGScan.IsDigitOrSign(command))
            {
                // A bare number REPEATS the previous command, which is how a polyline is written
                // as one L with many pairs.
                //
                // Except after a move, which repeats as a LINE: that is what makes
                // "M 0 0 10 0 10 10" a triangle rather than three separate moves.
                //
                // Close takes no numbers, so a number after it (or before any command) is an
                // error: repeating Z would read nothing and never move on.
                if ((lastCommand == (char)0) || (lastCommand == 'Z') || (lastCommand == 'z'))
                {
                    return ErrorCode.InvalidArgument;
                }

                if (lastCommand == 'M')
                {
                    command = 'L';
                }
                else if (lastCommand == 'm')
                {
                    command = 'l';
                }
                else
                {
                    command = lastCommand;
                }
            }
            else
            {
                return ErrorCode.InvalidArgument;
            }

            // Lower case is RELATIVE to the current point; upper case is absolute.
            bool relative = (command >= 'a') && (command <= 'z');
            char upper = relative ? (char)(command - 32) : command;

            Result ran = RunCommand(pathData, ref pos, builder, upper, relative, lastCommand,
                ref current, ref subPathStart, ref lastControl);
            if (ran.IsError)
            {
                return ran;
            }

            lastCommand = command;

            // A command that read nothing would repeat for ever.
            if (pos == commandStart)
            {
                return ErrorCode.InvalidArgument;
            }
        }

        return Result.Ok;
    }

    private static Result RunCommand(ReadOnlySpan<char> s, ref int pos, PathBuilder builder,
        char command, bool relative, char lastCommand, ref Float2 current,
        ref Float2 subPathStart, ref Float2 lastControl)
    {
        switch (command)
        {
            case 'M':
            {
                if (!Point(s, ref pos, out Float2 point))
                {
                    return ErrorCode.InvalidArgument;
                }

                Float2 target = relative ? (current + point) : point;
                builder.MoveTo(target);
                current = target;
                subPathStart = target;
                break;
            }

            case 'L':
            {
                if (!Point(s, ref pos, out Float2 point))
                {
                    return ErrorCode.InvalidArgument;
                }

                Float2 target = relative ? (current + point) : point;
                builder.LineTo(target);
                current = target;
                break;
            }

            case 'H':
            {
                // Horizontal: the Y stays where it was, which is why it takes one number.
                if (!Number(s, ref pos, out float x))
                {
                    return ErrorCode.InvalidArgument;
                }

                current = new Float2(relative ? (current.X + x) : x, current.Y);
                builder.LineTo(current);
                break;
            }

            case 'V':
            {
                if (!Number(s, ref pos, out float y))
                {
                    return ErrorCode.InvalidArgument;
                }

                current = new Float2(current.X, relative ? (current.Y + y) : y);
                builder.LineTo(current);
                break;
            }

            case 'C':
            {
                if (!Point(s, ref pos, out Float2 first) || !Point(s, ref pos, out Float2 second)
                    || !Point(s, ref pos, out Float2 point))
                {
                    return ErrorCode.InvalidArgument;
                }

                Float2 control1 = relative ? (current + first) : first;
                Float2 control2 = relative ? (current + second) : second;
                Float2 target = relative ? (current + point) : point;
                builder.CubicTo(control1, control2, target);
                lastControl = control2;
                current = target;
                break;
            }

            case 'S':
            {
                // Smooth cubic: the first control point is the previous one REFLECTED through the
                // current point, which is what makes the join tangent continuous. After anything
                // that was not a cubic there is nothing to reflect, so it sits on the current
                // point and the curve starts straight.
                if (!Point(s, ref pos, out Float2 second) || !Point(s, ref pos, out Float2 point))
                {
                    return ErrorCode.InvalidArgument;
                }

                Float2 control2 = relative ? (current + second) : second;
                Float2 target = relative ? (current + point) : point;
                Float2 control1 = FollowsCubic(lastCommand)
                    ? ((current * 2.0f) - lastControl)
                    : current;
                builder.CubicTo(control1, control2, target);
                lastControl = control2;
                current = target;
                break;
            }

            case 'Q':
            {
                if (!Point(s, ref pos, out Float2 first) || !Point(s, ref pos, out Float2 point))
                {
                    return ErrorCode.InvalidArgument;
                }

                Float2 control = relative ? (current + first) : first;
                Float2 target = relative ? (current + point) : point;
                builder.QuadTo(control, target);
                lastControl = control;
                current = target;
                break;
            }

            case 'T':
            {
                // Smooth quadratic: the same reflection, of the one control point a quadratic
                // has.
                if (!Point(s, ref pos, out Float2 point))
                {
                    return ErrorCode.InvalidArgument;
                }

                Float2 target = relative ? (current + point) : point;
                Float2 control = FollowsQuadratic(lastCommand)
                    ? ((current * 2.0f) - lastControl)
                    : current;
                builder.QuadTo(control, target);
                lastControl = control;
                current = target;
                break;
            }

            case 'A':
            {
                if (!Number(s, ref pos, out float rx) || !Number(s, ref pos, out float ry)
                    || !Number(s, ref pos, out float rotation))
                {
                    return ErrorCode.InvalidArgument;
                }

                // The two flags are SINGLE DIGITS with no separator required, which is why they
                // are scanned rather than parsed as numbers: "a1 1 0 0110 0" is legal.
                if (!Flag(s, ref pos, out bool largeArc) || !Flag(s, ref pos, out bool sweep)
                    || !Point(s, ref pos, out Float2 point))
                {
                    return ErrorCode.InvalidArgument;
                }

                Float2 target = relative ? (current + point) : point;
                builder.ArcTo(rx, ry, rotation * Pi / 180.0f, largeArc, sweep, target);
                current = target;
                break;
            }

            case 'Z':
                builder.Close();
                current = subPathStart;
                break;

            default:
                return ErrorCode.InvalidArgument;
        }

        return Result.Ok;
    }

    private static bool FollowsCubic(char command)
        => (command == 'C') || (command == 'c') || (command == 'S') || (command == 's');

    private static bool FollowsQuadratic(char command)
        => (command == 'Q') || (command == 'q') || (command == 'T') || (command == 't');

    private static bool IsCommand(char c) => SVGScan.ToLower(c) switch
    {
        'm' or 'l' or 'h' or 'v' or 'c' or 's' or 'q' or 't' or 'a' or 'z' => true,
        _ => false,
    };

    private static bool Number(ReadOnlySpan<char> s, ref int pos, out float value)
    {
        SVGScan.SkipWhitespaceAndCommas(s, ref pos);
        return SVGScan.ScanNumber(s, ref pos, out value);
    }

    private static bool Point(ReadOnlySpan<char> s, ref int pos, out Float2 point)
    {
        point = Float2.Zero;
        if (!Number(s, ref pos, out float x) || !Number(s, ref pos, out float y))
        {
            return false;
        }

        point = new Float2(x, y);
        return true;
    }

    /// One digit, zero or one. Not a number: the grammar allows flags to run together with what
    /// follows them.
    private static bool Flag(ReadOnlySpan<char> s, ref int pos, out bool value)
    {
        value = false;
        SVGScan.SkipWhitespaceAndCommas(s, ref pos);
        if (pos >= s.Length)
        {
            return false;
        }

        switch (s[pos])
        {
            case '0':
                pos++;
                return true;

            case '1':
                pos++;
                value = true;
                return true;

            default:
                return false;
        }
    }
}
