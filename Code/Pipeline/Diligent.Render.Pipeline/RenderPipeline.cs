using Diligent.Core.Serialization;

namespace Diligent.Render.Pipeline;

/// Registration for the render authoring types.
public static class RenderPipeline
{
    /// Hand written rather than generated: the assets describe THEMSELVES, so a field walk would
    /// never see them.
    public static void RegisterAll(SerializableRegistry? registry = null)
    {
        SerializableRegistry target = registry ?? GlobalSerializableRegistry.Current;
        target.Register(TypeId.Of("Diligent.Render.Pipeline.EnvironmentProfileAsset"),
            () => new EnvironmentProfileAsset());
        target.Register(TypeId.Of("Diligent.Render.Pipeline.PostProcessProfileAsset"),
            () => new PostProcessProfileAsset());
        target.Register(TypeId.Of("Diligent.Render.Pipeline.RenderQualityAsset"),
            () => new RenderQualityAsset());
    }
}
