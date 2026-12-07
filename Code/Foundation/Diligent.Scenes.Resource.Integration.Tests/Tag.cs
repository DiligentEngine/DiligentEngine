using Diligent.Core.Serialization;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Scenes.Resource.Integration.Tests;

/// A serializable value component, so a stored scene carries something besides names.
[SerializableComponent("demo.Tag")]
public struct Tag : ISerializable
{
    public int Team;

    public Tag() => Team = 0;

    public void Serialize(ISerializer ar) => SerializeValue(ar, "team", ref Team);
}
