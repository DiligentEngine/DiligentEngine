using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace Diligent.Net.WebSocket.Tests;

/// The handshake maths and the frame codec, checked against the RFC's own vectors.
public class WebSocketCodecTests
{
    /// The handshake's SHA-1 against RFC 3174's vectors, checked directly so a wrong hash cannot
    /// hide behind a right base64.
    [Fact]
    public void Sha1MatchesTheRfc3174Vectors()
    {
        Assert.Equal("a9993e364706816aba3e25717850c26c9cd0d89d", Sha1Hex("abc"));

        // Fifty six bytes, which is exactly the length that forces a second padded block.
        Assert.Equal("84983e441c3bd26ebaae4aa1f95129e5e54670f1",
            Sha1Hex("abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq"));

        Assert.Equal("da39a3ee5e6b4b0d3255bfef95601890afd80709", Sha1Hex(""));
    }

    /// Every length across the padding's edges (55, 56 and 64 bytes and their neighbours), and
    /// longer, agrees with the platform's SHA-1.
    [Fact]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350",
        Justification = "The platform's SHA-1 is the reference the handshake's own is checked against.")]
    public void Sha1AgreesWithThePlatformsAtEveryLength()
    {
        byte[] data = new byte[200];
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = (byte)((i * 131) + 7);
        }

        byte[] digest = new byte[WebSocketHandshake.Sha1Size];
        for (int length = 0; length <= data.Length; length++)
        {
            ReadOnlySpan<byte> input = data.AsSpan(0, length);
            WebSocketHandshake.Sha1(input, digest);
            Assert.Equal(System.Security.Cryptography.SHA1.HashData(input), digest);
        }
    }

    /// The vectors exist to pin the PADDING, which is where an encoder usually goes wrong, and
    /// the standard alphabet: base64url would answer the handshake with a value no browser
    /// accepts.
    [Fact]
    public void Base64MatchesTheRfc4648Vectors()
    {
        Assert.Equal("", Base64(""));
        Assert.Equal("Zg==", Base64("f"));
        Assert.Equal("Zm8=", Base64("fo"));
        Assert.Equal("Zm9v", Base64("foo"));
        Assert.Equal("Zm9vYmFy", Base64("foobar"));
    }

    [Fact]
    public void TheAcceptKeyMatchesTheRfc6455Example() => Assert.Equal(
        "s3pPLMBiTxaQ9kYGzzhZRbK+xOo=",
        WebSocketHandshake.ComputeAccept("dGhlIHNhbXBsZSBub25jZQ=="));

    [Fact]
    public void AMaskedClientFrameRoundTripsAcrossArbitrarySplits()
    {
        byte[] payload = Encoding.UTF8.GetBytes("hello frame");
        List<byte> wire = [];
        WebSocketFrame.Encode(WsOpcode.Binary, payload, true, 0xA1B2C3D4, wire);

        WebSocketFrameParser parser = new WebSocketFrameParser();

        // Split mid header, because the decoder has to be incremental.
        Span<byte> bytes = CollectionsMarshal.AsSpan(wire);
        parser.Push(bytes[..3]);
        parser.Push(bytes[3..]);
        Assert.False(parser.Failed);

        WsFrame frame = new WsFrame();
        Assert.True(parser.Next(frame));
        Assert.Equal(WsOpcode.Binary, frame.Opcode);
        Assert.Equal(payload, frame.Payload);

        // Exactly one frame came out of one frame's bytes.
        Assert.False(parser.Next(frame));
    }

    [Fact]
    public void SixteenBitExtendedLengthsRoundTrip()
    {
        // Past 125, which is where the length moves into its own two byte field.
        List<byte> payload = [];
        for (int i = 0; i < 300; i++)
        {
            payload.Add((byte)(i & 0xFF));
        }

        List<byte> wire = [];
        WebSocketFrame.Encode(WsOpcode.Binary, CollectionsMarshal.AsSpan(payload), true, 7, wire);

        WebSocketFrameParser parser = new WebSocketFrameParser();
        parser.Push(CollectionsMarshal.AsSpan(wire));

        WsFrame frame = new WsFrame();
        Assert.True(parser.Next(frame));
        Assert.Equal(300, frame.Payload.Count);
        Assert.Equal((byte)(299 & 0xFF), frame.Payload[299]);
    }

    [Fact]
    public void SixtyFourBitExtendedLengthsRoundTrip()
    {
        // Past sixty five thousand, which moves the length into its eight byte field.
        List<byte> payload = [];
        for (int i = 0; i < 70000; i++)
        {
            payload.Add((byte)(i & 0xFF));
        }

        List<byte> wire = [];
        WebSocketFrame.Encode(WsOpcode.Binary, CollectionsMarshal.AsSpan(payload), true,
            0x11223344, wire);

        WebSocketFrameParser parser = new WebSocketFrameParser();
        parser.Push(CollectionsMarshal.AsSpan(wire));

        WsFrame frame = new WsFrame();
        Assert.True(parser.Next(frame));
        Assert.Equal(70000, frame.Payload.Count);
        Assert.Equal((byte)(69999 & 0xFF), frame.Payload[69999]);
    }

    [Fact]
    public void AnUnmaskedClientFrameIsRefused()
    {
        // A server frame arriving from a client: the RFC requires client frames to be masked.
        List<byte> wire = [];
        WebSocketFrame.Encode(WsOpcode.Binary, "x"u8, false, 0, wire);

        WebSocketFrameParser parser = new WebSocketFrameParser();
        parser.Push(CollectionsMarshal.AsSpan(wire));
        Assert.True(parser.Failed);
    }

    [Fact]
    public void AFragmentedFrameIsRefused()
    {
        List<byte> wire = [];
        WebSocketFrame.Encode(WsOpcode.Binary, "x"u8, true, 1, wire);

        // Clear FIN. This server does not reassemble, because a game packet never needs it.
        wire[0] &= 0x7F;

        WebSocketFrameParser parser = new WebSocketFrameParser();
        parser.Push(CollectionsMarshal.AsSpan(wire));
        Assert.True(parser.Failed);
    }

    [Fact]
    public void AReservedBitIsRefused()
    {
        List<byte> wire = [];
        WebSocketFrame.Encode(WsOpcode.Binary, "x"u8, true, 1, wire);

        // No extension was negotiated, so a reserved bit means the peer assumed one.
        wire[0] |= 0x40;

        WebSocketFrameParser parser = new WebSocketFrameParser();
        parser.Push(CollectionsMarshal.AsSpan(wire));
        Assert.True(parser.Failed);
    }

    [Fact]
    public void AnOversizedFrameIsRefusedFromItsHeaderAlone()
    {
        // A sixty four bit length claiming far past the cap, with no payload behind it: the
        // refusal must come from the header, before anything is buffered.
        List<byte> wire = [0x82, 0xFF];
        for (int shift = 56; shift >= 0; shift -= 8)
        {
            wire.Add((byte)((((ulong)WebSocketFrame.MaxFrameBytes + 1) >> shift) & 0xFF));
        }

        WebSocketFrameParser parser = new WebSocketFrameParser();
        parser.Push(CollectionsMarshal.AsSpan(wire));
        Assert.True(parser.Failed);
    }

    [Fact]
    public void FailureLatches()
    {
        List<byte> bad = [];
        WebSocketFrame.Encode(WsOpcode.Binary, "x"u8, false, 0, bad);

        WebSocketFrameParser parser = new WebSocketFrameParser();
        parser.Push(CollectionsMarshal.AsSpan(bad));
        Assert.True(parser.Failed);

        // Once framing is lost there is no way back into sync, so a well formed frame after
        // it changes nothing.
        List<byte> good = [];
        WebSocketFrame.Encode(WsOpcode.Binary, "y"u8, true, 5, good);
        parser.Push(CollectionsMarshal.AsSpan(good));
        Assert.True(parser.Failed);

        Assert.False(parser.Next(new WsFrame()));
    }

    [Fact]
    public void TwoFramesInOnePushBothDecode()
    {
        List<byte> wire = [];
        WebSocketFrame.Encode(WsOpcode.Binary, "one"u8, true, 3, wire);
        WebSocketFrame.Encode(WsOpcode.Binary, "two"u8, true, 4, wire);

        WebSocketFrameParser parser = new WebSocketFrameParser();
        parser.Push(CollectionsMarshal.AsSpan(wire));

        WsFrame frame = new WsFrame();
        Assert.True(parser.Next(frame));
        Assert.Equal("one", Text(frame));
        Assert.True(parser.Next(frame));
        Assert.Equal("two", Text(frame));
        Assert.False(parser.Next(frame));
    }

    /// The buffer was emptied only when a read ended exactly on a frame's end, so a peer whose
    /// reads always ended mid-frame grew it by every frame it ever sent.
    [Fact]
    public void TheFrameParserKeepsOnlyWhatIsNotParsedYetHoweverTheReadsSplit()
    {
        WebSocketFrameParser parser = new WebSocketFrameParser(true);
        byte[] payload = Encoding.UTF8.GetBytes("0123456789");
        List<byte> frame = [];
        WebSocketFrame.Encode(WsOpcode.Binary, payload, true, 0xA1B2C3D4, frame);

        int half = frame.Count / 2;
        parser.Push(CollectionsMarshal.AsSpan(frame)[..half]); // the first read ends mid-frame

        // Each read: the rest of one frame and the start of the next, so none ends on a frame's
        // end.
        List<byte> read = [.. frame.GetRange(half, frame.Count - half), .. frame.GetRange(0, half)];

        WsFrame parsed = new WsFrame();
        int frames = 0;
        for (int i = 0; i < 1000; i++)
        {
            parser.Push(CollectionsMarshal.AsSpan(read));
            while (parser.Next(parsed))
            {
                frames++;
            }
        }

        Assert.Equal(1000, frames);
        Assert.False(parser.Failed);
        Assert.Equal(half, parser.HeldBytes);
        Assert.True(parser.BufferBytes <= (2 * frame.Count),
            string.Create(CultureInfo.InvariantCulture,
                $"buffer of {parser.BufferBytes} bytes"));
    }

    private static string Text(WsFrame frame) =>
        Encoding.UTF8.GetString(frame.Payload.ToArray());

    private static string Sha1Hex(string text)
    {
        byte[] digest = new byte[WebSocketHandshake.Sha1Size];
        WebSocketHandshake.Sha1(Encoding.UTF8.GetBytes(text), digest);
        return Convert.ToHexStringLower(digest);
    }

    private static string Base64(string text) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
}
