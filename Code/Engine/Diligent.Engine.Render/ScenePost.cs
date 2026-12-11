using System;
using Diligent.Render;
using Diligent.Textures.Resource;
using static Diligent.Core.Math;

namespace Diligent.Engine.Render;

/// Turning a scene's AUTHORED look into the renderer's per view configuration.
///
/// The two are deliberately different shapes: what an artist authors is stops and mode
/// enums, what a pass wants is multipliers and booleans.
public static class ScenePost
{
    /// Whether a view's post settings read motion vectors: TAA, SSR with its temporal pass
    /// (`ssrTemporal`, frame global in the reflection pass's parameters), and SSGI, whose temporal
    /// resolve reprojects by velocity. A view that needs none draws its forward pass without them
    /// (NO_MOTION), so an effect that reads them and is missing here reprojects its history by
    /// zero motion.
    public static bool NeedsMotion(ViewPostConfig post, bool ssrTemporal) =>
        post.TaaEnabled || (post.SsrEnabled && ssrTemporal) || post.SsgiEnabled;

    public static ViewPostConfig Resolve(PostProcessSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        ViewPostConfig config = new ViewPostConfig
        {
            // Authored in stops, applied as a linear multiplier.
            Exposure = Pow(2.0f, settings.ExposureEV),
            AgxTonemap = settings.TonemapOperator == TonemapOperator.AgX,

            BloomEnabled = settings.BloomEnabled,
            BloomThreshold = settings.BloomThreshold,
            BloomKnee = settings.BloomKnee,
            BloomIntensity = settings.BloomIntensity,

            AoMode = (uint)settings.AoMode,
            AoStrength = settings.AoStrength,
            AoRadius = settings.AoRadius,
            AoIntensity = settings.AoIntensity,

            // How each antialiasing looks; which one runs is the quality level's (QualityApply).
            TaaEnabled = false,
            TaaBlend = settings.TaaBlendFactor,
            TaaGamma = settings.TaaVarianceGamma,
            FxaaEnabled = false,
            FxaaSubpixel = settings.FxaaSubpixel,

            SsrEnabled = settings.SsrEnabled,
            SsrIntensity = settings.SsrIntensity,
            SsgiEnabled = settings.SsgiEnabled,
            SsgiIntensity = settings.SsgiIntensity,

            // Only the temporal half is known here. The reflection pass's own temporal flag is
            // frame global rather than per view, so the caller resolves the rest with NeedsMotion.
            NeedsMotion = false,

            AutoExposure = settings.AutoExposure,
            AutoExposureKey = settings.AutoExposureKey,
            AutoExposureSpeed = settings.AutoExposureSpeed,

            // The window is authored in relative stops; the tonemap clamps a linear multiplier.
            AutoExposureMin = Pow(2.0f, settings.AutoExposureMinEV),
            AutoExposureMax = Pow(2.0f, settings.AutoExposureMaxEV),
        };

        Texture? lut = settings.GradingLut.Get;
        if (lut != null)
        {
            // A strip's height is the lookup size, so a 256 by 16 strip holds sixteen slices.
            // A texture no wider than it is tall is NOT a strip: ignore it rather than garble
            // the grade.
            if (lut.View.IsValid && (lut.Height >= 2) && (lut.Width == lut.Height * lut.Height))
            {
                config.GradingLut = lut.View;
                config.GradingLutUid = lut.Uid;
                config.GradingLutSize = lut.Height;
                config.GradingIntensity = settings.GradingIntensity;
            }
        }

        return config;
    }

    /// Applies an editor viewport's EPHEMERAL show flags, which strip effects for editing
    /// clarity and are never written back to the scene.
    ///
    /// Does NOT recompute the motion requirement: the caller settles that afterwards, since
    /// it also depends on the frame global reflection flag.
    public static void ApplyOverride(ref ViewPostConfig config, ViewPostOverride over)
    {
        if (over.DisablePost || over.DisableBloom)
        {
            config.BloomEnabled = false;
        }

        if (over.DisablePost || over.DisableAo)
        {
            config.AoMode = 0;
        }

        if (over.DisablePost || over.DisableSsr)
        {
            config.SsrEnabled = false;
        }

        if (over.DisablePost || over.DisableSsgi)
        {
            config.SsgiEnabled = false;
        }

        if (over.DisablePost || over.DisableAa)
        {
            config.TaaEnabled = false;
            config.FxaaEnabled = false;
        }

        if (over.DisablePost)
        {
            // Editing clarity: the viewport must not shift brightness as the camera crosses
            // between dark and bright regions, so the authored exposure is frozen.
            config.AutoExposure = false;
        }

        // Multisampling is an INDEPENDENT toggle, which neither the post nor the aa flag
        // touches. Zero leaves the resolved count alone.
        if (over.MsaaOverride != 0)
        {
            config.MsaaSamples = over.MsaaOverride;
        }
    }
}
