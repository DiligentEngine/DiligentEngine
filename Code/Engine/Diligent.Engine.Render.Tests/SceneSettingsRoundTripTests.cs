using Diligent.Core.Serialization;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;
using static Diligent.Engine.Render.Tests.Near;

namespace Diligent.Engine.Render.Tests;

/// The authored look and the authored environment ride the SCENE: what an artist sets in the
/// editor is what the runtime reads back.
public sealed class SceneSettingsRoundTripTests
{
    /// The defaults MUST match what the renderer used before the settings existed, so
    /// authoring nothing changes nothing visually.
    [Fact]
    public void ThePostProcessDefaultsMatchTheRenderersOwn()
    {
        PostProcessSystem system = new PostProcessSystem();
        PostProcessSettings defaults = system.Post;

        // Two to the nought is the old fixed multiplier.
        Assert.Equal(0.0f, defaults.ExposureEV);
        Assert.Equal(TonemapOperator.AgX, defaults.TonemapOperator);
        Assert.True(defaults.BloomEnabled);
        Assert.True(IsNear(defaults.BloomIntensity, 0.05f));
        Assert.True(IsNear(defaults.BloomThreshold, 1.0f));
        Assert.True(IsNear(defaults.BloomKnee, 0.6f));
        Assert.Equal(AoMode.Off, defaults.AoMode);
        Assert.True(IsNear(defaults.AoStrength, 0.6f));
        Assert.False(defaults.SsrEnabled);
        Assert.True(IsNear(defaults.TaaBlendFactor, 0.97f));
        Assert.True(IsNear(defaults.TaaVarianceGamma, 1.25f));
    }

    /// Edit a field of each kind, a float, a boolean and both enums, write the whole
    /// scene and read it back: the authored look survives.
    [Fact]
    public void TheAuthoredLookSurvivesASceneRoundTrip()
    {
        using Scene source = new Scene("look");
        PostProcessSystem post = source.AddSystem<PostProcessSystem>();
        post.Post.ExposureEV = 1.5f;
        post.Post.TonemapOperator = TonemapOperator.Clamp;
        post.Post.BloomIntensity = 0.2f;
        post.Post.AoMode = AoMode.GTAO;
        post.Post.SsrEnabled = true;
        post.Post.SsgiEnabled = true;
        post.Post.SsgiIntensity = 1.5f;
        post.Post.TaaBlendFactor = 0.9f;
        _ = source.CreateEntity("e");

        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, source);
            Assert.True(writer.IsOk);
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);

        using Scene loaded = new Scene();
        PostProcessSystem reloaded = loaded.AddSystem<PostProcessSystem>();
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            SceneSerializer.SerializeScene(reader, loaded);
            Assert.True(reader.IsOk);
        }

        PostProcessSettings settings = reloaded.Post;
        Assert.True(IsNear(settings.ExposureEV, 1.5f));
        Assert.Equal(TonemapOperator.Clamp, settings.TonemapOperator);
        Assert.True(IsNear(settings.BloomIntensity, 0.2f));
        Assert.Equal(AoMode.GTAO, settings.AoMode);
        Assert.True(settings.SsrEnabled);
        Assert.True(settings.SsgiEnabled);
        Assert.True(IsNear(settings.SsgiIntensity, 1.5f));
        Assert.True(IsNear(settings.TaaBlendFactor, 0.9f));
    }

    /// The image based lighting dimmers default to full physical strength and ride the scene
    /// the same way the look does.
    [Fact]
    public void TheIblDimmersSurviveASceneRoundTrip()
    {
        EnvironmentSettings defaults = new EnvironmentSettings();
        Assert.True(IsNear(defaults.IblDiffuseIntensity, 1.0f));
        Assert.True(IsNear(defaults.IblSpecularIntensity, 1.0f));

        using Scene source = new Scene("env");
        EnvironmentSystem environment = source.AddSystem<EnvironmentSystem>();
        environment.Environment.IblDiffuseIntensity = 0.35f;
        environment.Environment.IblSpecularIntensity = 0.8f;
        _ = source.CreateEntity("e");

        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, source);
            Assert.True(writer.IsOk);
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);

        using Scene loaded = new Scene();
        EnvironmentSystem reloaded = loaded.AddSystem<EnvironmentSystem>();
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            SceneSerializer.SerializeScene(reader, loaded);
            Assert.True(reader.IsOk);
        }

        Assert.True(IsNear(reloaded.Environment.IblDiffuseIntensity, 0.35f));
        Assert.True(IsNear(reloaded.Environment.IblSpecularIntensity, 0.8f));
    }

    /// The sun's shadow reach rides the scene (environment version 2 on), and a version 1 block,
    /// as the stored scenes hold it, reads the reach's defaults and its own fields.
    [Fact]
    public void TheShadowReachRoundTripsAndAVersionOneBlockReadsItsDefaults()
    {
        EnvironmentSystem written = new EnvironmentSystem();
        written.Environment.ShadowDistance = 70.0f;
        written.Environment.ShadowCascadeSplit = 0.8f;
        written.Environment.ShadowFadeDistance = 12.0f;
        written.Environment.IblSpecularIntensity = 0.6f;
        ulong typeId = TypeId.Of("environment");

        Core.IO.MemoryStream current = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(current, SerializeMode.Write);
            VersionedPayload.Begin(writer, typeId, written.SettingsDataVersion);
            written.SerializeSettings(writer);
            VersionedPayload.End(writer);
            Assert.True(writer.IsOk);
        }

        _ = current.Seek(0, System.IO.SeekOrigin.Begin);
        EnvironmentSystem read = new EnvironmentSystem();
        {
            BinarySerializer reader = new BinarySerializer(current, SerializeMode.Read);
            VersionedPayload.Begin(reader, typeId, read.SettingsDataVersion,
                read.SettingsMinReadDataVersion);
            read.SerializeSettings(reader);
            VersionedPayload.End(reader);
            Assert.True(reader.IsOk);
        }

        Assert.True(IsNear(read.Environment.ShadowDistance, 70.0f));
        Assert.True(IsNear(read.Environment.ShadowCascadeSplit, 0.8f));
        Assert.True(IsNear(read.Environment.ShadowFadeDistance, 12.0f));

        // A version 1 block, as the stored scenes held it: the chain stamped 1 and the value
        // fields without the reach.
        Core.IO.MemoryStream versionOne = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(versionOne, SerializeMode.Write);
            VersionedPayload.Begin(writer, typeId, 1);
            RenderSettingsValues.SerializeEnvironment(writer, written.Environment, false);
            VersionedPayload.End(writer);
            Assert.True(writer.IsOk);
        }

        _ = versionOne.Seek(0, System.IO.SeekOrigin.Begin);
        EnvironmentSystem legacy = new EnvironmentSystem();

        // Overwritten only if the reader reads the field.
        legacy.Environment.ShadowDistance = 1.0f;
        {
            BinarySerializer reader = new BinarySerializer(versionOne, SerializeMode.Read);
            VersionedPayload.Begin(reader, typeId, legacy.SettingsDataVersion,
                legacy.SettingsMinReadDataVersion);
            legacy.SerializeSettings(reader);
            VersionedPayload.End(reader);
            Assert.True(reader.IsOk);
        }

        // Not read: version 1 has none. The version 1 fields read.
        Assert.True(IsNear(legacy.Environment.ShadowDistance, 1.0f));
        Assert.True(IsNear(legacy.Environment.IblSpecularIntensity, 0.6f));
    }
}
