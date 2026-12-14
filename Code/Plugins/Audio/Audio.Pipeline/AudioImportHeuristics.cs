using System;

namespace Diligent.Audio.Pipeline;

/// The pure decisions an import makes, testable without a project behind them.
public static class AudioImportHeuristics
{
    /// Whether a source should STREAM by default: something long or large does, and a short effect
    /// stays in memory.
    ///
    /// Computed at import; the asset's own field stays editable afterwards, so this is a starting
    /// point rather than a rule.
    public static bool ShouldStreamByDefault(float durationSeconds, int sizeBytes) =>
        (durationSeconds > 10.0f) || (sizeBytes > 2 * 1024 * 1024);

    /// Scans a RIFF container for its first sampler loop.
    ///
    /// A pure byte walk with no decoder in it: the loop points an author set in their editor are
    /// metadata, and reading them costs nothing.
    public static bool ParseWavSampleLoop(ReadOnlySpan<byte> wavBytes, out ulong outLoopStartFrame,
        out ulong outLoopEndFrame)
    {
        outLoopStartFrame = 0;
        outLoopEndFrame = 0;

        if ((wavBytes.Length < 12) || !TagIs(wavBytes, 0, "RIFF") || !TagIs(wavBytes, 8, "WAVE"))
        {
            return false;
        }

        int cursor = 12;
        while ((cursor + 8) <= wavBytes.Length)
        {
            int chunkSize = (int)ReadU32(wavBytes, cursor + 4);
            if (TagIs(wavBytes, cursor, "smpl"))
            {
                // The sampler chunk is thirty six bytes of fields, the loop count at twenty eight,
                // then twenty four byte loop records whose start and end sit at eight and twelve
                // within each.
                int body = cursor + 8;
                if ((chunkSize >= 36 + 24) && ((body + 36 + 24) <= wavBytes.Length)
                    && (ReadU32(wavBytes, body + 28) >= 1))
                {
                    outLoopStartFrame = ReadU32(wavBytes, body + 36 + 8);
                    outLoopEndFrame = ReadU32(wavBytes, body + 36 + 12);
                    return outLoopEndFrame > outLoopStartFrame;
                }

                return false;
            }

            // Chunks are word aligned.
            cursor += 8 + chunkSize + (chunkSize & 1);
        }

        return false;
    }

    private static uint ReadU32(ReadOnlySpan<byte> bytes, int offset) =>
        bytes[offset] | ((uint)bytes[offset + 1] << 8) | ((uint)bytes[offset + 2] << 16)
            | ((uint)bytes[offset + 3] << 24);

    private static bool TagIs(ReadOnlySpan<byte> bytes, int offset, string tag) =>
        (bytes[offset] == (byte)tag[0]) && (bytes[offset + 1] == (byte)tag[1])
            && (bytes[offset + 2] == (byte)tag[2]) && (bytes[offset + 3] == (byte)tag[3]);
}
