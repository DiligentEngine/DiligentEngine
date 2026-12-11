using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Render;
using Diligent.Resource;
using Diligent.Textures.Resource;

namespace Diligent.Engine.Render;

/// The authored LOOK of a scene: exposure, tonemap, bloom, occlusion, reflections and how the
/// antialiasing looks (which one runs is the quality level's).
///
/// ONE per scene, like the environment. The defaults match what the subsystem used before any of
/// this was authorable, so a scene looks the same until someone edits the block.
///
/// A CLASS for the same reason the environment block is one, and CopyTo stands for the Beef's
/// by value copy.
///
/// [Reflect] because the inspector writes a field through the generated descriptor, and the
/// attributes on each field are what it reads to lay the block out.
[Reflect]
[DisplayName("Post Processing")]
[Category("Rendering")]
public sealed class PostProcessSettings
{
    /// Where the values come from: the scene's own below, or Profile's while the source is
    /// Profile. The scene's alone: a profile carries no source.
    [SceneOnly]
    [Description("Where the values come from: this scene's own, or a shared Post Process Profile asset")]
    public SettingsSource Source = SettingsSource.Scene;

    [SceneOnly]
    [VisibleWhen("Source=1")]
    [Description("The shared Post Process Profile whose values this scene uses")]
    public Ref<PostProcessProfile> Profile = new Ref<PostProcessProfile>(Guid.Empty);

    /// Photographic STOPS: the tonemap applies two to this power, so nought is neutral, plus one
    /// is a stop brighter and minus one a stop darker.
    [Range(-8.0f, 8.0f, 0.05f)]
    [DisplayName("Exposure (EV)")]
    [Description("Exposure in stops; the tonemap applies 2^EV (0 = neutral)")]
    public float ExposureEV;

    [DisplayName("Tonemap")]
    public TonemapOperator TonemapOperator = TonemapOperator.AgX;

    [DisplayName("Bloom")]
    public bool BloomEnabled = true;

    [Range(0.0f, 4.0f, 0.01f)]
    public float BloomThreshold = 1.0f;

    [Range(0.0f, 1.0f, 0.01f)]
    public float BloomKnee = 0.6f;

    [Range(0.0f, 1.0f, 0.005f)]
    public float BloomIntensity = 0.05f;

    [DisplayName("Ambient Occlusion")]
    public AoMode AoMode = AoMode.Off;

    /// The master mix, from nought to one, over the estimator's own settings below.
    [Range(0.0f, 1.0f, 0.01f)]
    [VisibleWhen("AoMode=1,2")]
    [Description("Master AO mix (0 = none, 1 = full)")]
    public float AoStrength = 0.6f;

    [Range(0.05f, 4.0f, 0.05f)]
    [VisibleWhen("AoMode=1,2")]
    public float AoRadius = 0.5f;

    [Range(0.0f, 4.0f, 0.05f)]
    [VisibleWhen("AoMode=1,2")]
    public float AoIntensity = 1.0f;

    [DisplayName("Screen-Space Reflections")]
    public bool SsrEnabled;

    [Range(0.0f, 2.0f, 0.02f)]
    public float SsrIntensity = 1.0f;

    /// One additive diffuse bounce, accumulated over time.
    [DisplayName("Screen-Space GI")]
    [Description("One temporal diffuse bounce gathered from the visible scene")]
    public bool SsgiEnabled;

    [Range(0.0f, 3.0f, 0.02f)]
    [VisibleWhen("SsgiEnabled")]
    public float SsgiIntensity = 1.0f;

    /// Eye adaptation: the exposure follows the scene's average luminance, clamped to a window
    /// around the authored stops. Off leaves the fixed value alone.
    [DisplayName("Auto Exposure")]
    [Description("Exposure follows the scene's average luminance")]
    public bool AutoExposure;

