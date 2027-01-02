namespace Diligent.Core.Tests;

using System;
using System.Collections.Generic;
using Xunit;
using Random = Diligent.Core.Random;

/// OS entropy: draws fill the span and differ, and a Guid from it is version 4 and never
/// repeats; a seeded Guid carries the same tag.
public class SystemEntropyTests
{
    /// Version nibble '4' at 14, the RFC 4122 variant (8, 9, a or b) at 19, in the 'D' form.
    private static bool IsVersion4(Guid guid)
    {
        string text = guid.ToString("D", System.Globalization.CultureInfo.InvariantCulture);
        return text.Length == 36 && text[14] == '4' && "89ab".Contains(text[19]);
    }

    [Fact]
    public void DrawsFillTheSpanAndDiffer()
    {
        // Past getentropy's 256 byte cap, which the Beef had to chunk around: the tail is filled
        // too. The framework does the chunking now, and the assertion stays because what it
        // checks is the result, not the loop.
        byte[] a = new byte[300];
        byte[] b = new byte[300];

        Assert.True(SystemEntropy.Fill(a));
        Assert.True(SystemEntropy.Fill(b));

        bool tailFilled = false;
        for (int i = 256; i < 300; i++)
        {
            tailFilled |= a[i] != 0;
        }

        Assert.True(tailFilled, "the bytes past the first chunk are drawn");

        bool differ = false;
        for (int i = 0; i < 300; i++)
        {
            differ |= a[i] != b[i];
        }

        Assert.True(differ, "two draws differ");
    }

    [Fact]
    public void AnEntropyGuidIsVersion4AndNeverRepeats()
    {
        HashSet<Guid> seen = new HashSet<Guid>();
        for (int i = 0; i < 64; i++)
        {
            Assert.True(GuidGeneration.TryGenerateFromSystemEntropy(out Guid guid));
            Assert.True(IsVersion4(guid), $"{guid} is tagged v4");
            Assert.True(seen.Add(guid), "never repeats");
        }

        Random rng = new Random(7);
        Assert.True(IsVersion4(GuidGeneration.Generate(ref rng)), "the seeded form carries the same tag");
    }

    /// The seeded form is the reproducible one, which is the whole reason it takes a caller's
    /// generator. The Beef did not pin this; it is pinned here because a generated world's ids
    /// depend on it.
    [Fact]
    public void TheSeededFormReproducesFromItsSeed()
    {
        Random first = new Random(99);
        Random second = new Random(99);

        Assert.Equal(GuidGeneration.Generate(ref first), GuidGeneration.Generate(ref second));
        Assert.Equal(GuidGeneration.Generate(ref first), GuidGeneration.Generate(ref second));

        Random fromNinetyNine = new Random(99);
        Random fromOneHundred = new Random(100);
        Assert.NotEqual(
            GuidGeneration.Generate(ref fromNinetyNine),
            GuidGeneration.Generate(ref fromOneHundred));
    }
}
