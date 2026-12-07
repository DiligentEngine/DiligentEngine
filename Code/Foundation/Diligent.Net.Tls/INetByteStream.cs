using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.Net.Tls;

/// A connection's plaintext, over whatever carries it: Pump moves the bytes (and the connect and
/// the handshake on), then Send and Receive work as a TcpSocket's do (bytes moved, nought for
/// would-block, minus one when done). PlainStream is a bare socket, TlsStream a socket carrying
/// a session, so the HTTP client and the WebSocket client are written once for http and https,
/// ws and wss. Single-threaded.
public interface INetByteStream
{
    /// Connected, and for TLS the handshake done: what is sent now goes at once.
    bool Ready { get; }

    /// Why it failed, said for a person; empty otherwise.
    string Failure { get; }

    /// Moves what it can, connecting and shaking hands as it goes; false once it is done
    /// (closed, or failed: Failure says why), true while it lives.
    bool Pump();

    /// Plaintext to send: all of it taken (data.Length), or minus one when the stream is done.
    /// A stream holding more than NetByteStreams.MaxUnsentBytes the socket has not taken (a peer
    /// that stopped reading) fails instead of holding more: Failure says so.
    long Send(ReadOnlySpan<byte> data);

    /// Plaintext received: bytes read, nought when none is ready yet, minus one when the stream
    /// is done.
    long Receive(Span<byte> outData);

    void Close();
}

/// What the streams share over their socket.
public static class NetByteStreams
{
    /// What a stream holds unsent before it fails: a peer that never reads (a stalled browser
    /// tab on a WebSocket server) grew the sender's memory without end.
    public const int MaxUnsentBytes = 8 << 20;

    /// As much of <paramref name="pending"/> from <paramref name="head"/> as the socket takes
    /// now, the rest kept; false when the socket is gone. What was sent is skipped by moving
    /// head, and dropped once it is most of the buffer: moving the rest down on every partial
    /// send cost a backlog's size each time.
    public static bool SendSome(TcpSocket socket, List<byte> pending, ref int head)
    {
        ArgumentNullException.ThrowIfNull(socket);
        ArgumentNullException.ThrowIfNull(pending);

        while (head < pending.Count)
        {
            long n = socket.Send(CollectionsMarshal.AsSpan(pending)[head..]);
            if (n < 0)
            {
                return false;
            }

            if (n == 0)
            {
                break; // would block: the rest on the next Pump
            }

            head += (int)n;
        }

        if (head == pending.Count)
        {
            pending.Clear();
            head = 0;
        }
        else if ((head >= (64 << 10)) && ((head * 2) >= pending.Count))
        {
            pending.RemoveRange(0, head);
            head = 0;
        }

        return true;
    }

    /// The socket's connect, polled: one connected, nought still connecting, minus one failed.
    public static int Connecting(TcpSocket socket, ref bool connected)
    {
        ArgumentNullException.ThrowIfNull(socket);

        if (connected)
        {
            return 1;
        }

        if (!socket.IsOpen)
        {
            return -1;
        }

        int status = socket.ConnectStatus;
        if (status > 0)
        {
            connected = true;
        }

        return status;
    }
}
