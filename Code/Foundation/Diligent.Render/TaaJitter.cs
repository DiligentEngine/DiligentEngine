using Diligent.Core;

using static Diligent.Core.Math;

namespace Diligent.Render;

/// The sub pixel jitter temporal antialiasing samples between.
public static class TaaJitter
{
    /// One term of a low discrepancy sequence, which is what spreads the samples evenly rather than
    /// clumping them the way random ones do.
    public static float HaltonSeq(uint index, uint numberBase)
    {
        float fraction = 1.0f;
        float result = 0.0f;
        uint i = index + 1;

        while (i > 0)
        {
            fraction /= numberBase;
            result += fraction * (i % numberBase);
            i /= numberBase;
        }

        return result;
    }

    /// This frame's jitter, in CLIP SPACE, centred about zero and scaled to a single texel.
    ///
    /// Added to the projection's third row, which shifts clip space by a constant number of pixels.
    /// The two bases are coprime, so the sequence does not repeat itself in either axis for a long
    /// while.
    public static Float2 HaltonJitter(uint index, uint width, uint height)
    {
        float x = HaltonSeq(index, 2) - 0.5f;
        float y = HaltonSeq(index, 3) - 0.5f;

        return new Float2(x * 2.0f / System.Math.Max(width, 1u),
            y * 2.0f / System.Math.Max(height, 1u));
    }
}
