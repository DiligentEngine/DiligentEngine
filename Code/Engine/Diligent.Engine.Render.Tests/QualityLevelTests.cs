using Diligent.Render;
using Diligent.RHI;
using Diligent.RHI.Null;
using Diligent.Scenes;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Engine.Render.Tests;

/// A quality level over what a scene asks for: an Off tier turns its effect off, the level sets
/// the MSAA count and the antialiasing, its shadows Off draws none and its cap shortens their
/// reach; no tier turns an effect on.
public sealed class QualityLevelTests
{
    [Fact]
    public void ALevelTurnsEffectsOffAndSetsTheMsaaAndAaNeverTurningOneOn()
    {
        // A scene that asks for everything.
        PostProcessSettings scene = new PostProcessSettings
        {
            AoMode = AoMode.GTAO,
            SsrEnabled = true,
            SsgiEnabled = true,
            BloomEnabled = true,
            TaaBlendFactor = 0.9f,
        };

        // The engine's own highest: every effect the scene asks for runs, at 4x MSAA, with no
        // AA.
        {
            ViewPostConfig config = ScenePost.Resolve(scene);
            QualityApply.Apply(ref config, new RenderQualitySettings(), true);
            Assert.Equal((uint)AoMode.GTAO, config.AoMode);
            Assert.True(config.SsrEnabled && config.SsgiEnabled && config.BloomEnabled);
            Assert.Equal(4, config.MsaaSamples);
            Assert.False(config.TaaEnabled || config.FxaaEnabled);
        }

        // A phone's level: each Off turns its effect off; MSAA off; TAA runs, with the scene's
        // look.
        RenderQualitySettings phone = new RenderQualitySettings
        {
            MsaaSamples = 1,
            Antialiasing = AaMode.TAA,
            AmbientOcclusion = QualityTier.Off,
            Reflections = QualityTier.Off,
            GlobalIllumination = QualityTier.Off,
            Bloom = QualityTier.Off,
        };
        {
            ViewPostConfig config = ScenePost.Resolve(scene);
            QualityApply.Apply(ref config, phone, true);
            Assert.Equal(0u, config.AoMode);
            Assert.False(config.SsrEnabled || config.SsgiEnabled || config.BloomEnabled);
            Assert.Equal(1, config.MsaaSamples);
            Assert.True(config.TaaEnabled && IsNear(config.TaaBlend, 0.9f));

            // TAA reads motion vectors.
            Assert.True(config.NeedsMotion);
        }

        // FXAA: no motion. A level whose tiers are High turns nothing on that the scene left
        // off.
        {
            PostProcessSettings plain = new PostProcessSettings
            {
                BloomEnabled = false,
            };
            RenderQualitySettings fxaa = new RenderQualitySettings
            {
                Antialiasing = AaMode.FXAA,
            };
            ViewPostConfig config = ScenePost.Resolve(plain);
            QualityApply.Apply(ref config, fxaa, true);
            Assert.True(config.FxaaEnabled);
            Assert.False(config.TaaEnabled || config.NeedsMotion);
            Assert.Equal(0u, config.AoMode);
            Assert.False(config.SsrEnabled || config.SsgiEnabled || config.BloomEnabled);
        }

        // The tiers set what each effect may cost: High each pass's full budget, Medium and Low
        // less.
        {
            ViewPostConfig high = ScenePost.Resolve(scene);
            QualityApply.Apply(ref high, new RenderQualitySettings(), true);
            Assert.True((high.SsaoSamples == 16) && (high.GtaoSlices == 3)
                && (high.GtaoSteps == 6));
            Assert.True((high.SsrMaxSteps == 96) && (high.SsgiRayCount == 4)
                && (high.SsgiMaxSteps == 12));
            Assert.Equal(7, high.BloomMaxLevels);

            RenderQualitySettings medium = new RenderQualitySettings
            {
                AmbientOcclusion = QualityTier.Medium,
                Reflections = QualityTier.Medium,
                GlobalIllumination = QualityTier.Medium,
                Bloom = QualityTier.Medium,
            };
            ViewPostConfig mid = ScenePost.Resolve(scene);
            QualityApply.Apply(ref mid, medium, true);
            Assert.True((mid.SsaoSamples == 12) && (mid.GtaoSlices == 2) && (mid.GtaoSteps == 6));
            Assert.True((mid.SsrMaxSteps == 64) && (mid.SsgiRayCount == 2)
                && (mid.BloomMaxLevels == 5));

            RenderQualitySettings low = new RenderQualitySettings
            {
                AmbientOcclusion = QualityTier.Low,
                Reflections = QualityTier.Low,
                GlobalIllumination = QualityTier.Low,
                Bloom = QualityTier.Low,
            };
            ViewPostConfig lo = ScenePost.Resolve(scene);
            QualityApply.Apply(ref lo, low, true);
            Assert.True((lo.SsaoSamples == 8) && (lo.GtaoSlices == 2) && (lo.GtaoSteps == 4));
            Assert.True((lo.SsrMaxSteps == 32) && (lo.SsgiRayCount == 1)
                && (lo.BloomMaxLevels == 4));

            // Low still runs it.
            Assert.Equal((uint)AoMode.GTAO, lo.AoMode);
            Assert.True(lo.SsrEnabled);
        }

        // The shadows tier sizes the shared shadow textures: High the sizes before the levels,
        // Off Low's.
        Assert.Equal((1024u, 512u), QualityApply.ShadowResolutionFor(QualityTier.High));
        Assert.Equal((768u, 512u), QualityApply.ShadowResolutionFor(QualityTier.Medium));
        Assert.Equal((512u, 256u), QualityApply.ShadowResolutionFor(QualityTier.Low));
        Assert.Equal((512u, 256u), QualityApply.ShadowResolutionFor(QualityTier.Off));

        // The environment tier sizes every scene's prefiltered sky lighting and every reflection
        // probe: High the sizes before the levels.
        Assert.Equal(256u, QualityApply.EnvironmentResolutionFor(ResolutionTier.High));
        Assert.Equal(256u, QualityApply.EnvironmentResolutionFor(ResolutionTier.Medium));
        Assert.Equal(128u, QualityApply.EnvironmentResolutionFor(ResolutionTier.Low));
        Assert.Equal(128u, QualityApply.ProbeResolutionFor(ResolutionTier.High));
        Assert.Equal(64u, QualityApply.ProbeResolutionFor(ResolutionTier.Low));

        // Without `antialiasing` (a debug panel set its own), the view's AA stays as it was.
        {
            ViewPostConfig config = ScenePost.Resolve(scene);
            config.FxaaEnabled = true;
            QualityApply.Apply(ref config, phone, false);
            Assert.True(config.FxaaEnabled);
            Assert.False(config.TaaEnabled);

            // The count is the level's either way.
            Assert.Equal(1, config.MsaaSamples);
        }
    }

