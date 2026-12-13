using Diligent.Core.Serialization;

namespace Diligent.Behavior.Pipeline;

/// Registration for the behaviour authoring types: the class asset a project holds one of per
/// behaviour class.
public static class BehaviorPipeline
{
    public static void RegisterAll(SerializableRegistry? registry = null)
    {
        SerializableRegistry target = registry ?? GlobalSerializableRegistry.Current;
        target.Register(BehaviorClassAsset.StableTypeId, () => new BehaviorClassAsset());
    }
}
