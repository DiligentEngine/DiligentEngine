using System;
using System.Diagnostics.CodeAnalysis;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Net.Replication;

/// A stable, server assigned handle for a replicated entity. Wire carried; nought is unassigned.
///
/// Distinct from EntityHandle, which is an index and generation and is process local, and from the
/// persisted Guid, which is disk identity. NetworkId is the compact id peers agree on for the
/// lifetime of a networked entity.
public struct NetworkId : IEquatable<NetworkId>
{
    public uint Value;

    public NetworkId() => Value = 0;

    public NetworkId(uint value) => Value = value;

    public static NetworkId Invalid => new NetworkId(0);

    public readonly bool IsValid => Value != 0;

    public static bool operator ==(NetworkId a, NetworkId b) => a.Value == b.Value;

    public static bool operator !=(NetworkId a, NetworkId b) => a.Value != b.Value;

    public readonly bool Equals(NetworkId other) => Value == other.Value;

    public override readonly bool Equals(object? obj) => (obj is NetworkId other) && Equals(other);

    public override readonly int GetHashCode() => (int)Value;
}

/// Who owns an entity's replicated state.
///
/// Server authoritative is the DEFAULT, because it is the anti cheat position: a client that can
/// assert its own state can assert anything. Per entity Client authority is the escape hatch for
/// host migration and client owned avatars.
public enum NetworkAuthority : byte
{
    Server,
    Client,
}

/// Marks a component field for replication.
///
/// A real attribute rather than a string keyed property mark looked up through reflection tables,
/// so a typo is a compile error rather than a field that silently never replicates.
///
/// The Beef carried `ReflectUser = .Type | .NonStaticFields` on it, because its reflection was
/// opt-in and marking one field had to switch on field reflection for the containing type. C#
/// reflection is not opt-in, so the attribute is only the mark; what the PLAYER needs is for the
/// fields to survive trimming, which an attribute cannot ask for on its user's behalf (see open
/// question 6).
[AttributeUsage(AttributeTargets.Field, Inherited = false, AllowMultiple = false)]
public sealed class ReplicatedAttribute : Attribute
{
}

/// Tags an entity as replicated.
///
/// The server assigns the NetworkId and the client mirrors it. Persistent, because a designer can
/// mark an entity networked in the editor, so it rides SerializableComponentManager. Its own
/// fields are IDENTITY, not replicated state: none carries [Replicated], so the field codec never
/// touches them.
///
/// The editor READS the identity and writes nothing: Authority is the gate a behaviour needs (the
/// owning side drives, the rest interpolate) and Id is for logging. Replication owns both, and
/// neither is itself replicated, so an inspector or an agent assigning Authority would desync the
/// two sides silently. Prefab is replication's bookkeeping.
[SerializableComponent("net.Network")]
[Description("Marks the entity as networked, giving it a network id and an owner, server or client.")]
public struct NetworkComponent : ISerializable
{
    [ReadOnly]
    public NetworkId Id;

    [ReadOnly]
    public NetworkAuthority Authority;

    /// The source prefab for a network spawn. Unset means a bare, non prefab networked entity.
    public Guid Prefab;

    /// The player it belongs to: nought is the host, else the client's PeerId on the server (the
    /// id the session's welcome tells that client). Set at spawn and sent in the spawn record, so
    /// every peer knows whose an entity is. Runtime state, not saved with the scene.
    [ReadOnly]
    public uint Owner;

    public NetworkComponent()
    {
        Id = default;
        Authority = NetworkAuthority.Server;
        Prefab = default;
        Owner = 0;
    }

    public void Serialize(ISerializer ar)
    {
        SerializeValue(ar, "id", ref Id.Value);

        byte authority = (byte)Authority;
        SerializeValue(ar, "authority", ref authority);
        Authority = (NetworkAuthority)authority;

        SerializeValue(ar, "prefab", ref Prefab);
    }
}

/// A replicated transform: an entity's LOCAL transform, mirrored over the network. Add it
/// alongside a NetworkComponent to replicate movement.
///
/// Unlike NetworkComponent's identity fields, these ARE replicated, so the field codec and
/// interpolation handle them. It is the engine's bridge between the reflected component
/// replication pipe and the transform the entity system stores, which is not reflected: the
/// server copies the entity transform INTO this component before sending, and the client applies
/// this component, interpolated, BACK onto the entity transform after receiving.
[SerializableComponent("net.Transform")]
[Description("Sends the entity's position, rotation and scale over the network, smoothed on clients.")]
public struct NetworkedTransform : ISerializable
{
    [Replicated]
    public Float3 Position;

    [Replicated]
    public Quaternion Rotation;

    [Replicated]
    public Float3 Scale;

    public NetworkedTransform()
    {
        Position = Float3.Zero;
        Rotation = Quaternion.Identity;
        Scale = Float3.One;
    }

    public void Serialize(ISerializer ar)
    {
        SerializeValue(ar, "position", ref Position);
        SerializeValue(ar, "rotation", ref Rotation);
        SerializeValue(ar, "scale", ref Scale);
    }
}

/// The pool of network identity tags.
public sealed class NetworkComponentManager : SerializableComponentManager<NetworkComponent>
{
}

/// The pool of replicated transforms.
public sealed class NetworkedTransformComponentManager
    : SerializableComponentManager<NetworkedTransform>
{
}

/// The seam a replication architecture implements: StateReplication, which sends server
/// authoritative property snapshots, against a CommandReplication that would send lockstep input
/// instead.
///
/// A snapshot is written on the server and applied on the client, both over the bit stream.
public interface IReplicationModel
{
    /// Annotated because an implementation reads components by reflection, and the annotations
    /// have to match across the interface and its implementations.
    [RequiresUnreferencedCode("A replication model reflects over components; see open question 6.")]
    void CaptureSnapshot(Scene scene, BitWriter outWriter);

    [RequiresUnreferencedCode("A replication model reflects over components; see open question 6.")]
    void ApplySnapshot(Scene scene, BitReader reader);
}
