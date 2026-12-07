using System;
using System.Collections.Generic;

namespace Diligent.Net.WebSocket;

/// One decoded frame, unmasked.
public sealed class WsFrame
{
    public WsOpcode Opcode { get; set; } = WsOpcode.Binary;

    public List<byte> Payload { get; } = [];

    public void Set(WsOpcode opcode, ReadOnlySpan<byte> payload)
    {
        Opcode = opcode;
        Payload.Clear();
        Payload.AddRange(payload);
    }
}

/// The frame codec.
public static class WebSocketFrame
{
    /// The largest frame this server will decode. A game packet is orders of magnitude
    /// smaller, so anything past this is a mistake or an attack, not a big message.
    public const int MaxFrameBytes = 1024 * 1024;

    /// Appends one whole frame.
    ///
    /// The RFC is asymmetric on masking: a CLIENT must mask and a SERVER must not, so
    /// <paramref name="mask"/> says which side is being written rather than being a choice.
    public static void Encode(WsOpcode opcode, ReadOnlySpan<byte> payload, bool mask,
        uint maskingKey, List<byte> outBytes)
    {
        ArgumentNullException.ThrowIfNull(outBytes);

        // The high bit is FIN: this codec never fragments, so every frame is final.
        outBytes.Add((byte)(0x80 | (byte)opcode));

        byte maskBit = mask ? (byte)0x80 : (byte)0x00;
        if (payload.Length < 126)
        {
            outBytes.Add((byte)(maskBit | (byte)payload.Length));
        }
        else if (payload.Length <= 0xFFFF)
        {
            // The 126 marker means a sixteen bit length follows, big endian.
            outBytes.Add((byte)(maskBit | 126));
            outBytes.Add((byte)((payload.Length >> 8) & 0xFF));
            outBytes.Add((byte)(payload.Length & 0xFF));
        }
        else
        {
            outBytes.Add((byte)(maskBit | 127));
            for (int shift = 56; shift >= 0; shift -= 8)
            {
                outBytes.Add((byte)(((ulong)payload.Length >> shift) & 0xFF));
            }
        }

        if (!mask)
        {
            outBytes.AddRange(payload);
            return;
        }

        Span<byte> key =
        [
            (byte)((maskingKey >> 24) & 0xFF),
            (byte)((maskingKey >> 16) & 0xFF),
            (byte)((maskingKey >> 8) & 0xFF),
            (byte)(maskingKey & 0xFF),
        ];
        outBytes.AddRange(key);
        for (int i = 0; i < payload.Length; i++)
        {
            outBytes.Add((byte)(payload[i] ^ key[i % 4]));
        }
    }
}
