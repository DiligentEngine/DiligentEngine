using Diligent.Core.Serialization;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Scenes.Resource.Tests;

/// A component naming a scene: where a level's exit leads.
[SerializableComponent("test.LevelExit")]
public struct LevelExit : ISerializable
{
    public SceneRef Next;
    public float Radius;

    public LevelExit()
    {
        Next = default;
        Radius = 1.0f;
    }

    public void Serialize(ISerializer ar)
    {
        ar.Key("next");
        Next.Serialize(ar);
        SerializeValue(ar, "radius", ref Radius);
    }
}

public class LevelExitManager : SerializableComponentManager<LevelExit>
{
}
