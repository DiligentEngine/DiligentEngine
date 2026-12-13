using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;

namespace Particles;

/// The particles domain's New Asset creator: an effect from the default seed, under
/// ParticleEffects/ unless a group was picked.
public static class ParticleCreators
{
    public static void Register(AssetCreatorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _ = registry.Register(Make());
    }

    /// File > New's particle effect, added through the plugin's pipeline services: recorded
    /// against the plugin, and taken out again as it unloads.
    public static void AddCreators(PipelinePluginServices services)
    {
        ArgumentNullException.ThrowIfNull(services);

        _ = services.AddCreator(Make());
    }

    /// A new effect: one continuous system rising under gravity, visible the moment it plays.
    public static void SeedDefaultEffect(ParticleEffect effect) => _ = AddDefaultSystem(effect);

    /// Adds the default system (a continuous fountain: a lifetime, a velocity, a size, a colour
    /// and gravity) after the effect's others: what the seed and the editor's Add System make.
    public static ParticleSystem AddDefaultSystem(ParticleEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);

        ParticleSystem system = effect.AddSystem(2000);
        system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(1.5f, 2.5f);
        system.AddInitializer<VelocityInitializer>().BaseVelocity =
            new Float3(0.0f, 5.0f, 0.0f);
        _ = system.AddInitializer<SizeInitializer>();
        _ = system.AddInitializer<ColorInitializer>();
        _ = system.AddBehavior<GravityBehavior>();
        system.Emitter.Mode = EmissionMode.Continuous;
        system.Emitter.SpawnRate = 120.0f;
        return system;
    }

    private static AssetCreator Make() =>
        new AssetCreator("Particle Effect", string.Empty, typeof(ParticleEffectAsset), context =>
        {
            ParticleEffectAsset asset = new ParticleEffectAsset();
            SeedDefaultEffect(asset.Effect);
            Instance? instance = AssetCreator.CreateWritten(context.Target,
                context.NameOr("ParticleEffect"), typeof(ParticleEffectAsset), asset);
            if (instance != null)
            {
                GlobalLogger.Log(LogLevel.Information,
                    $"Pipeline: created particle effect '{instance.GetPath()}'");
            }

            return instance;
        }).Under("ParticleEffects");
}
