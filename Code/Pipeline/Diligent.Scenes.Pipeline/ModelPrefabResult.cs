namespace Diligent.Scenes.Pipeline;

using Diligent.Content;

/// What generating a prefab or scene from a model manifest produced.
public struct ModelPrefabResult
{
    /// The prefab or scene instance, borrowed from its database; null when generation failed.
    public Instance? Instance;

    /// An existing instance was refreshed, on a re-import.
    public bool Regenerated;
}
