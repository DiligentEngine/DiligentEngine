using System;
using static Diligent.Core.Math;

namespace Diligent.Audio.Pipeline;

/// The cook's destructive edits' numbers, which the import window's notes say beforehand: what the
/// trim keeps and what the normalize scales by, counted by these for both, so what a note says is
/// what the cook does.
public static class AudioEdits
{
    /// About -60 dBFS: a sample no louder is silence to the trim.
    public const short SilenceThreshold = 33;

    /// Normalize brings the peak to -1 dBFS.
    public const float NormalizeTarget = 0.891f * 32767.0f;

    /// The frames the trim keeps: up to the last audible one, and a 10 ms pad so nothing clicks.
    public static int AudibleFrames(ReadOnlySpan<short> samples, uint channels, uint sampleRate)
    {
        if (channels == 0)
        {
            return 0;
        }

        int frameCount = samples.Length / (int)channels;
        int lastAudibleFrame = 0;
        for (int frame = frameCount; (frame > 0) && (lastAudibleFrame == 0); frame--)
        {
            for (uint channel = 0; channel < channels; channel++)
            {
                if (Abs(samples[((frame - 1) * (int)channels) + (int)channel]) > SilenceThreshold)
                {
                    lastAudibleFrame = frame;
                    break;
                }
            }
        }

        return Min(lastAudibleFrame + ((int)sampleRate / 100), frameCount);
    }

    /// The loudest sample's magnitude, of 32767.
    public static int Peak(ReadOnlySpan<short> samples)
    {
        int peak = 0;
        foreach (short sample in samples)
        {
            peak = Max(peak, Abs((int)sample));
        }

        return peak;
    }
}
