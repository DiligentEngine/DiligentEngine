using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Engine.Render;
using Diligent.Pipeline.Core;
using Diligent.Resource;
using Diligent.VFS;
using Diligent.Xml;
using Diligent.Xml.Serialization;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.Math;

namespace Diligent.Render.Pipeline.Tests;

/// The render profile assets: a profile asset round trips its values through its source envelope,
/// cooks to its record by a copy, loads through the runtime factory, and declares its texture
/// reference so the cook knows the profile needs it. A Render Quality (a quality level) does the
/// same, with nothing to reference.
public sealed class RenderProfileAssetTests
{
    [Fact]
    public void AnEnvironmentProfileCooksAndLoadsWithItsValues()
    {
        using Fixture fixture = new Fixture("scratch_render_pipeline_db");
        ContentDatabase database = fixture.Database;
        Guid skyId = Guid.NewGuid();

        // The source asset round trips its values, through the block's own serializer.
        EnvironmentProfileAsset asset = new EnvironmentProfileAsset();
        asset.Values.AmbientIntensity = 0.08f;
        asset.Values.SkyMode = SkyMode.Analytic;
        asset.Values.ShadowDistance = 60.0f;
        asset.Values.SkyTexture.Id = skyId;
        Instance source = database.RootGroup.CreateInstance("dusk",
            "Diligent.Render.Pipeline.EnvironmentProfileAsset")!;
        Assert.True(source.WriteObject(asset).IsOk);
        EnvironmentProfileAsset? back = source.ReadObject() as EnvironmentProfileAsset;
        Assert.NotNull(back);
        Assert.True(IsNear(back.Values.ShadowDistance, 60.0f));
        Assert.Equal(skyId, back.Values.SkyTexture.Id);

        // The cook copies the values; the sky texture is a reference the product needs.
        EnvironmentProfileAssetBuilder builder = new EnvironmentProfileAssetBuilder();
        AssetDependencies dependencies = new AssetDependencies();
        AssetBuildContext context = new AssetBuildContext();
        builder.ScanDependencies(asset, context, dependencies);
        Assert.Single(dependencies.References);
        Assert.Equal(skyId, dependencies.References[0]);

        // No texture product in this database.
        asset.Values.SkyTexture.Id = Guid.Empty;
        Instance cooked = database.RootGroup.CreateInstance("dusk.cooked",
            "Diligent.Engine.Render.EnvironmentProfileSource")!;
        context.Output = cooked;
        Assert.True(builder.Build(asset, context).IsOk);

        using ResourceManager manager = new ResourceManager(database);
        manager.AddFactory(new EnvironmentProfileFactory());
        EnvironmentProfile? profile = manager.Bind<EnvironmentProfile>(cooked.Id).Get;
        Assert.NotNull(profile);
        Assert.True(IsNear(profile.Values.AmbientIntensity, 0.08f));
        Assert.Equal(SkyMode.Analytic, profile.Values.SkyMode);
        Assert.True(IsNear(profile.Values.ShadowDistance, 60.0f));
    }

    [Fact]
    public void APostProcessProfileCooksAndLoadsWithItsValues()
    {
        using Fixture fixture = new Fixture("scratch_render_pipeline_post_db");
        ContentDatabase database = fixture.Database;
        PostProcessProfileAsset asset = new PostProcessProfileAsset();
        asset.Values.ExposureEV = 1.0f;
        asset.Values.FxaaSubpixel = 0.5f;
        asset.Values.AoMode = AoMode.GTAO;
        Instance cooked = database.RootGroup.CreateInstance("look",
            "Diligent.Engine.Render.PostProcessProfileSource")!;
        PostProcessProfileAssetBuilder builder = new PostProcessProfileAssetBuilder();
        AssetBuildContext context = new AssetBuildContext
        {
            Output = cooked,
        };
        Assert.True(builder.Build(asset, context).IsOk);

        using ResourceManager manager = new ResourceManager(database);
        manager.AddFactory(new PostProcessProfileFactory());
        PostProcessProfile? profile = manager.Bind<PostProcessProfile>(cooked.Id).Get;
        Assert.NotNull(profile);
        Assert.True(IsNear(profile.Values.ExposureEV, 1.0f));
        Assert.True(IsNear(profile.Values.FxaaSubpixel, 0.5f));
        Assert.Equal(AoMode.GTAO, profile.Values.AoMode);
    }

    /// A profile saved before the antialiasing mode was the quality level's carries it: read and
    /// dropped, with the fields after it where they belong. One saved since has none.
    [Fact]
    public void AnOlderPostProcessProfileReadsPastItsAntialiasingMode()
    {
        PostProcessProfileAsset asset = new PostProcessProfileAsset();
        asset.Values.TaaBlendFactor = 0.8f;
        asset.Values.SsgiIntensity = 2.0f;
        string text;
        {
            XmlSerializer writer = new XmlSerializer();
            ((ISerializable)asset).Serialize(writer);
            text = writer.GetOutput();
        }

        Assert.DoesNotContain("aaMode", text, StringComparison.Ordinal);

        // Saved before: the mode's key ahead of TAA's look, as every profile written until now.
        int next = text.IndexOf("<f32 name=\"taaBlendFactor\">", StringComparison.Ordinal);
        Assert.True(next >= 0, text);
        string older = text.Insert(next, "<u32 name=\"aaMode\">2</u32>");
        XmlDocument document = new XmlDocument();
        Assert.True(document.Parse(older).IsOk(), older);
        XmlSerializer reader = new XmlSerializer(document);
        PostProcessProfileAsset back = new PostProcessProfileAsset();
        ((ISerializable)back).Serialize(reader);
        Assert.True(reader.IsOk);
        Assert.True(IsNear(back.Values.TaaBlendFactor, 0.8f));
        Assert.True(IsNear(back.Values.SsgiIntensity, 2.0f));
    }

