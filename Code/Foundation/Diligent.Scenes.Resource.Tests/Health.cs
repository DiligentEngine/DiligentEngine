using Diligent.Core.Serialization;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Scenes.Resource.Tests;

/// A serializable value component, naming itself on disk.
[SerializableComponent("test.Health")]
public struct Health : ISerializable
{
    public float Value;
    public int Armour;

    /// A reference to ANOTHER entity, which is what prefab spawning has to remap.
    public EntityRef Target;

    public Health()
    {
        Value = 100.0f;
        Armour = 0;
        Target = default;
    }

    public void Serialize(ISerializer ar)
    {
        SerializeValue(ar, "value", ref Value);
        SerializeValue(ar, "armour", ref Armour);
        EntityRefSerializing.Serialize(ar, ref Target);
    }
}
