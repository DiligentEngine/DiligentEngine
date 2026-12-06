using System;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.VG.SVG;

/// Parses a transform attribute into a matrix.
///
/// The functions COMPOSE left to right as written, which is what SVG specifies: each new one pre
/// multiplies, so the leftmost is applied last.
public static class SVGTransformParser
{
    public static Result<Float4x4> Parse(ReadOnlySpan<char> transform)
    {
        Float4x4 result = Float4x4.Identity();
        int pos = 0;

        while (pos < transform.Length)
        {
            SVGScan.SkipWhitespace(transform, ref pos);
            if (pos >= transform.Length)
            {
                break;
            }

            if (SVGScan.StartsWith(transform, pos, "translate"))
            {
                pos += 9;
                if (!ParseTranslate(transform, ref pos, out Float4x4 factor))
                {
                    return ErrorCode.InvalidArgument;
                }

                result = factor * result;
            }
            else if (SVGScan.StartsWith(transform, pos, "scale"))
            {
                pos += 5;
                if (!ParseScale(transform, ref pos, out Float4x4 factor))
                {
                    return ErrorCode.InvalidArgument;
                }

                result = factor * result;
            }
            else if (SVGScan.StartsWith(transform, pos, "rotate"))
            {
                pos += 6;

                // Rotation about a point is three factors rather than one, so it composes itself
                // onto the running result rather than returning a single matrix.
                if (!ParseRotate(transform, ref pos, result, out Float4x4 composed))
                {
                    return ErrorCode.InvalidArgument;
                }

                result = composed;
            }
            else if (SVGScan.StartsWith(transform, pos, "skewX"))
            {
                pos += 5;
                if (!ParseSkew(transform, ref pos, true, out Float4x4 factor))
                {
                    return ErrorCode.InvalidArgument;
                }

                result = factor * result;
            }
            else if (SVGScan.StartsWith(transform, pos, "skewY"))
            {
                pos += 5;
                if (!ParseSkew(transform, ref pos, false, out Float4x4 factor))
                {
                    return ErrorCode.InvalidArgument;
                }

                result = factor * result;
            }
            else if (SVGScan.StartsWith(transform, pos, "matrix"))
            {
                pos += 6;
                if (!ParseMatrix(transform, ref pos, out Float4x4 factor))
                {
                    return ErrorCode.InvalidArgument;
                }

                result = factor * result;
            }
            else
            {
                return ErrorCode.InvalidArgument;
            }

            SVGScan.SkipWhitespace(transform, ref pos);
        }

        return result;
    }

    private static bool ParseTranslate(ReadOnlySpan<char> s, ref int pos, out Float4x4 matrix)
    {
        matrix = Float4x4.Identity();
        if (!OpenParen(s, ref pos) || !Number(s, ref pos, out float tx))
        {
            return false;
        }

        SVGScan.SkipComma(s, ref pos);

        // The second argument is OPTIONAL and defaults to zero, so translate(5) moves along X
        // only.
        float ty = 0.0f;
        if ((pos < s.Length) && SVGScan.IsDigitOrSign(s[pos]) && !Number(s, ref pos, out ty))
        {
            return false;
        }

        if (!CloseParen(s, ref pos))
        {
            return false;
        }

        matrix = Float4x4.Translation(new Float3(tx, ty, 0.0f));
        return true;
    }

    private static bool ParseScale(ReadOnlySpan<char> s, ref int pos, out Float4x4 matrix)
    {
        matrix = Float4x4.Identity();
        if (!OpenParen(s, ref pos) || !Number(s, ref pos, out float sx))
        {
            return false;
        }

        SVGScan.SkipComma(s, ref pos);

        // One argument scales UNIFORMLY, which is the difference from translate's default.
        float sy = sx;
        if ((pos < s.Length) && SVGScan.IsDigitOrSign(s[pos]) && !Number(s, ref pos, out sy))
        {
            return false;
        }

        if (!CloseParen(s, ref pos))
        {
            return false;
        }

        matrix = Float4x4.Scale(new Float3(sx, sy, 1.0f));
        return true;
    }

