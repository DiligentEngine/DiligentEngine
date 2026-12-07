using System;
using System.Collections.Generic;

namespace Diligent.Net;

/// Connectionless, unreliable datagram I/O: the substrate reliability rides on.
///
/// No ordering and no delivery guarantee. A datagram arrives WHOLE or not at all, which is the one
/// property the reliability layer above is allowed to assume.
///
/// Splitting this from reliability is what lets the protocol be tested against deterministic loss
/// and reorder with no operating system sockets involved.
public interface IDatagramSocket
{
    DatagramEndpoint LocalEndpoint { get; }

    void Send(DatagramEndpoint destination, ReadOnlySpan<byte> data);

    /// Dequeues one received datagram into outData, setting outFrom to the sender. False when none
    /// is waiting.
    bool Receive(out DatagramEndpoint outFrom, List<byte> outData);

    /// The transport is done with remote: its connection ended and no other uses the address. A
    /// socket that holds a connection per remote, as a WebSocket gateway holds a client, closes
    /// it; a UDP socket holds nothing per remote.
    void CloseRemote(DatagramEndpoint remote)
    {
    }
}
