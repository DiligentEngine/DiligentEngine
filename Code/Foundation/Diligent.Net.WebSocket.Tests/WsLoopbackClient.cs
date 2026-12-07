using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Diligent.Net.WebSocket.Tests;

/// A browser's half of the conversation, spoken over a real loopback socket.
///
/// Deliberately HAND ROLLED rather than built on WebSocketClientSocket: the point of these
/// cases is the gateway, and a client sharing the gateway's own codec would agree with it
/// about a wrong answer as readily as a right one. The handshake is a literal, the frames are
/// encoded here, and the replies are decoded by reading the two header bytes directly.
///
/// Every wait PUMPS THE GATEWAY. Both ends live on this one thread, so a sleep that does not
/// pump is a deadlock: the gateway only ever moves when it is asked to.
internal sealed class WsLoopbackClient : IDisposable
{
    /// RFC 6455's own example key, whose accept value the handshake tests already pin.
    private const string Handshake =
        "GET /game HTTP/1.1\r\n"
        + "Host: localhost\r\n"
        + "Upgrade: websocket\r\n"
        + "Connection: Upgrade\r\n"
        + "Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n"
        + "Sec-WebSocket-Version: 13\r\n"
        + "\r\n";

    public TcpSocket? Socket { get; private set; }

    /// Connects, sends the upgrade request and reads the response head. True only on a 101.
    public bool ConnectAndUpgrade(WebSocketServerGateway gateway, ushort port)
    {
        ArgumentNullException.ThrowIfNull(gateway);

        Socket = TcpSocket.Connect("127.0.0.1", port);
        if (!Socket.IsOpen)
        {
            return false;
        }

        for (int i = 0; (i < 300) && (Socket.ConnectStatus == 0); i++)
        {
            gateway.Pump();
            Thread.Sleep(1);
        }

        if (Socket.ConnectStatus != 1)
        {
            return false;
        }

        byte[] request = Encoding.UTF8.GetBytes(Handshake);
        if (Socket.Send(request) != request.Length)
        {
            return false;
        }

        // Read until the blank line that ends the response head.
        List<byte> response = [];
        for (int i = 0; i < 500; i++)
        {
            gateway.Pump();

            byte[] chunk = new byte[512];
            long got = Socket.Receive(chunk);
            for (long j = 0; j < got; j++)
            {
                response.Add(chunk[j]);
            }

            if (response.Count >= 4)
            {
                int n = response.Count;
                if ((response[n - 4] == (byte)'\r') && (response[n - 3] == (byte)'\n')
                    && (response[n - 2] == (byte)'\r') && (response[n - 1] == (byte)'\n'))
                {
                    break;
                }
            }

            Thread.Sleep(1);
        }

        return Encoding.UTF8.GetString(response.ToArray())
            .StartsWith("HTTP/1.1 101", StringComparison.Ordinal);
    }

    /// A masked binary frame, because a client's frames MUST be masked and the gateway is
    /// entitled to drop one that is not.
    public void SendBinary(ReadOnlySpan<byte> payload, uint maskingKey = 0xDEADBEEF)
    {
        List<byte> wire = [];
        WebSocketFrame.Encode(WsOpcode.Binary, payload, true, maskingKey, wire);
        _ = Socket!.Send(CollectionsMarshal.AsSpan(wire));
    }

    /// Raw bytes, for the cases that speak something other than a well formed frame.
    public void SendRaw(ReadOnlySpan<byte> bytes) => _ = Socket!.Send(bytes);

    /// Reads ONE unmasked server frame, answering false if the gateway never sent one or sent
    /// something that is not binary.
    ///
    /// The length is read as the small form only. Every payload these cases exchange is a
    /// short string, so a seven bit length is the whole of what a correct gateway can send
    /// back, and reading it directly keeps the codec under test out of the assertion.
    public bool ReceiveBinary(WebSocketServerGateway gateway, List<byte> outPayload)
    {
        ArgumentNullException.ThrowIfNull(gateway);
        ArgumentNullException.ThrowIfNull(outPayload);

        List<byte> wire = [];
        for (int i = 0; i < 500; i++)
        {
            gateway.Pump();

            byte[] chunk = new byte[512];
            long got = Socket!.Receive(chunk);
            for (long j = 0; j < got; j++)
            {
                wire.Add(chunk[j]);
            }

            if (wire.Count >= 2)
            {
                int length = wire[1] & 0x7F;
                if (wire.Count >= (2 + length))
                {
                    if ((wire[0] & 0x0F) != 0x2) // not a binary frame
                    {
                        return false;
                    }

                    outPayload.Clear();
                    outPayload.AddRange(CollectionsMarshal.AsSpan(wire)[2..(2 + length)]);
                    return true;
                }
            }

            Thread.Sleep(1);
        }

        return false;
    }

    /// Pumps until a frame with the given opcode arrives, answering its payload length.
    /// Negative means it never came.
    public int WaitForOpcode(WebSocketServerGateway gateway, byte opcode)
    {
        ArgumentNullException.ThrowIfNull(gateway);

        List<byte> wire = [];
        for (int i = 0; i < 500; i++)
        {
            gateway.Pump();

            byte[] chunk = new byte[64];
            long got = Socket!.Receive(chunk);
            for (long j = 0; j < got; j++)
            {
                wire.Add(chunk[j]);
            }

            if (wire.Count >= 2)
            {
                int length = wire[1] & 0x7F;
                if ((wire.Count >= (2 + length)) && ((wire[0] & 0x0F) == opcode))
                {
                    return length;
                }
            }

            Thread.Sleep(1);
        }

        return -1;
    }

    public void Dispose()
    {
        Socket?.Dispose();
        Socket = null;
    }
}
