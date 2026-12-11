using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;

namespace Diligent.Pipeline.Core;

/// Reading a builder's source bytes, THROUGH THE MOUNT rather than off a path.
///
/// Free functions rather than a base class every builder has to inherit: they would buy nothing
/// but the two helpers below.
public static class AssetSource
{
    /// A whole source file, mount relative, appended to `outBytes` (the CALLER owns it).
    public static Result ReadBytes(AssetBuildContext context, string fileName,
        List<byte> outBytes)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(outBytes);

        if (context.Sources == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        // A stream is NOT IDisposable here (the port's IStream says so), so the mount's stream is
        // closed in a finally, as the content database closes its own.
        IStream? stream = context.Sources.Open(fileName, FileMode.Read);
        if (stream == null)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        try
        {
            long size = stream.Size();
            if (size < 0)
            {
                return Result.Fail(ErrorCode.Unknown);
            }

            int start = outBytes.Count;
            outBytes.AddRange(new byte[(int)size]);
            if ((size > 0)
                && (stream.Read(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(outBytes)
                    .Slice(start, (int)size)) != (int)size))
            {
                outBytes.RemoveRange(start, (int)size);
                return Result.Fail(ErrorCode.Unknown);
            }

            return Result.Ok;
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }

    /// A whole source file as text, mount relative.
    ///
    /// It ANSWERS the text where the Beef appended to a String the caller owned, since a C# string
    /// is immutable and every caller of this appended to a fresh one.
    public static Result<string> ReadText(AssetBuildContext context, string fileName)
    {
        List<byte> bytes = [];
        Result read = ReadBytes(context, fileName, bytes);
        if (!read.IsOk)
        {
            return Result<string>.Fail(read.Error);
        }

        return Result<string>.Ok((bytes.Count == 0)
            ? string.Empty
            : System.Text.Encoding.UTF8.GetString(
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(bytes)));
    }
}
