using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Net;
using Diligent.Net.Manager;
using Diligent.Net.Replication;
using Diligent.Scenes;
using Diligent.Scenes.Resource;

namespace Diligent.Engine.Run;

// THE BEEF'S `NetFacade` IS HERE, by decision 35. It was `Net` to a script: the role queries, the
// host and join calls, the messages and the spawns. It also HELD the message handlers, the join
// and leave handlers and the relevance radius, so that every endpoint the controller opened got
// them, which made the facade a second thing that outlived endpoints beside the controller that
// already did. The controller owns them now, the type does not come, and a game calls the
// controller.
//
// The handlers are typed delegates, not a script's: `Action<int>` and friends in place of
// `ScriptDelegate` over `ScriptValue`. The NAME keyed dispatch stays as it was, because the name
// is hashed onto the wire and both ends have to spell it the same way.

public sealed partial class NetworkController
{
    /// The longest text a message may carry; a longer length on the wire is a broken message.
    public const int MaxTextBytes = 1 << 20;

    /// The handlers by message name. They live here, beside the endpoint, so every endpoint the
    /// controller opens gets them (registered before hosting or joining too), and a handler
    /// survives a disconnect.
    private readonly List<MessageHandler> m_handlers = [];

    /// Join and leave, kept beside the message handlers for the same reason.
    private Action<int>? m_onJoin;
    private Action<int>? m_onLeave;

    /// SetRelevanceRadius: kept here, so a host opened after the call uses it too.
    private float m_relevanceRadius;

    /// What a message carries after its name: the sending call writes the kind first, so the
    /// receiving handler knows what follows (nothing, a number, or a text).
    public enum MessageKind : byte
    {
        None = 0,
        Number = 1,
        Text = 2,
    }

    /// Hosting: this run is the server (a listen or a dedicated one).
    public bool IsServer => NetEndpoint?.Session.IsServer ?? false;

    /// Joined: this run is a client of a host.
    public bool IsClient => NetEndpoint?.Session.IsClient ?? false;

    /// The peers connected: a host's clients, or a client's host. Nought offline.
    public int PeerCount => (int)(NetEndpoint?.Session.PeerCount ?? 0);

    /// The network's fixed step count, shared by every peer once a client has synced.
    public double NetworkTick => NetEndpoint?.Session.NetworkTick ?? 0.0;

    /// The network's clock in milliseconds, the host's on every peer once synced.
    public double NetworkTimeMs => NetEndpoint?.Session.NetworkTimeMs ?? 0.0;

    /// Whether this build can host at all (a browser cannot listen): a title offers Host only when
    /// it can, rather than failing once it is chosen.
    public static bool CanHost => NetworkManager.CanHost;

    /// How many message names have a handler.
    public int HandlerCount => m_handlers.Count;

    /// This game's own player id: nought on the host, on a client the id the host gave it (its
    /// welcome), -1 offline or before the welcome.
    public int LocalPlayer
    {
        get
        {
            NetworkManager? endpoint = NetEndpoint;
            if (endpoint == null)
            {
                return -1;
            }

            if (endpoint.Session.IsServer)
            {
                return 0;
            }

            uint self = endpoint.Session.LocalPeer;
            return (self != Peer.Invalid) ? (int)self : -1;
        }
    }

    /// Hosts on `port`, a listen server (this run plays too). False when the socket does not open;
    /// the game shows an error.
    public bool StartServer(int port) => StartServer((ushort)port, false);

    /// Hosts on `port` without playing: a dedicated server.
    public bool StartDedicatedServer(int port) => StartServer((ushort)port, true);

    /// Joins the host at `host`:`port`. False when the socket does not open; the handshake itself
    /// completes later.
    public bool Connect(string host, int port) => Connect(host, (ushort)port);

    /// Leaves: the session and its socket close.
    public void Disconnect() => StopNetworking();

    /// Host: joiners wait for Ready before they hear any state: a game whose joiner loads the
    /// host's map after connecting. Called once hosting.
    public void WaitForReady(bool wait) => NetEndpoint?.SetWaitForReady(wait);

    /// Client: its scene is the host's, loaded; the host's state starts, from a full snapshot.
    public void Ready() => NetEndpoint?.SendReady();

    /// Host: send each player only the networked entities within `radius` of the one it owns (its
    /// own always; everything to a player that owns none). Nought, the default, sends all.
    public void SetRelevanceRadius(float radius)
    {
        m_relevanceRadius = (radius > 0.0f) ? radius : 0.0f;
        NetEndpoint?.Replication?.SetRelevanceRadius(m_relevanceRadius);
    }

    /// Sends the message `name`: a client's goes to the host, a host's to every client.
    public void Rpc(string name) =>
        CallRpc(name, writer => writer.WriteU8((byte)MessageKind.None));

