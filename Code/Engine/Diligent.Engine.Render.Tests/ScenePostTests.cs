using System;
using Diligent.Render;
using Xunit;
using static Diligent.Core.Math;
using static Diligent.Engine.Render.Tests.Near;

namespace Diligent.Engine.Render.Tests;

/// Turning an authored look into the renderer's per view configuration, and an editor
/// viewport's ephemeral overrides on top of it.
public sealed class ScenePostTests
{
    /// A DEFAULT block resolves to the renderer's historical globals, so authoring nothing
    /// looks exactly as it did before the settings existed.
    [Fact]
    public void ADefaultBlockResolvesToTheHistoricalGlobals()
    {
        PostProcessSettings settings = new PostProcessSettings();
        ViewPostConfig config = ScenePost.Resolve(settings);

        // Two to the nought.
        Assert.True(IsNear(config.Exposure, 1.0f));
        Assert.True(config.BloomEnabled);
        Assert.True(IsNear(config.BloomIntensity, 0.05f));
        Assert.Equal(0u, config.AoMode);
        Assert.True(IsNear(config.AoStrength, 0.6f));
    }

    /// Exposure is authored in STOPS and applied as a multiplier.
    [Fact]
    public void ExposureResolvesFromStopsToAMultiplier()
    {
        PostProcessSettings brighter = new PostProcessSettings
        {
            ExposureEV = 2.0f,
        };
        Assert.True(IsNear(ScenePost.Resolve(brighter).Exposure, 4.0f));

        PostProcessSettings darker = new PostProcessSettings
        {
            ExposureEV = -1.0f,
            AoMode = AoMode.SSAO,
            BloomEnabled = false,
        };
        ViewPostConfig config = ScenePost.Resolve(darker);
        Assert.True(IsNear(config.Exposure, 0.5f));
        Assert.Equal(2u, config.AoMode);
        Assert.False(config.BloomEnabled);
    }

    /// Which antialiasing runs is the quality level's, not the scene's: the scene's own resolves
    /// to none, with its TAA look kept for a level that runs TAA.
    [Fact]
    public void TheScenesOwnResolvesToNoAntialiasingKeepingItsLook()
    {
        PostProcessSettings temporal = new PostProcessSettings
        {
            TaaBlendFactor = 0.9f,
            FxaaSubpixel = 0.5f,
        };
        ViewPostConfig config = ScenePost.Resolve(temporal);
        Assert.False(config.TaaEnabled);
        Assert.False(config.FxaaEnabled);
        Assert.True(IsNear(config.TaaBlend, 0.9f));
        Assert.True(IsNear(config.FxaaSubpixel, 0.5f));
        Assert.False(config.NeedsMotion);
    }

    /// A view that needs no motion vectors draws its forward pass without them, so each effect
    /// that reprojects its history by velocity must be in the rule: missing, it would reproject
    /// by zero motion.
    [Fact]
    public void AViewNeedsMotionForTaaTemporalSsrAndSsgiAndForNothingElse()
    {
        PostProcessSettings authored = new PostProcessSettings
        {
            SsrEnabled = false,
            SsgiEnabled = false,
        };
        ViewPostConfig none = ScenePost.Resolve(authored);
        Assert.False(ScenePost.NeedsMotion(none, true));

        // Which antialiasing runs is the quality level's (QualityApply).
        ViewPostConfig taa = none;
        taa.TaaEnabled = true;
        Assert.True(ScenePost.NeedsMotion(taa, false));

        PostProcessSettings ssr = new PostProcessSettings
        {
            SsrEnabled = true,
            SsgiEnabled = false,
        };
        Assert.True(ScenePost.NeedsMotion(ScenePost.Resolve(ssr), true));

        // SSR alone reads no history.
        Assert.False(ScenePost.NeedsMotion(ScenePost.Resolve(ssr), false));

        PostProcessSettings ssgi = new PostProcessSettings
        {
            SsrEnabled = false,
            SsgiEnabled = true,
        };
        Assert.True(ScenePost.NeedsMotion(ScenePost.Resolve(ssgi), false));
    }

    [Fact]
    public void TheTonemapOperatorAndReflectionsMapStraightThrough()
    {
        PostProcessSettings clamped = new PostProcessSettings
        {
            TonemapOperator = TonemapOperator.Clamp,
        };
        Assert.False(ScenePost.Resolve(clamped).AgxTonemap);

        PostProcessSettings agx = new PostProcessSettings
        {
            TonemapOperator = TonemapOperator.AgX,
        };
        Assert.True(ScenePost.Resolve(agx).AgxTonemap);

        PostProcessSettings reflective = new PostProcessSettings
        {
            SsrEnabled = true,
            SsrIntensity = 0.7f,
        };
        ViewPostConfig ssr = ScenePost.Resolve(reflective);
        Assert.True(ssr.SsrEnabled);
        Assert.True(IsNear(ssr.SsrIntensity, 0.7f));

        PostProcessSettings bounced = new PostProcessSettings
        {
            SsgiEnabled = true,
            SsgiIntensity = 2.0f,
        };
        ViewPostConfig ssgi = ScenePost.Resolve(bounced);
        Assert.True(ssgi.SsgiEnabled);
        Assert.True(IsNear(ssgi.SsgiIntensity, 2.0f));
    }

