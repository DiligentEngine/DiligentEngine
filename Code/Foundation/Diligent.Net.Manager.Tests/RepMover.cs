using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Net.Replication;
using Diligent.Scenes;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Net.Manager.Tests;

/// A minimal replicated component, so a manager driven exchange has state to carry.
[SerializableComponent("test.RepMover")]
public struct RepMover : ISerializable
{
    [Replicated]
    public Float3 Position;

    [Replicated]
    public int Health;

    public RepMover()
    {
        Position = Float3.Zero;
        Health = 0;
    }

    public void Serialize(ISerializer ar)
    {
        SerializeValue(ar, "position", ref Position);
        SerializeValue(ar, "health", ref Health);
    }
}

public sealed class RepMoverManager : SerializableComponentManager<RepMover>
{
}