    /// Sends the message `name` carrying a number.
    public void RpcNumber(string name, double value) => CallRpc(name, writer =>
    {
        writer.WriteU8((byte)MessageKind.Number);
        writer.WriteDouble(value);
    });

    /// Sends the message `name` carrying a text.
    public void RpcText(string name, string text) => CallRpc(name, writer =>
    {
        writer.WriteU8((byte)MessageKind.Text);
        WriteText(writer, text);
    });

    /// Host only: sends the message `name` to one player (a client's id), as Rpc sends it to all.
    /// Nothing for the host itself (nought), an unknown player, or on a client.
    public void RpcTo(int player, string name) =>
        CallRpcTo(player, name, writer => writer.WriteU8((byte)MessageKind.None));

    /// Host only: sends the message `name` carrying a number to one player.
    public void RpcNumberTo(int player, string name, double value) =>
        CallRpcTo(player, name, writer =>
        {
            writer.WriteU8((byte)MessageKind.Number);
            writer.WriteDouble(value);
        });

    /// Host only: sends the message `name` carrying a text to one player.
    public void RpcTextTo(int player, string name, string text) =>
        CallRpcTo(player, name, writer =>
        {
            writer.WriteU8((byte)MessageKind.Text);
            WriteText(writer, text);
        });

    /// Receives the message `name` with `handler(sender)`. The sender is the peer that sent it: on
    /// the host the client that called, on a client the host. Register any time, before hosting or
    /// joining too; a later registration of the name replaces it.
    public void On(string name, Action<int> handler) =>
        Register(name, MessageKind.None, sender => handler(sender), null, null);

    /// Receives the message `name` with `handler(sender, value)`, its number.
    public void OnNumber(string name, Action<int, double> handler) =>
        Register(name, MessageKind.Number, null, handler, null);

    /// Receives the message `name` with `handler(sender, text)`, its text.
    public void OnText(string name, Action<int, string> handler) =>
        Register(name, MessageKind.Text, null, null, handler);

    /// Drops every message handler and the join and leave handlers: the game's, which go when its
    /// run stops, as its networking does. Kept, a stopped game's handlers stayed on the run with
    /// all they captured (its behaviours, a reloaded game's old code), and the next game's
    /// session found them registered.
    public void ForgetGameHandlers()
    {
        m_handlers.Clear();
        m_onJoin = null;
        m_onLeave = null;
    }

    /// Calls `handler(player)` when a player joins: on the host a client, on a client itself once
    /// the host has welcomed it. A later one replaces it.
    public void OnJoin(Action<int>? handler)
    {
        m_onJoin = handler;
        InstallPlayerEvents(NetEndpoint);
    }

    /// Calls `handler(player)` when a player leaves: on the host a client, on a client the host
    /// (nought). A later one replaces it.
    public void OnLeave(Action<int>? handler)
    {
        m_onLeave = handler;
        InstallPlayerEvents(NetEndpoint);
    }

    /// Whether `entity` is this player's: its owner is LocalPlayer. False for an entity that is not
    /// networked, and offline.
    public bool IsMine(EntityHandle entity)
    {
        NetworkManager? endpoint = NetEndpoint;
        Scene? scene = endpoint?.ReplicatedScene;
        NetworkComponentManager? networked = scene?.GetSystem<NetworkComponentManager>();
        if ((networked == null) || !networked.Has(entity))
        {
            return false;
        }

        int self = LocalPlayer;
        return (self >= 0) && (networked.Get(entity).Owner == (uint)self);
    }

    /// Host only: spawns `prefab` at `position` in the replicated scene, as the scene's prefab
    /// spawn does, and gives it a network id with the prefab, so every client spawns its own copy
    /// and a player who joins later gets it in the snapshot. The prefab's root needs a networked
    /// transform for its movement to follow. Unassigned on a client, offline, or for a prefab the
    /// scene cannot spawn.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A spawned prefab's entity references are remapped by reflection; see PrefabEntityRefs.")]
    public EntityHandle Spawn(Guid prefab, Float3 position) => SpawnFor(0, prefab, position);

    /// Host only: spawns as Spawn does, owned by `player` (nought the host), so that player's
    /// IsMine says yes for it and its owner shows on every peer.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A spawned prefab's entity references are remapped by reflection; see PrefabEntityRefs.")]
    public EntityHandle SpawnFor(int player, Guid prefab, Float3 position)
    {
        NetworkManager? endpoint = NetEndpoint;
        if ((endpoint == null) || !endpoint.Session.IsServer)
        {
            return EntityHandle.Invalid;
        }

        Scene? scene = endpoint.ReplicatedScene;
        PrefabSpawnSystem? spawner = scene?.GetSystem<PrefabSpawnSystem>();
        if (spawner == null)
        {
            return EntityHandle.Invalid;
        }

        EntityHandle entity = spawner.Spawn(prefab, position);
        if (scene!.IsValid(entity))
        {
            endpoint.Replication?.AssignNetworkId(scene, entity, prefab,
                (player > 0) ? (uint)player : 0);
        }

        return entity;
    }

