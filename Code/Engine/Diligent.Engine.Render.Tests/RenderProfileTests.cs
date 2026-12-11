using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Render;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.Math;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Render.Tests;

/// Render profiles: a scene's environment and post settings take their values from the scene
/// or from a shared profile, chosen by the block's source. The values in effect drive
/// extraction and post resolution; a missing profile falls back to the scene's own; the blocks
/// round trip and read their earlier versions as source Scene; a cooked profile loads through
/// its factory.
public sealed class RenderProfileTests
{
    [Fact]
    public void TheSourceChoosesTheValuesInEffectForExtractionAndPost()
    {
        using Scene scene = new Scene("profiles");
        EnvironmentSystem env = scene.AddSystem<EnvironmentSystem>();
        PostProcessSystem post = scene.AddSystem<PostProcessSystem>();
        env.Environment.AmbientIntensity = 0.25f;
        post.Post.ExposureEV = 0.5f;

        EnvironmentProfile envProfile = new EnvironmentProfile();
        envProfile.Values.AmbientIntensity = 0.9f;
        envProfile.Values.ShadowDistance = 60.0f;
        PostProcessProfile postProfile = new PostProcessProfile();
        postProfile.Values.ExposureEV = 1.5f;

        // The picker binds by identity.
        env.Environment.Profile.SetDirect(envProfile);
        post.Post.Profile.SetDirect(postProfile);

        // Scene source: the profile is referenced but not used.
        Assert.True(IsNear(env.Effective.AmbientIntensity, 0.25f));
        Assert.True(IsNear(post.Effective.ExposureEV, 0.5f));

        // Profile source: the profile's values are in effect everywhere.
        env.Environment.Source = SettingsSource.Profile;
        post.Post.Source = SettingsSource.Profile;
        Assert.Same(envProfile.Values, env.Effective);
        Assert.True(IsNear(post.Effective.ExposureEV, 1.5f));
        using ExtractedScene snapshot = new ExtractedScene();
        RenderExtract.ExtractEnvironmentInto(scene, snapshot);
        Assert.True(IsNear(snapshot.ShadowSettings.Distance, 60.0f));
        Assert.True(IsNear(ScenePost.Resolve(post.Effective).Exposure, Pow(2.0f, 1.5f)));

        // A profile that is not there: the scene's own values stand in.
        env.Environment.Profile.ClearBinding();
        Assert.True(IsNear(env.Effective.AmbientIntensity, 0.25f));
    }

    [Fact]
    public void TheBlocksRoundTripTheirSourceAndOlderBlocksReadSourceScene()
    {
        ulong envId = TypeId.Of("environment");
        ulong postId = TypeId.Of("postprocess");
        Guid profileId = Guid.NewGuid();

        // The current version: the source and the profile's identity survive.
        EnvironmentSystem written = new EnvironmentSystem();
        written.Environment.Source = SettingsSource.Profile;
        written.Environment.Profile.SetId(profileId);
        Core.IO.MemoryStream current = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(current, SerializeMode.Write);
            VersionedPayload.Begin(writer, envId, written.SettingsDataVersion);
            written.SerializeSettings(writer);
            VersionedPayload.End(writer);
            Assert.True(writer.IsOk);
        }

        _ = current.Seek(0, System.IO.SeekOrigin.Begin);
        EnvironmentSystem read = new EnvironmentSystem();
        {
            BinarySerializer reader = new BinarySerializer(current, SerializeMode.Read);
            VersionedPayload.Begin(reader, envId, read.SettingsDataVersion,
                read.SettingsMinReadDataVersion);
            read.SerializeSettings(reader);
            VersionedPayload.End(reader);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(SettingsSource.Profile, read.Environment.Source);
        Assert.Equal(profileId, read.Environment.Profile.Id);

        // A version 2 environment (no source) reads as the scene's own values.
        EnvironmentSettings older = new EnvironmentSettings
        {
            AmbientIntensity = 0.4f,
        };
        Core.IO.MemoryStream versionTwo = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(versionTwo, SerializeMode.Write);
            VersionedPayload.Begin(writer, envId, 2);
            RenderSettingsValues.SerializeEnvironment(writer, older, true);
            VersionedPayload.End(writer);
            Assert.True(writer.IsOk);
        }

        _ = versionTwo.Seek(0, System.IO.SeekOrigin.Begin);
        EnvironmentSystem fromTwo = new EnvironmentSystem();
        {
            BinarySerializer reader = new BinarySerializer(versionTwo, SerializeMode.Read);
            VersionedPayload.Begin(reader, envId, fromTwo.SettingsDataVersion,
                fromTwo.SettingsMinReadDataVersion);
            fromTwo.SerializeSettings(reader);
            VersionedPayload.End(reader);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(SettingsSource.Scene, fromTwo.Environment.Source);
        Assert.True(IsNear(fromTwo.Environment.AmbientIntensity, 0.4f));

        // And a version 1 post block, which also carries the antialiasing mode the quality
        // levels now hold: read and dropped, with the fields after it where they belong.
        Assert.Equal(3u, new PostProcessSystem().SettingsDataVersion);
        PostProcessSettings olderPost = new PostProcessSettings
        {
            ExposureEV = -1.0f,
            TaaBlendFactor = 0.8f,
            SsgiIntensity = 2.0f,
        };
        Core.IO.MemoryStream postOne = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(postOne, SerializeMode.Write);
            VersionedPayload.Begin(writer, postId, 1);
            RenderSettingsValues.SerializePost(writer, olderPost, true);
            VersionedPayload.End(writer);
            Assert.True(writer.IsOk);
        }

