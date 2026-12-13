using System;
using System.Collections.Generic;
using Diligent.Audio;
using Diligent.Samples.Common;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Samples.AudioPlayground;

/// The sample's four wav files, read from the repository's data.
///
/// The bytes stay ENCODED in the clip: the engine decodes what it is handed, and pre-decoding
/// here would skip the half of the path most likely to be wrong.
public static class SampleClips
{
    /// Null when this checkout has no data, or when the file is not something the codec reads.
    /// Null rather than an assertion, because the sample still demonstrates the buses and the
    /// panel with nothing to play.
    public static AudioClip? Load(string fileName, bool loop = false)
    {
        string relative = Diligent.Core.IO.Path.Join(SampleContent.AudioDir, fileName);
        if (!SampleContent.FindFile(relative, out string path))
        {
            Console.Error.WriteLine($"AudioPlayground: missing sample data: {relative}");
            return null;
        }

        List<byte> bytes = [];
        if (ReadFile(path, bytes).IsError)
        {
            Console.Error.WriteLine($"AudioPlayground: unreadable: {path}");
            return null;
        }

        if (!AudioCodec.Probe(bytes.ToArray(), out AudioClipMetadata metadata))
        {
            Console.Error.WriteLine($"AudioPlayground: unrecognised audio: {path}");
            return null;
        }

        AudioClip clip = new AudioClip
        {
            Channels = metadata.Channels,
            SampleRate = metadata.SampleRate,
            FrameCount = metadata.FrameCount,
            DurationSeconds = metadata.DurationSeconds,
            Loop = loop,
        };
        clip.EncodedData.AddRange(bytes);
        return clip;
    }
}
