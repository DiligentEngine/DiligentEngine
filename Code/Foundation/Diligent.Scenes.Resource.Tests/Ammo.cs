using Diligent.Core.Serialization;
using Diligent.Resource;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Scenes.Resource.Tests;

/// A component holding a resource reference, so the post load bind has something to bind.
[SerializableComponent("test.Ammo")]
public struct Ammo : ISerializable, IComponentResources
{
    public int Rounds;

    /// Counts the binds, which is how a test sees the pass reach this component at all.
    public int Binds;

    public Ammo()
    {
        Rounds = 0;
        Binds = 0;
    }

    public void Serialize(ISerializer ar) => SerializeValue(ar, "rounds", ref Rounds);

    public void ResolveResources(ResourceManager manager) => Binds++;
}