    private static void WriteText(BitWriter writer, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        writer.WriteVarU32((uint)bytes.Length);
        writer.WriteBytes(bytes);
    }

    /// Points the message's RPC on `endpoint` at the handler: the kind read first, then what it
    /// says follows. A message of another kind than the handler takes, or one cut short, reaches
    /// nothing half read.
    private static void Install(NetworkManager endpoint, MessageHandler handler)
    {
        endpoint.Rpc.On(handler.Name, (sender, args) =>
        {
            // A client hears only from the host: player nought (its own id for the host connection
            // means nothing to a game).
            int from = endpoint.Session.IsClient ? 0 : (int)sender;
            MessageKind kind = (MessageKind)args.ReadU8();
            if (!args.Ok || (kind != handler.Kind))
            {
                return;
            }

            switch (kind)
            {
                case MessageKind.Number:
                    double value = args.ReadDouble();
                    if (args.Ok)
                    {
                        handler.OnNumber?.Invoke(from, value);
                    }

                    return;

                case MessageKind.Text:
                    uint size = args.ReadByteCount();
                    if (!args.Ok || (size > MaxTextBytes))
                    {
                        return;
                    }

                    byte[] bytes = new byte[size];
                    args.ReadBytes(bytes);

                    // Truncated: nothing half read reaches the game.
                    if (args.Ok)
                    {
                        handler.OnText?.Invoke(from, Encoding.UTF8.GetString(bytes));
                    }

                    return;

                default:
                    handler.OnPlain?.Invoke(from);
                    return;
            }
        });
    }

    private void Register(string name, MessageKind kind, Action<int>? plain,
        Action<int, double>? number, Action<int, string>? text)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if ((plain == null) && (number == null) && (text == null))
        {
            return;
        }

        MessageHandler? handler = null;
        foreach (MessageHandler existing in m_handlers)
        {
            if (string.Equals(existing.Name, name, StringComparison.Ordinal))
            {
                handler = existing;
            }
        }

        if (handler == null)
        {
            handler = new MessageHandler(name);
            m_handlers.Add(handler);
        }

        handler.Kind = kind;
        handler.OnPlain = plain;
        handler.OnNumber = number;
        handler.OnText = text;
        NetworkManager? endpoint = NetEndpoint;
        if (endpoint != null)
        {
            Install(endpoint, handler);
        }
    }

    /// Every handler, the player events and the relevance radius, on an endpoint just opened.
    private void InstallGameState(NetworkManager endpoint)
    {
        foreach (MessageHandler handler in m_handlers)
        {
            Install(endpoint, handler);
        }

        InstallPlayerEvents(endpoint);
        endpoint.Replication?.SetRelevanceRadius(m_relevanceRadius);
    }

    /// Points the endpoint's join and leave reporting at the game's handlers, read when an event
    /// comes, so a later OnJoin needs no reinstall.
    private void InstallPlayerEvents(NetworkManager? endpoint) =>
        endpoint?.SetPlayerEvents((joined, player) =>
        {
            Action<int>? handler = joined ? m_onJoin : m_onLeave;
            handler?.Invoke((int)player);
        });

    private void CallRpcTo(int player, string name, RpcTable.ArgumentWriter writeArgs)
    {
        NetworkManager? endpoint = NetEndpoint;
        if ((endpoint == null) || !endpoint.Session.IsServer || (player <= 0))
        {
            return;
        }

        foreach (NetPeer peer in endpoint.Session.Peers)
        {
            if (peer.Id == (uint)player)
            {
                endpoint.Rpc.Call(endpoint.Session, peer.Id, name, writeArgs);
                return;
            }
        }
    }

    private void CallRpc(string name, RpcTable.ArgumentWriter writeArgs)
    {
        NetworkManager? endpoint = NetEndpoint;
        if (endpoint == null)
        {
            return;
        }

        NetSession session = endpoint.Session;
        if (session.IsClient)
        {
            endpoint.Rpc.Call(session, session.ServerPeer, name, writeArgs);
        }
        else if (session.IsServer)
        {
            endpoint.Rpc.CallAll(session, name, writeArgs);
        }
    }

    /// One message name and what receives it. The Beef held one `ScriptDelegate` and the kind it
    /// took; here the kind picks which typed handler runs, so a wrongly shaped call cannot reach a
    /// handler expecting something else.
    private sealed class MessageHandler
    {
        public MessageHandler(string name) => Name = name;

        public string Name { get; }

        public MessageKind Kind { get; set; }

        public Action<int>? OnPlain { get; set; }

        public Action<int, double>? OnNumber { get; set; }

        public Action<int, string>? OnText { get; set; }
    }
}
