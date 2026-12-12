using Diligent.Core.Serialization;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Editor.Scene.Tests;

/// A serializable component, so a destroy or remove undo restores it from its bytes.
[SerializableComponent("test.health")]
public struct Health : ISerializable
{
    public int Amount;

    public void Serialize(ISerializer ar) => SerializeValue(ar, "amount", ref Amount);
}