    /// The adaptation WINDOW is authored in relative stops; the configuration carries the
    /// linear clamps the tonemap compares against.
    [Fact]
    public void TheAutoExposureWindowResolvesStopsToLinearClamps()
    {
        // Off by default, and no grading: a default block stays what it was.
        ViewPostConfig defaults = ScenePost.Resolve(new PostProcessSettings());
        Assert.False(defaults.AutoExposure);
        Assert.False(defaults.GradingLut.IsValid);
        Assert.True(IsNear(defaults.GradingLutSize, 0.0f));

        PostProcessSettings settings = new PostProcessSettings
        {
            AutoExposure = true,
            AutoExposureKey = 0.25f,
            AutoExposureSpeed = 3.0f,
            AutoExposureMinEV = -2.0f,
            AutoExposureMaxEV = 3.0f,
        };
        ViewPostConfig config = ScenePost.Resolve(settings);
        Assert.True(config.AutoExposure);
        Assert.True(IsNear(config.AutoExposureKey, 0.25f));
        Assert.True(IsNear(config.AutoExposureSpeed, 3.0f));
        Assert.True(IsNear(config.AutoExposureMin, 0.25f));
        Assert.True(IsNear(config.AutoExposureMax, 8.0f));
    }

    /// A grading reference with nothing behind it resolves to NO grading. The strip shape
    /// guard is only consulted on a live product.
    [Fact]
    public void AnUnresolvedGradingReferenceGradesNothing()
    {
        PostProcessSettings settings = new PostProcessSettings
        {
            GradingIntensity = 0.5f,
        };
        settings.GradingLut.SetId(new Guid(0x1, 0x2, 0x3, [0x4, 0x5, 0x6, 0x7, 0x8, 0x9, 0xA, 0xB]));

        ViewPostConfig config = ScenePost.Resolve(settings);
        Assert.False(config.GradingLut.IsValid);
        Assert.True(IsNear(config.GradingLutSize, 0.0f));
    }

    /// A single flag strips just its own effect, and leaves the adaptation alone.
    [Fact]
    public void OneOverrideFlagStripsOnlyItsEffect()
    {
        ViewPostConfig config = Base();
        ViewPostOverride over = new ViewPostOverride
        {
            DisableBloom = true,
        };
        ScenePost.ApplyOverride(ref config, over);
        Assert.False(config.BloomEnabled);
        Assert.Equal(1u, config.AoMode);
        Assert.True(config.AutoExposure);

        config = Base();
        over = new ViewPostOverride
        {
            DisableAo = true,
        };
        ScenePost.ApplyOverride(ref config, over);
        Assert.Equal(0u, config.AoMode);
        Assert.True(config.BloomEnabled);

        config = Base();
        over = new ViewPostOverride
        {
            DisableSsr = true,
        };
        ScenePost.ApplyOverride(ref config, over);
        Assert.False(config.SsrEnabled);

        config = Base();
        over = new ViewPostOverride
        {
            DisableAa = true,
        };
        ScenePost.ApplyOverride(ref config, over);
        Assert.False(config.TaaEnabled);
        Assert.False(config.FxaaEnabled);
    }

    /// The master toggle strips the effects but KEEPS exposure and tone mapping, or the image
    /// would not be displayable at all, and it FREEZES the adaptation: an editing viewport
    /// must not shift brightness as the camera crosses between dark and bright regions.
    [Fact]
    public void TheMasterToggleStripsEffectsAndFreezesAdaptation()
    {
        ViewPostConfig config = Base();
        ViewPostOverride over = new ViewPostOverride
        {
            DisablePost = true,
        };
        ScenePost.ApplyOverride(ref config, over);

        Assert.False(config.BloomEnabled);
        Assert.Equal(0u, config.AoMode);
        Assert.False(config.SsrEnabled);
        Assert.False(config.SsgiEnabled);
        Assert.False(config.TaaEnabled);
        Assert.False(config.AutoExposure);
        Assert.True(IsNear(config.Exposure, 2.0f));
    }

    [Fact]
    public void AnEmptyOverrideChangesNothing()
    {
        ViewPostConfig config = Base();
        ScenePost.ApplyOverride(ref config, new ViewPostOverride());
        Assert.True(config.BloomEnabled);
        Assert.True(config.SsrEnabled);
        Assert.True(config.TaaEnabled);
    }

    /// Every enabled, so an override has something to strip.
    private static ViewPostConfig Base() => new ViewPostConfig
    {
        BloomEnabled = true,
        AoMode = 1,
        SsrEnabled = true,
        SsgiEnabled = true,
        TaaEnabled = true,
        FxaaEnabled = false,
        Exposure = 2.0f,
        AutoExposure = true,
    };
}
