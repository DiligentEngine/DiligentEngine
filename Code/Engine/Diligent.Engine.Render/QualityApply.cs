using System;
using Diligent.Render;

namespace Diligent.Engine.Render;

/// A quality level over what a scene asks for. An Off tier turns its effect off whatever the
/// scene asks; no tier turns an effect on.
public static class QualityApply
{
    /// A tier's value of three: Low's, Medium's or High's. Off takes Low's; its effect does not
    /// run.
    public static T TierValue<T>(QualityTier tier, T low, T medium, T high) =>
        (tier == QualityTier.High) ? high : ((tier == QualityTier.Medium) ? medium : low);

    /// The shadow textures' sizes a shadows tier takes: each cascade's resolution and the local
    /// light atlas's tile. High is the sizes they had before the levels; Off draws none, so it
    /// takes Low's.
    public static (uint Cascade, uint AtlasTile) ShadowResolutionFor(QualityTier tier) =>
        (TierValue<uint>(tier, 512, 768, 1024), TierValue<uint>(tier, 256, 512, 512));

    /// The face resolution an environment tier gives the sky's prefiltered lighting (each
    /// scene's): High is the size it had before the levels.
    public static uint EnvironmentResolutionFor(ResolutionTier tier) =>
        (tier == ResolutionTier.Low) ? 128u : 256u;

    /// The face resolution an environment tier gives every reflection probe (one shared array):
    /// High is the size it had before the levels.
    public static uint ProbeResolutionFor(ResolutionTier tier) =>
        (tier == ResolutionTier.Low) ? 64u : 128u;

    /// Over a view's resolved post: an Off tier turns its effect off (the scene's values stay,
    /// for a level that allows it), the other tiers set what each effect may cost (High is each
    /// pass's full budget), and the scene pass takes the level's MSAA count. With `antialiasing`
    /// the view also takes the level's antialiasing; without it (a sample's debug panel set its
    /// own), the resolved one stays.
    public static void Apply(ref ViewPostConfig config, RenderQualitySettings quality,
        bool antialiasing)
    {
        ArgumentNullException.ThrowIfNull(quality);

        config.SsaoSamples = TierValue<byte>(quality.AmbientOcclusion, 8, 12, 16);
        config.GtaoSlices = TierValue<byte>(quality.AmbientOcclusion, 2, 2, 3);
        config.GtaoSteps = TierValue<byte>(quality.AmbientOcclusion, 4, 6, 6);
        config.SsrMaxSteps = TierValue<byte>(quality.Reflections, 32, 64, 96);
        config.SsgiRayCount = TierValue<byte>(quality.GlobalIllumination, 1, 2, 4);
        config.SsgiMaxSteps = 12;
        config.BloomMaxLevels = TierValue<byte>(quality.Bloom, 4, 5, 7);
        if (quality.Bloom == QualityTier.Off)
        {
            config.BloomEnabled = false;
        }

        if (quality.AmbientOcclusion == QualityTier.Off)
        {
            // AoMode.Off.
            config.AoMode = 0;
        }

        if (quality.Reflections == QualityTier.Off)
        {
            config.SsrEnabled = false;
        }

        if (quality.GlobalIllumination == QualityTier.Off)
        {
            config.SsgiEnabled = false;
        }

        config.MsaaSamples = (byte)Math.Max(quality.MsaaSamples, 1);
        if (antialiasing)
        {
            config.TaaEnabled = quality.Antialiasing == AaMode.TAA;
            config.FxaaEnabled = quality.Antialiasing == AaMode.FXAA;

            // The caller ORs in the reflection and GI passes' own temporal needs.
            config.NeedsMotion = config.TaaEnabled;
        }
    }

    /// Over a scene's extracted frame: shadows Off draws none, and the level's cap shortens the
    /// scene's shadow reach (a cap of nought leaves it). After the lights and the environment are
    /// extracted.
    public static void Apply(ExtractedScene scene, RenderQualitySettings quality)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(quality);

        if (quality.Shadows == QualityTier.Off)
        {
            scene.DisableShadows();
        }

        if ((quality.ShadowDistanceMax > 0.0f)
            && (scene.ShadowSettings.Distance > quality.ShadowDistanceMax))
        {
            SceneShadowSettings capped = scene.ShadowSettings;
            capped.Distance = quality.ShadowDistanceMax;
            scene.SetShadowSettings(capped);
        }
    }
}
