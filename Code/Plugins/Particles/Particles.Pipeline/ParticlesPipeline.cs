using Diligent.Core.Serialization;

namespace Particles;

/// Registration for the particle authoring types.
public static class ParticlesPipeline
{
    /// Hand written rather than generated: the asset describes ITSELF, for the same reason the
    /// cooked resource does, so a field walk would never see it.
    public static void RegisterAll(SerializableRegistry? registry = null)
    {
        SerializableRegistry target = registry ?? GlobalSerializableRegistry.Current;
        target.Register(TypeId.Of("Particles.ParticleEffectAsset"),
            () => new ParticleEffectAsset());
    }
}