        _ = postOne.Seek(0, System.IO.SeekOrigin.Begin);
        PostProcessSystem fromOne = new PostProcessSystem();
        {
            BinarySerializer reader = new BinarySerializer(postOne, SerializeMode.Read);
            VersionedPayload.Begin(reader, postId, fromOne.SettingsDataVersion,
                fromOne.SettingsMinReadDataVersion);
            fromOne.SerializeSettings(reader);
            VersionedPayload.End(reader);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(SettingsSource.Scene, fromOne.Post.Source);
        Assert.True(IsNear(fromOne.Post.ExposureEV, -1.0f));
        Assert.True(IsNear(fromOne.Post.TaaBlendFactor, 0.8f));
        Assert.True(IsNear(fromOne.Post.SsgiIntensity, 2.0f));

        // A version 2 block carries it too, before its source and profile.
        Core.IO.MemoryStream postTwo = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(postTwo, SerializeMode.Write);
            VersionedPayload.Begin(writer, postId, 2);
            RenderSettingsValues.SerializePost(writer, olderPost, true);
            SettingsSource source = SettingsSource.Profile;
            RenderSettingsValues.SerializeEnum(writer, "source", ref source);
            Guid profile = profileId;
            SerializeValue(writer, "profile", ref profile);
            VersionedPayload.End(writer);
            Assert.True(writer.IsOk);
        }

        _ = postTwo.Seek(0, System.IO.SeekOrigin.Begin);
        PostProcessSystem fromTwoPost = new PostProcessSystem();
        {
            BinarySerializer reader = new BinarySerializer(postTwo, SerializeMode.Read);
            VersionedPayload.Begin(reader, postId, fromTwoPost.SettingsDataVersion,
                fromTwoPost.SettingsMinReadDataVersion);
            fromTwoPost.SerializeSettings(reader);
            VersionedPayload.End(reader);
            Assert.True(reader.IsOk);
        }

        Assert.True(IsNear(fromTwoPost.Post.SsgiIntensity, 2.0f));
        Assert.Equal(SettingsSource.Profile, fromTwoPost.Post.Source);
        Assert.Equal(profileId, fromTwoPost.Post.Profile.Id);
    }

    [Fact]
    public void ACookedProfileLoadsThroughItsFactory()
    {
        string root = "scratch_render_profiles_db";
        _ = RemoveDirectoryRecursive(root);
        _ = CreateDirectory(root);
        try
        {
            SerializableRegistry serializables = new SerializableRegistry();
            RenderProfileResources.RegisterAll(serializables);
            NativeFileSystem mount = new NativeFileSystem(root);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase database =
                new ContentDatabase(mount, serializers, "asset", serializables);
            EnvironmentProfileFactory envFactory = new EnvironmentProfileFactory();
            PostProcessProfileFactory postFactory = new PostProcessProfileFactory();
            using ResourceManager manager = new ResourceManager(database, null);
            manager.AddFactory(envFactory);
            manager.AddFactory(postFactory);

            EnvironmentProfileSource envSource = new EnvironmentProfileSource();
            envSource.Values.SkyMode = SkyMode.Analytic;
            envSource.Values.Turbidity = 7.0f;
            envSource.Values.ShadowFadeDistance = 12.0f;
            Instance envInstance = database.RootGroup.CreateInstance("dusk",
                "Diligent.Engine.Render.EnvironmentProfileSource")!;
            Assert.True(envInstance.WriteObject(envSource).IsOk);
            PostProcessProfileSource postSource = new PostProcessProfileSource();
            postSource.Values.FxaaSubpixel = 0.5f;
            postSource.Values.BloomIntensity = 0.2f;
            Instance postInstance = database.RootGroup.CreateInstance("punchy",
                "Diligent.Engine.Render.PostProcessProfileSource")!;
            Assert.True(postInstance.WriteObject(postSource).IsOk);

            EnvironmentProfile? envProfile =
                manager.Bind<EnvironmentProfile>(envInstance.Id).Get;
            PostProcessProfile? postProfile =
                manager.Bind<PostProcessProfile>(postInstance.Id).Get;
            Assert.NotNull(envProfile);
            Assert.NotNull(postProfile);
            Assert.Equal(SkyMode.Analytic, envProfile.Values.SkyMode);
            Assert.True(IsNear(envProfile.Values.Turbidity, 7.0f));
            Assert.True(IsNear(envProfile.Values.ShadowFadeDistance, 12.0f));
            Assert.True(IsNear(postProfile.Values.FxaaSubpixel, 0.5f));
            Assert.True(IsNear(postProfile.Values.BloomIntensity, 0.2f));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    private static bool IsNear(float a, float b) => Abs(a - b) < 1e-5f;
}
