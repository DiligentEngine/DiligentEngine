using System;
using System.Text;
using Diligent.Core;
using Xunit;

namespace Diligent.Core.Tests;

/// Integers and strings hash deterministically, and StringHash is a constant identity over
/// UTF-8 text.
public class HashingTests
{
    [Fact]
    public void IntegersAndStringsHashDeterministically()
    {
        Assert.Equal(Hashing.HashInteger(42), Hashing.HashInteger(42));
        Assert.NotEqual(Hashing.HashInteger(42), Hashing.HashInteger(43));

        Assert.Equal(Hashing.HashText("hello"), Hashing.HashText("hello"));
        Assert.NotEqual(Hashing.HashText("hello"), Hashing.HashText("world"));

        ReadOnlySpan<byte> abc = "abc"u8;
        Assert.Equal(Hashing.HashBytes(abc), Hashing.HashBytes(abc));
    }

    /// The published FNV-1a 64 test vectors: these values are written into saved files, so the
    /// constants are pinned to the standard, not merely to themselves. The offset basis once lost
    /// a digit and every hash was consistently wrong.
    [Fact]
    public void TheHashIsStandardFnv1a64()
    {
        Assert.Equal(0xCBF29CE484222325UL, Hashing.FnvOffsetBasis);
        Assert.Equal(0xCBF29CE484222325UL, Hashing.HashText(""));
        Assert.Equal(0xAF63DC4C8601EC8CUL, Hashing.HashText("a"));
        Assert.Equal(0x85944171F73967E8UL, Hashing.HashText("foobar"));

        // The Beef also asserted that TypeIdOf("foobar") is the same function. That assert comes
        // back with Serialization, which is where TypeId lives.
    }

    /// The text path and the byte path are the same function over the same bytes, so a name
    /// hashed as text and the same name hashed as bytes must agree.
    [Fact]
    public void TheTextAndBytePathsAgree()
    {
        const string text = "Runtime";
        StringHash hash = new StringHash(text);

        Assert.Equal(Hashing.HashBytes(Encoding.UTF8.GetBytes(text)), hash.Value);
        Assert.Equal(Hashing.HashText(text), hash.Value);
    }

    /// The case C# gets wrong if the Beef is transliterated literally: its String is UTF-8 and
    /// hashed a char at a time, while a C# char is a UTF-16 code unit. Hashing the low byte of
    /// each char would agree here for ASCII and disagree for everything else, which would change
    /// saved type ids without failing a test. So the non-ASCII case is the test.
    [Fact]
    public void TextIsHashedAsUtf8AndNotAsUtf16()
    {
        foreach (string text in new[] { "caf\u00e9", "\u3042\u3044\u3046", "\U0001F600", "a\u00e9\U0001F600z" })
        {
            Assert.Equal(Hashing.HashBytes(Encoding.UTF8.GetBytes(text)), Hashing.HashText(text));
        }
    }

    /// A lone surrogate is not valid UTF-16. It has to hash as the replacement character, which
    /// is what encoding the whole string would also produce, rather than throwing or skipping.
    [Fact]
    public void ALoneSurrogateHashesAsTheReplacementCharacter()
    {
        string lone = "a\ud800b";
        Assert.Equal(Hashing.HashBytes(Encoding.UTF8.GetBytes(lone)), Hashing.HashText(lone));
    }

    [Fact]
    public void AStringHashIsAnIdentity()
    {
        StringHash runtime = new StringHash("Runtime");
        StringHash editor = new StringHash("Editor");

        Assert.NotEqual(runtime, editor);
        Assert.Equal(runtime, new StringHash("Runtime"));
        Assert.False(default(StringHash).IsValid, "zero means no value");
        Assert.True(runtime.IsValid);
    }

    /// Sequential ids are the case the finaliser exists for: without it they land in sequential
    /// buckets, which turns a table into a list exactly when it is fullest.
    [Fact]
    public void TheIntegerFinaliserScattersSequentialKeys()
    {
        bool[] buckets = new bool[64];
        int distinct = 0;
        for (ulong i = 0; i < 32; i++)
        {
            int bucket = (int)(Hashing.HashInteger(i) % 64);
            if (!buckets[bucket])
            {
                buckets[bucket] = true;
                distinct++;
            }
        }

        // Thirty two keys into sixty four buckets collide some of the time by birthday, but a
        // finaliser that did nothing would put them in thirty two ADJACENT buckets and this would
        // still pass; what it catches is one that collapses them.
        Assert.True(distinct >= 20, $"only {distinct} distinct buckets");
    }

    /// Seeding is what lets a caller hash in parts: part two seeded with part one's result equals
    /// hashing the whole.
    [Fact]
    public void SeedingChainsToTheSameAnswer()
    {
        ReadOnlySpan<byte> all = "abcdef"u8;
        ulong whole = Hashing.HashBytes(all);
        ulong firstHalf = Hashing.HashBytes(all[..3]);
        ulong chained = Hashing.HashBytes(all[3..], firstHalf);

        Assert.Equal(whole, chained);
    }

    [Fact]
    public void AnEmptyTextHashesToTheBasis()
    {
        Assert.Equal(Hashing.FnvOffsetBasis, Hashing.HashText(""));
        Assert.Equal(Hashing.FnvOffsetBasis, Hashing.HashBytes(default));
    }
}
