using System;
using System.Collections.Generic;

namespace Diligent.Net.WebSocket;

/// What a drained gateway event is.
public enum WsGatewayEventKind : byte
{
    /// A client completed the upgrade.
    Connected,

    /// A client closed or errored.
    Disconnected,

    /// One binary frame arrived.
    Message,
}

/// One event from the gateway.
///
/// The caller SUPPLIES one and reuses it across the drain loop, the same shape the transport
/// seam uses.
public sealed class WsGatewayEvent
{
    public WsGatewayEventKind Kind { get; set; } = WsGatewayEventKind.Message;

    public uint Client { get; set; }

    /// Meaningful for Message only.
    public List<byte> Payload { get; } = [];

    public void Set(WsGatewayEventKind kind, uint client, ReadOnlySpan<byte> payload)
    {
        Kind = kind;
        Client = client;
        Payload.Clear();
        Payload.AddRange(payload);
    }
}
