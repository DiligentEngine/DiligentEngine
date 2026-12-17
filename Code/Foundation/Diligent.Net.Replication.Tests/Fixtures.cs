using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Net.Replication.Tests;

/// A stand in networked component: a transform like mix of replicated and local only fields, plus
/// a marked but UNSUPPORTED field, so layout exclusion is exercised.
///
/// A Guid for the unsupported case: it tests the rule without giving a value component something
/// to own.
[SerializableComponent("test.Mover")]
public struct Mover : ISerializable
{
    [Replicated]
    public Float3 Position;

    [Replicated]
    public Quaternion Rotation;

    [Replicated]
    public float Speed;

    [Replicated]
    public bool Grounded;

    [Replicated]
    public int Health;

    /// Unmarked, so it stays local.
    public float LocalOnly;

    /// Marked, but of a type the codec cannot encode, so the harvest drops it.
    [Replicated]
    public Guid Tag;

    public Mover()
    {
        Position = Float3.Zero;
        Rotation = Quaternion.Identity;
        Speed = 0.0f;
        Grounded = false;
        Health = 0;
        LocalOnly = 0.0f;
        Tag = default;
    }

    public void Serialize(ISerializer ar)
    {
        SerializeValue(ar, "position", ref Position);
        SerializeValue(ar, "rotation", ref Rotation);
        SerializeValue(ar, "speed", ref Speed);
        SerializeValue(ar, "grounded", ref Grounded);
        SerializeValue(ar, "health", ref Health);
        SerializeValue(ar, "localOnly", ref LocalOnly);
        Serializing.Serialize(ar, ref Tag);
    }
}

/// A serializable pool, so a Mover can live in a scene and carry the wire tag "test.Mover".
public sealed class MoverManager : SerializableComponentManager<Mover>
{
}

/// State a manager keeps itself, as a script behaviour's properties are: no field is marked
/// replicated; the manager writes and reads its own bytes (IReplicatedStateSource).
[SerializableComponent("test.Mood")]
public struct Mood : ISerializable
{
    public int Value;

    /// How often a peer's state was applied.
    public int Reads;

    public Mood()
    {
        Value = 0;
        Reads = 0;
    }

    public void Serialize(ISerializer ar) => SerializeValue(ar, "mood", ref Value);
}

public sealed class MoodManager : SerializableComponentManager<Mood>, IReplicatedStateSource
{
    public override IReplicatedStateSource AsReplicatedStateSource => this;

    public bool WriteReplicatedState(EntityHandle entity, List<byte> outState)
    {
        ArgumentNullException.ThrowIfNull(outState);

        ref readonly Mood mood = ref Get(entity);
        if (Unsafe.IsNullRef(in mood) || (mood.Value < 0))
        {
            // A negative mood: nothing to send.
            return false;
        }

        outState.Clear();
        for (int i = 0; i < 4; i++)
        {
            outState.Add((byte)(((uint)mood.Value >> (8 * i)) & 0xFF));
        }

        return true;
    }

    public void ReadReplicatedState(EntityHandle entity, ReadOnlySpan<byte> state)
    {
        ref Mood mood = ref Edit(entity);
        if (Unsafe.IsNullRef(ref mood) || (state.Length != 4))
        {
            return;
        }

        uint value = 0;
        for (int i = 0; i < 4; i++)
        {
            value |= (uint)state[i] << (8 * i);
        }

        mood.Value = (int)value;
        mood.Reads++;
    }
}
