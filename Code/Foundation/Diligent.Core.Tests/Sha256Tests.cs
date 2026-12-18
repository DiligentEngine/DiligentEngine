using System;
using System.Text;
using Xunit;

namespace Diligent.Core.Tests;

/// SHA-256 against the published test vectors (FIPS 180-4's examples, and the million 'a's), in
/// one piece and fed in pieces that straddle its 64-byte blocks.
public class Sha256Tests
{
    private static bool Hashes(string text, string hex) =>
        Sha256.Of(Encoding.UTF8.GetBytes(text)).ToString() == hex;

    [Fact]
    public void ThePublishedVectors()
    {
        Assert.True(Hashes("", "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"));
        Assert.True(Hashes("abc", "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"));
        Assert.True(Hashes(
            "abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq",
            "248d6a61d20638b8e5c026930c3e6039a33ce45964ff2167f6ecedd419db06c1"));

        // 56 bytes and 64 bytes: the length's padding spills into a second block, or fills one.
        Assert.True(Hashes(
            "The quick brown fox jumps over the lazy dog",
            "d7a8fbb307d7809469ca9abcb0082e4f8d5651e46d3cdb762d02d0bf37c9e592"));
    }

    [Fact]
    public void FedInPiecesTheSameDigestAsAtOnce()
    {
        Sha256 million = new Sha256();
        byte[] thousand = Encoding.UTF8.GetBytes(new string('a', 1000));
        for (int i = 0; i < 1000; i++)
        {
            million.Update(thousand);
        }

        Assert.Equal(
            "cdc76e5c9914fb9281a1c7e284d73e67f1809a48a497200e046d39ccc7112cd0",
            million.Finish().ToString());

        // Pieces of 1, 63, 65 and 171 bytes across block edges.
        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < 300; i++)
        {
            builder.Append((char)('a' + (i % 26)));
        }

        byte[] text = Encoding.UTF8.GetBytes(builder.ToString());
        Sha256Digest whole = Sha256.Of(text);

        Sha256 pieces = new Sha256();
        int at = 0;
        foreach (int size in new[] { 1, 63, 65, 171 })
        {
            pieces.Update(text.AsSpan(at, size));
            at += size;
        }

        Assert.Equal(text.Length, at);
        Assert.Equal(whole, pieces.Finish());
    }

    /// The digest is a value: it compares, hashes and round trips through its 32 bytes. The Beef
    /// held a byte array and compared it a byte at a time; this holds four words, so the round
    /// trip through bytes is worth pinning.
    /// Every length across the padding's edges (55, 56 and 64 bytes and their neighbours), and
    /// longer, agrees with the platform's SHA-256, whole and fed one odd piece at a time.
    [Fact]
    public void EveryLengthAgreesWithThePlatformsDigest()
    {
        byte[] data = new byte[300];
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = (byte)((i * 131) + 7);
        }

        for (int length = 0; length <= data.Length; length++)
        {
            ReadOnlySpan<byte> input = data.AsSpan(0, length);
            Sha256Digest expected = Sha256Digest.FromBytes(
                System.Security.Cryptography.SHA256.HashData(input));
            Assert.Equal(expected, Sha256.Of(input));

            Sha256 pieces = new Sha256();
            for (int at = 0; at < length; at += 13)
            {
                pieces.Update(input[at..Math.Min(at + 13, length)]);
            }

            Assert.Equal(expected, pieces.Finish());
        }
    }

    [Fact]
    public void ADigestRoundTripsThroughItsBytes()
    {
        Sha256Digest digest = Sha256.Of("abc"u8);

        Span<byte> bytes = stackalloc byte[Sha256Digest.Size];
        digest.CopyTo(bytes);

        Assert.Equal(digest, Sha256Digest.FromBytes(bytes));
        Assert.Equal(0xba, bytes[0]);
        Assert.Equal(0xad, bytes[31]);

        for (int i = 0; i < Sha256Digest.Size; i++)
        {
            Assert.Equal(bytes[i], digest[i]);
        }
    }

    [Fact]
    public void DifferentContentGivesDifferentDigests()
    {
        Assert.NotEqual(Sha256.Of("abc"u8), Sha256.Of("abd"u8));
        Assert.Equal(Sha256.Of("abc"u8), Sha256.Of("abc"u8));
    }

    [Fact]
    public void TryFormatReportsAnInsufficientBuffer()
    {
        Span<char> tooSmall = stackalloc char[Sha256Digest.HexLength - 1];
        Assert.False(Sha256.Of("abc"u8).TryFormat(tooSmall, out int written));
        Assert.Equal(0, written);
    }
}