    [Fact]
    public void ALevelsShadowsOffDrawsNoneAndItsCapShortensTheReach()
    {
        using ExtractedScene extracted = new ExtractedScene();
        GpuLight sun = new GpuLight
        {
            // The cascades.
            ShadowIndex = 0.0f,
        };
        extracted.AddLight(sun);
        GpuLight lamp = new GpuLight
        {
            // An atlas tile.
            ShadowIndex = 2.0f,
        };
        extracted.AddLight(lamp);
        extracted.AddLocalShadowCaster(new LocalShadowCaster());
        DirectionalShadow shadow = new DirectionalShadow
        {
            Valid = true,
        };
        extracted.SetDirectionalShadow(shadow);
        extracted.SetShadowSettings(new SceneShadowSettings(300.0f, 0.5f, 40.0f));

        // High, with no cap: the scene's shadows as extracted.
        QualityApply.Apply(extracted, new RenderQualitySettings());
        Assert.True(extracted.DirectionalShadowData.Valid);
        Assert.Equal(1, extracted.LocalShadowCasters.Length);
        Assert.True(IsNear(extracted.ShadowSettings.Distance, 300.0f));

        // A cap shorter than the scene's reach takes its place; one longer leaves it.
        RenderQualitySettings capped = new RenderQualitySettings
        {
            ShadowDistanceMax = 60.0f,
        };
        QualityApply.Apply(extracted, capped);
        Assert.True(IsNear(extracted.ShadowSettings.Distance, 60.0f));
        Assert.True(IsNear(extracted.ShadowSettings.CascadeSplit, 0.5f));
        capped.ShadowDistanceMax = 500.0f;
        QualityApply.Apply(extracted, capped);
        Assert.True(IsNear(extracted.ShadowSettings.Distance, 60.0f));

        // Off: no sun cascades, no local tiles, and no light reads a shadow.
        RenderQualitySettings off = new RenderQualitySettings
        {
            Shadows = QualityTier.Off,
        };
        QualityApply.Apply(extracted, off);
        Assert.False(extracted.DirectionalShadowData.Valid);
        Assert.True(extracted.LocalShadowCasters.IsEmpty);
        Assert.Equal(2, extracted.Lights.Length);
        foreach (GpuLight light in extracted.Lights)
        {
            Assert.True(IsNear(light.ShadowIndex, -1.0f));
        }
    }

