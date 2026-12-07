using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.Net.WebSocket;

/// An incremental decoder for one side of a connection.
///
/// Push bytes as they arrive and drain whole frames with Next. It enforces what this
/// deliberately bounded wire accepts: the server reads masked frames (a client's) and the client
/// unmasked ones (a server's), no fragmentation, no reserved bits, and a size cap. Failure
/// LATCHES, because once framing is lost there is no way back into sync; the caller closes the
/// connection.
public sealed class WebSocketFrameParser
{
    private readonly List<byte> m_buffer = [];
    private readonly List<WsFrame> m_frames = [];
    private readonly bool m_serverSide;

    /// Where the next undecoded frame starts. What comes before it goes at the next Push.
    private int m_head;
    private int m_frameHead;
    private bool m_failed;

    /// <paramref name="serverSide"/>: reading what a client sent (masked), else what a server
    /// sent.
    public WebSocketFrameParser(bool serverSide = true)
    {
        m_serverSide = serverSide;
    }

    public bool Failed => m_failed;

    /// The bytes it holds: what the last parse left (a frame not all arrived) and nothing else.
    public int HeldBytes => m_buffer.Count - m_head;

    /// The buffer's size, frames already parsed included until the next Push drops them.
    public int BufferBytes => m_buffer.Count;

    public void Push(ReadOnlySpan<byte> bytes)
    {
        if (m_failed)
        {
            return;
        }

        // What the last parse used goes first. The buffer was emptied only when a read ended on
        // a frame's end, so a peer whose reads always end mid-frame grew it by every frame it
        // sent.
        if (m_head > 0)
        {
            m_buffer.RemoveRange(0, m_head);
            m_head = 0;
        }

        m_buffer.AddRange(bytes);
        Parse();
    }

    /// Fills <paramref name="outFrame"/> with the next decoded frame. False when none is ready.
    public bool Next(WsFrame outFrame)
    {
        ArgumentNullException.ThrowIfNull(outFrame);

        if (m_frameHead >= m_frames.Count)
        {
            return false;
        }

        WsFrame frame = m_frames[m_frameHead];
        m_frameHead++;
        outFrame.Set(frame.Opcode, CollectionsMarshal.AsSpan(frame.Payload));

        if (m_frameHead >= m_frames.Count)
        {
            m_frames.Clear();
            m_frameHead = 0;
        }

        return true;
    }

    private void Parse()
    {
        // ONE stackalloc, outside the loop: a span allocated per frame in a loop with no bound
        // is a stack overflow waiting for a peer that sends enough frames in one read (CA2014).
        // It is cleared each time round, because an unmasked frame XORs against zeroes, which is
        // what the Beef's `uint8[4] key = default` gave it per iteration.
        Span<byte> key = stackalloc byte[4];
        while (true)
        {
            key.Clear();

            int available = m_buffer.Count - m_head;
            if (available < 2)
            {
                return;
            }

            byte b0 = m_buffer[m_head];
            byte b1 = m_buffer[m_head + 1];
            bool fin = (b0 & 0x80) != 0;

            // Reserved bits with no extension negotiated, and fragmentation, are both
            // protocol errors here: a game packet never needs either.
            if (((b0 & 0x70) != 0) || !fin)
            {
                m_failed = true;
                return;
            }

            WsOpcode opcode = (WsOpcode)(b0 & 0x0F);

            // The RFC requires a client to mask and a server not to. A frame the other way is
            // either a broken peer or something pretending to be one.
            bool masked = (b1 & 0x80) != 0;
            if (masked != m_serverSide)
            {
                m_failed = true;
                return;
            }

            ulong length = (ulong)(b1 & 0x7F);
            int cursor = m_head + 2;
            if (length == 126)
            {
                if (available < 4)
                {
                    return;
                }

                length = ((ulong)m_buffer[cursor] << 8) | m_buffer[cursor + 1];
                cursor += 2;
            }
            else if (length == 127)
            {
                if (available < 10)
                {
                    return;
                }

                length = 0;
                for (int i = 0; i < 8; i++)
                {
                    length = (length << 8) | m_buffer[cursor + i];
                }

                cursor += 8;
            }

            if (length > WebSocketFrame.MaxFrameBytes)
            {
                m_failed = true;
                return;
            }

            // The masking key plus the whole payload have to be here before anything is
            // decoded, because unmasking is not resumable.
            int keyBytes = masked ? 4 : 0;
            if ((ulong)(m_buffer.Count - cursor) < ((ulong)keyBytes + length))
            {
                return;
            }

            if (masked)
            {
                for (int i = 0; i < 4; i++)
                {
                    key[i] = m_buffer[cursor + i];
                }

                cursor += 4;
            }

            WsFrame frame = new WsFrame
            {
                Opcode = opcode,
            };
            for (int i = 0; i < (int)length; i++)
            {
                frame.Payload.Add((byte)(m_buffer[cursor + i] ^ key[i % 4]));
            }

            m_frames.Add(frame);

            m_head = cursor + (int)length;
            if (m_head == m_buffer.Count)
            {
                m_buffer.Clear();
                m_head = 0;
            }
        }
    }
}