    [Fact]
    public void ARenderQualityRoundTripsCooksAndLoadsWithItsValues()
    {
        using Fixture fixture = new Fixture("scratch_render_pipeline_quality_db");
        ContentDatabase database = fixture.Database;

        // A phone's level: every field away from the engine's defaults, so each one is seen to
        // travel.
        RenderQualityAsset asset = new RenderQualityAsset();
        asset.Values.Label = "Low";
        asset.Values.MsaaSamples = 1;
        asset.Values.Antialiasing = AaMode.FXAA;
        asset.Values.Shadows = QualityTier.Low;
        asset.Values.ShadowDistanceMax = 60.0f;
        asset.Values.AmbientOcclusion = QualityTier.Off;
        asset.Values.Reflections = QualityTier.Off;
        asset.Values.GlobalIllumination = QualityTier.Off;
        asset.Values.Bloom = QualityTier.Medium;
        asset.Values.EnvironmentResolution = ResolutionTier.Low;

        Instance source = database.RootGroup.CreateInstance("low",
            "Diligent.Render.Pipeline.RenderQualityAsset")!;
        Assert.True(source.WriteObject(asset).IsOk);
        RenderQualityAsset? back = source.ReadObject() as RenderQualityAsset;
        Assert.NotNull(back);
        Assert.Equal("Low", back.Values.Label);
        Assert.Equal(1u, back.Values.MsaaSamples);
        Assert.Equal(AaMode.FXAA, back.Values.Antialiasing);
        Assert.Equal(QualityTier.Low, back.Values.Shadows);
        Assert.True(IsNear(back.Values.ShadowDistanceMax, 60.0f));
        Assert.Equal(QualityTier.Off, back.Values.AmbientOcclusion);
        Assert.Equal(QualityTier.Off, back.Values.Reflections);
        Assert.Equal(QualityTier.Off, back.Values.GlobalIllumination);
        Assert.Equal(QualityTier.Medium, back.Values.Bloom);
        Assert.Equal(ResolutionTier.Low, back.Values.EnvironmentResolution);

        // It references nothing, and cooks to its record by a copy that the factory loads.
        RenderQualityAssetBuilder builder = new RenderQualityAssetBuilder();
        AssetDependencies dependencies = new AssetDependencies();
        AssetBuildContext context = new AssetBuildContext();
        ((IAssetBuilder)builder).ScanDependencies(asset, context, dependencies);
        Assert.Empty(dependencies.References);
        Instance cooked = database.RootGroup.CreateInstance("low.cooked",
            "Diligent.Engine.Render.RenderQualitySource")!;
        context.Output = cooked;
        Assert.True(builder.Build(asset, context).IsOk);

        using ResourceManager manager = new ResourceManager(database);
        manager.AddFactory(new RenderQualityFactory());
        RenderQualityLevel? quality = manager.Bind<RenderQualityLevel>(cooked.Id).Get;
        Assert.NotNull(quality);
        Assert.Equal("Low", quality.Values.Label);
        Assert.Equal(1u, quality.Values.MsaaSamples);
        Assert.Equal(AaMode.FXAA, quality.Values.Antialiasing);
        Assert.Equal(QualityTier.Low, quality.Values.Shadows);
        Assert.True(IsNear(quality.Values.ShadowDistanceMax, 60.0f));
        Assert.Equal(QualityTier.Off, quality.Values.AmbientOcclusion);
        Assert.Equal(QualityTier.Off, quality.Values.Reflections);
        Assert.Equal(QualityTier.Off, quality.Values.GlobalIllumination);
        Assert.Equal(QualityTier.Medium, quality.Values.Bloom);
        Assert.Equal(ResolutionTier.Low, quality.Values.EnvironmentResolution);
    }

    /// The defaults are what a level made from File > New starts at: every effect at High, 4x MSAA.
    [Fact]
    public void ANewRenderQualityIsTheEnginesHighestLevel()
    {
        RenderQualitySettings values = new RenderQualitySettings();
        Assert.Equal("High", values.Label);
        Assert.Equal(4u, values.MsaaSamples);
        Assert.Equal(AaMode.Off, values.Antialiasing);
        Assert.Equal(QualityTier.High, values.Shadows);
        Assert.True(IsNear(values.ShadowDistanceMax, 0.0f));
        Assert.Equal(QualityTier.High, values.AmbientOcclusion);
        Assert.Equal(QualityTier.High, values.Reflections);
        Assert.Equal(QualityTier.High, values.GlobalIllumination);
        Assert.Equal(QualityTier.High, values.Bloom);
        Assert.Equal(ResolutionTier.High, values.EnvironmentResolution);
    }

    private static bool IsNear(float a, float b) => Abs(a - b) < 1e-5f;

    /// A scratch mount and a database holding both the authored and the cooked types.
    private sealed class Fixture : IDisposable
    {
        private readonly string m_root;

        public Fixture(string root)
        {
            m_root = root;
            _ = RemoveDirectoryRecursive(m_root);
            _ = CreateDirectory(m_root);
            RenderPipeline.RegisterAll(Serializables);
            RenderProfileResources.RegisterAll(Serializables);
            Mount = new NativeFileSystem(m_root);
            Serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
            Database = new ContentDatabase(Mount, Serializers, "asset", Serializables);
        }

        public NativeFileSystem Mount { get; }

        public SerializerFactory Serializers { get; }

        public SerializableRegistry Serializables { get; } = new SerializableRegistry();

        public ContentDatabase Database { get; }

        public void Dispose() => _ = RemoveDirectoryRecursive(m_root);
    }
}