    /// The middle grey the average is mapped to.
    [Range(0.02f, 1.0f, 0.01f)]
    [DisplayName("Auto Exposure Key")]
    public float AutoExposureKey = 0.18f;

    /// The adaptation rate, per second.
    [Range(0.1f, 10.0f, 0.1f)]
    [DisplayName("Adaptation Speed")]
    public float AutoExposureSpeed = 2.0f;

    /// The clamp window, in stops, relative to the authored exposure.
    [Range(-8.0f, 0.0f, 0.25f)]
    [DisplayName("Auto Exposure Min (EV)")]
    public float AutoExposureMinEV = -4.0f;

    [Range(0.0f, 8.0f, 0.25f)]
    [DisplayName("Auto Exposure Max (EV)")]
    public float AutoExposureMaxEV = 4.0f;

    /// A strip lookup texture, whose width is the size squared and whose height is the size.
    /// Author a neutral strip, grade it, and import it linear so the samples pass through
    /// undecoded. Unset means no grading.
    [DisplayName("Grading LUT")]
    [Description("Neutral strip LUT (256x16, Color Space = Linear), graded in an image editor")]
    public Ref<Texture> GradingLut = new Ref<Texture>(Guid.Empty);

    [Range(0.0f, 1.0f, 0.01f)]
    [DisplayName("Grading Intensity")]
    public float GradingIntensity = 1.0f;

    /// How each antialiasing looks where it runs. Which one runs (TAA, FXAA or none) is the
    /// quality level's (RenderQualitySettings.Antialiasing), not the scene's.
    ///
    /// The history weight.
    [Range(0.5f, 0.99f, 0.005f)]
    [DisplayName("TAA Blend")]
    [Description("TAA history weight (higher = steadier, more ghosting), where the quality level runs TAA")]
    public float TaaBlendFactor = 0.97f;

    /// The variance clip box half width.
    [Range(0.5f, 3.0f, 0.05f)]
    [DisplayName("TAA Variance Gamma")]
    public float TaaVarianceGamma = 1.25f;

    /// Subpixel aliasing removal.
    [Range(0.0f, 1.0f, 0.05f)]
    [DisplayName("FXAA Subpixel")]
    public float FxaaSubpixel = 0.75f;

    /// Every default above is a field initialiser, so this block must be made with `new` and
    /// never `default`: a defaulted one has no bloom, a Clamp tonemap and a zero TAA blend.
    public PostProcessSettings()
    {
    }

    /// Every field into `other`: what assigning the Beef's struct did.
    public void CopyTo(PostProcessSettings other)
    {
        ArgumentNullException.ThrowIfNull(other);

        other.Source = Source;
        other.Profile = Profile;
        other.ExposureEV = ExposureEV;
        other.TonemapOperator = TonemapOperator;
        other.BloomEnabled = BloomEnabled;
        other.BloomThreshold = BloomThreshold;
        other.BloomKnee = BloomKnee;
        other.BloomIntensity = BloomIntensity;
        other.AoMode = AoMode;
        other.AoStrength = AoStrength;
        other.AoRadius = AoRadius;
        other.AoIntensity = AoIntensity;
        other.SsrEnabled = SsrEnabled;
        other.SsrIntensity = SsrIntensity;
        other.SsgiEnabled = SsgiEnabled;
        other.SsgiIntensity = SsgiIntensity;
        other.AutoExposure = AutoExposure;
        other.AutoExposureKey = AutoExposureKey;
        other.AutoExposureSpeed = AutoExposureSpeed;
        other.AutoExposureMinEV = AutoExposureMinEV;
        other.AutoExposureMaxEV = AutoExposureMaxEV;
        other.GradingLut = GradingLut;
        other.GradingIntensity = GradingIntensity;
        other.TaaBlendFactor = TaaBlendFactor;
        other.TaaVarianceGamma = TaaVarianceGamma;
        other.FxaaSubpixel = FxaaSubpixel;
    }
}
