using System;
using System.Collections.Generic;

namespace Diligent.Net;

/// A name to handler registry for remote calls over a session.
///
/// Register once, Call or CallAll to invoke remotely, and Dispatch the matching received events.
/// Arguments go through the bit-exact wire layer, so an auto-marshalling convenience built on
/// reflection later layers cleanly on top of this rather than replacing it.
///
/// For a turn-based game this is the PRIMARY gameplay path: a client calls an order on the server,
/// the server validates and resolves it, and calls the result back out to everyone.
public sealed class RpcTable
{
    /// Reserved for RPC. Two hundred and fifty five is session control, so games use nought to
    /// two hundred and fifty three.
    public const byte RpcChannel = 254;

    /// The Beef's two typealiases for the handler and the argument writer. C# has no transparent
    /// alias, so the delegate types are named here and the signatures read the same at the call.
    private readonly Dictionary<uint, Handler> m_handlers = [];

    /// sender is who invoked it; args carries the call's serialized arguments, which may be empty.
    public delegate void Handler(uint sender, BitReader args);

    /// Writes a call's arguments. Null for a call that takes none.
    public delegate void ArgumentWriter(BitWriter args);

    /// Whether a received event is an RPC. Route those to Dispatch and handle the rest.
    public static bool IsRpcChannel(byte channel) => channel == RpcChannel;

    /// The wire id a name maps to, FNV-1a. Public for tests and for debugging a mismatch.
    public static uint Hash(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        uint hash = 2166136261;
        foreach (char c in name)
        {
            hash ^= (byte)c;

            // Wrapping on purpose: FNV relies on the multiply overflowing. The Beef spelled this
            // `&*` because its plain operator traps where overflow checks are on; C# wraps by
            // default, and `unchecked` says so regardless of the project's setting.
            hash = unchecked(hash * 16777619);
        }

        return hash;
    }

    /// Registers a handler, REPLACING any handler already under that name. Names are hashed to the
    /// wire, so both ends must spell them identically.
    public void On(string name, Handler handler) => m_handlers[Hash(name)] = handler;

    // CA1822 would have Call and CallAll static, since both reach only the static Hash. They stay
    // instance methods: they are the table's OUTGOING half, paired with On and Dispatch, and a
    // caller holds a table to use all four. Making them static would change every call site to
    // name the type for no gain.
#pragma warning disable CA1822 // Mark members as static

    /// Invokes on one peer.
    public void Call(NetSession session, uint peer, string name,
        ArgumentWriter? writeArgs = null, Reliability reliability = Reliability.ReliableOrdered)
    {
        ArgumentNullException.ThrowIfNull(session);

        BitWriter writer = new BitWriter();
        writer.WriteU32(Hash(name));
        writeArgs?.Invoke(writer);
        session.Send(peer, RpcChannel, writer.Data, reliability);
    }

    /// Invokes on every connected peer.
    public void CallAll(NetSession session, string name, ArgumentWriter? writeArgs = null,
        Reliability reliability = Reliability.ReliableOrdered)
    {
        ArgumentNullException.ThrowIfNull(session);

        BitWriter writer = new BitWriter();
        writer.WriteU32(Hash(name));
        writeArgs?.Invoke(writer);
        session.Broadcast(RpcChannel, writer.Data, reliability);
    }
#pragma warning restore CA1822

    /// Dispatches a received payload to its handler. A no-op for an unregistered id or a truncated
    /// payload, so a peer calling something this build does not have is ignored rather than fatal.
    public void Dispatch(uint sender, ReadOnlyMemory<byte> payload)
    {
        BitReader reader = new BitReader(payload);
        uint id = reader.ReadU32();
        if (!reader.Ok)
        {
            return;
        }

        if (m_handlers.TryGetValue(id, out Handler? handler))
        {
            handler(sender, reader);
        }
    }

    /// Drains a session's events, routing RPCs here and handing the rest to onOther.
    public void Pump(NetSession session, Action<NetEvent>? onOther = null)
    {
        ArgumentNullException.ThrowIfNull(session);

        NetEvent netEvent = new NetEvent();
        while (session.PollEvent(netEvent))
        {
            if ((netEvent.Kind == NetEventKind.Received) && IsRpcChannel(netEvent.Channel))
            {
                Dispatch(netEvent.PeerId, netEvent.Payload.ToArray());
            }
            else
            {
                onOther?.Invoke(netEvent);
            }
        }
    }
}