    private static bool ParseRotate(ReadOnlySpan<char> s, ref int pos, Float4x4 running,
        out Float4x4 matrix)
    {
        matrix = running;
        if (!OpenParen(s, ref pos) || !Number(s, ref pos, out float degrees))
        {
            return false;
        }

        float angle = degrees * Pi / 180.0f;
        SVGScan.SkipComma(s, ref pos);

        float cx = 0.0f;
        float cy = 0.0f;
        bool aboutPoint = false;
        if ((pos < s.Length) && SVGScan.IsDigitOrSign(s[pos]))
        {
            if (!Number(s, ref pos, out cx))
            {
                return false;
            }

            SVGScan.SkipComma(s, ref pos);
            if (!Number(s, ref pos, out cy))
            {
                return false;
            }

            aboutPoint = true;
        }

        if (!CloseParen(s, ref pos))
        {
            return false;
        }

        if (!aboutPoint)
        {
            matrix = Float4x4.RotationZ(angle) * running;
            return true;
        }

        // Move the centre to the origin, rotate, and move it back.
        //
        // Composed as ONE factor and then pre multiplied, because these matrices are row vector:
        // in `a * b` the left one is applied FIRST, so writing the three steps as three successive
        // pre multiplications would run them backwards and the rotation would not leave the point
        // fixed.
        Float4x4 toOrigin = Float4x4.Translation(new Float3(-cx, -cy, 0.0f));
        Float4x4 back = Float4x4.Translation(new Float3(cx, cy, 0.0f));
        matrix = toOrigin * Float4x4.RotationZ(angle) * back * running;
        return true;
    }

    private static bool ParseSkew(ReadOnlySpan<char> s, ref int pos, bool alongX,
        out Float4x4 matrix)
    {
        matrix = Float4x4.Identity();
        if (!OpenParen(s, ref pos) || !Number(s, ref pos, out float degrees)
            || !CloseParen(s, ref pos))
        {
            return false;
        }

        Float4x4 skew = Float4x4.Identity();

        // A skew along X displaces X by Y, which in a row vector matrix is the entry that carries
        // Y into X.
        if (alongX)
        {
            skew[1, 0] = Tan(degrees * Pi / 180.0f);
        }
        else
        {
            skew[0, 1] = Tan(degrees * Pi / 180.0f);
        }

        matrix = skew;
        return true;
    }

    private static bool ParseMatrix(ReadOnlySpan<char> s, ref int pos, out Float4x4 matrix)
    {
        matrix = Float4x4.Identity();
        if (!OpenParen(s, ref pos))
        {
            return false;
        }

        Span<float> values = stackalloc float[6];
        for (int i = 0; i < 6; i++)
        {
            // Through a local: an `out` argument has to be a variable, which an indexer is not
            // however it returns.
            if (!Number(s, ref pos, out float value))
            {
                return false;
            }

            values[i] = value;
        }

        if (!CloseParen(s, ref pos))
        {
            return false;
        }

        // SVG's six values are the two by two linear part in column order, then the translation.
        // In a row vector matrix that is the top left block and the fourth row.
        Float4x4 result = Float4x4.Identity();
        result[0, 0] = values[0];
        result[0, 1] = values[1];
        result[1, 0] = values[2];
        result[1, 1] = values[3];
        result[3, 0] = values[4];
        result[3, 1] = values[5];
        matrix = result;
        return true;
    }

    private static bool OpenParen(ReadOnlySpan<char> s, ref int pos)
    {
        SVGScan.SkipWhitespace(s, ref pos);
        if ((pos >= s.Length) || (s[pos] != '('))
        {
            return false;
        }

        pos++;
        SVGScan.SkipWhitespace(s, ref pos);
        return true;
    }

    private static bool CloseParen(ReadOnlySpan<char> s, ref int pos)
    {
        SVGScan.SkipWhitespace(s, ref pos);
        if ((pos >= s.Length) || (s[pos] != ')'))
        {
            return false;
        }

        pos++;
        return true;
    }

    private static bool Number(ReadOnlySpan<char> s, ref int pos, out float value)
    {
        SVGScan.SkipComma(s, ref pos);
        return SVGScan.ScanNumber(s, ref pos, out value);
    }
}
