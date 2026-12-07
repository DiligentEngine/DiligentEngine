using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;

namespace Diligent.Scenes.Resource;

/// Turning a source scene into the wire the player reads.
///
/// A source is text because people diff it; a shipped product is binary because nothing
/// reads it but the engine. Export is where one becomes the other, and it goes through the
/// SAME serialization path in both directions, so a transcode cannot invent a difference.
public static class SceneTranscode
{
    /// Reads <paramref name="input"/> in whichever encoding it is and writes the binary form.
    ///
    /// <paramref name="scratch"/> must be an EMPTY scene carrying the application's FULL manager
    /// and system set. Assemble it from the whole composition: a hand listed set SILENTLY DROPS
    /// the components it does not cover.
    ///
    /// Why it cannot be otherwise. A record whose manager is absent is preserved in the
    /// encoding it was captured in, and a TEXT capture is markup rather than bytes: turning
    /// it into the binary wire means understanding it, and understanding it means having
    /// the manager. So a text source needs the managers and a binary one does not, which is
    /// exactly backwards from what a caller would guess. Hence the rule above rather than a
    /// best effort.
    ///
    /// Parked prefab descriptors re-emit verbatim, so no resolver or spawn is needed.
    public static Result ToBinary(IStream input, Scene scratch, List<byte> outBytes,
        bool includeSettings = true)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(scratch);
        ArgumentNullException.ThrowIfNull(outBytes);

        // Already binary: copy it through rather than round tripping, which would rewrite
        // bytes that were fine and could only lose something.
        if (SceneStreamFormat.DetectEncoding(input) == SceneStreamEncoding.Binary)
        {
            int remaining = (int)(input.Size() - input.Tell());
            CollectionsMarshal.SetCount(outBytes, remaining);
            if ((remaining > 0) && (input.Read(CollectionsMarshal.AsSpan(outBytes)) != remaining))
            {
                return Result.Fail(ErrorCode.Unknown);
            }

            return Result.Ok;
        }

        SceneStreamReader reader = new SceneStreamReader();
        if (!reader.Open(input).TryGetValue(out Serializer? ar))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        SceneSerializer.SerializeScene(ar, scratch, ScenePrefabMode.Referenced, includeSettings,
            reader.Encoding);
        if (!ar.IsOk)
        {
            return ar.Status;
        }

        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
        SceneSerializer.SerializeScene(writer, scratch, ScenePrefabMode.Referenced,
            includeSettings, SceneStreamEncoding.Binary);
        if (!writer.IsOk)
        {
            return writer.Status;
        }

        outBytes.Clear();
        outBytes.AddRange(buffer.Bytes);
        return Result.Ok;
    }
}