    /// A game's level keeps the scene's own post settings (its profile's auto exposure, AO, SSR)
    /// in effect; the level sets the MSAA count and the AA. A Game tab plays at its game's level
    /// while the editor's own views keep the global one.
    [Fact]
    public void AViewDrawsAtItsViewportsLevelElseTheGlobalOneOverTheScenesPost()
    {
        string dataRoot = DataRoot.FindDataRoot();
        if (dataRoot.Length == 0)
        {
            return;
        }

        NativeFileSystem mount = new NativeFileSystem(dataRoot);
        IBackend backend = NullRhi.CreateBackend();
        IDevice device = backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;

        using RenderSubsystem subsystem = new RenderSubsystem(device, 2, mount);

        using Scene scene = new Scene("quality");
        PostProcessSystem post = scene.AddSystem<PostProcessSystem>();
        post.Post.AutoExposure = true;
        post.Post.AoMode = AoMode.SSAO;
        post.Post.SsrEnabled = true;

        // Until a host sets one, the engine's own highest.
        Assert.Equal(4u, subsystem.Quality.MsaaSamples);
        RenderQualitySettings game = new RenderQualitySettings
        {
            MsaaSamples = 2,
            Antialiasing = AaMode.TAA,
        };
        subsystem.SetQuality(game);

        // A copy was taken.
        game.MsaaSamples = 1;
        ViewPostConfig level = subsystem.ViewPost(scene);
        Assert.Equal(2, level.MsaaSamples);
        Assert.True(level.TaaEnabled);
        Assert.True(level.AutoExposure);
        Assert.Equal((uint)AoMode.SSAO, level.AoMode);
        Assert.True(level.SsrEnabled);

        // A viewport's own level, for its views alone, until cleared.
        object gameTab = new object();
        RenderQualitySettings phone = new RenderQualitySettings
        {
            MsaaSamples = 1,
            Antialiasing = AaMode.FXAA,
            AmbientOcclusion = QualityTier.Off,
        };
        subsystem.SetViewportQuality(gameTab, phone);
        phone.MsaaSamples = 2;

        // Again: its own, replaced.
        subsystem.SetViewportQuality(gameTab, phone);
        ViewPostConfig tab = subsystem.ViewPost(scene, gameTab);
        Assert.Equal(2, tab.MsaaSamples);
        Assert.True(tab.FxaaEnabled);
        Assert.Equal(0u, tab.AoMode);
        Assert.Equal(AaMode.FXAA, subsystem.QualityFor(gameTab).Antialiasing);

        // Other views keep the global level.
        Assert.Equal((uint)AoMode.SSAO, subsystem.ViewPost(scene).AoMode);
        subsystem.ClearViewportQuality(gameTab);
        Assert.Equal((uint)AoMode.SSAO, subsystem.ViewPost(scene, gameTab).AoMode);
        Assert.Same(subsystem.Quality, subsystem.QualityFor(gameTab));

        // A sample's debug panel still overrides the scene's look and its AA, under the level's
        // MSAA.
        subsystem.Exposure = 2.0f;
        ViewPostConfig overridden = subsystem.ViewPost(scene);
        Assert.True(IsNear(overridden.Exposure, 2.0f));
        Assert.False(overridden.AutoExposure);
        Assert.Equal(2, overridden.MsaaSamples);

        // The panel's own TAA setting (off).
        Assert.False(overridden.TaaEnabled);

        device.Destroy();
        backend.Destroy();
    }

    private static bool IsNear(float a, float b) => Abs(a - b) < 1e-4f;
}
