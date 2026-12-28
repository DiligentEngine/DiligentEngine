using System;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Materials;
using Diligent.Pipeline.Core;
using Diligent.Resource;
using Diligent.RHI;
using Diligent.Textures.Resource;
using Diligent.VFS;
using Diligent.Xml.Serialization;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Particles.Tests;

/// An AUTHORED effect through the cook and back.
///
/// Authored rather than imported: there is no source file, so what the builder does is clone a
/// graph of polymorphic modules and resolve its soft references, and both halves have to
/// survive for the effect to simulate on the other side.
public class ParticleEffectCookTests
{
    private const string EffectType = "Particles.ParticleEffectResource";
    private const string TextureType = "Diligent.Textures.Resource.TextureResource";

    [Fact]
    public void AnAuthoredEffectCooksLoadsBackAndSimulates()
    {
        const string Root = "scratch_particles_pipeline_cook";
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        try
        {
            Register();

            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);

            Guid id;
            {
                ContentDatabase database = new ContentDatabase(mount, serializers, "rasset");
                Instance? instance = database.RootGroup!.CreateInstance("smoke", EffectType);
                Assert.NotNull(instance);
                id = instance.Id;

                ParticleEffectAsset asset = new ParticleEffectAsset();
                ParticleSystem system = asset.Effect.AddSystem(1000, 777);
                system.Name = "smoke";
                system.BlendMode = ParticleBlendMode.Alpha;
                system.Emitter.SpawnRate = 40.0f;
                system.AddInitializer<LifetimeInitializer>().Lifetime =
                    new RangeFloat(2.0f, 3.0f);
                system.AddInitializer<SizeInitializer>().Size =
                    RangeFloat2.Constant(new Float2(1.0f, 1.0f));
                system.AddBehavior<DragBehavior>().Drag = 0.3f;

                // An eased size, both axes.
                system.AddBehavior<SizeOverLifetimeBehavior>().Size =
                    ParticleCurveFloat.Ease(1, 3);

                ParticleEffectAssetBuilder builder = new ParticleEffectAssetBuilder();
                Assert.Equal(typeof(ParticleEffectAsset), builder.AssetType);

                AssetBuildContext context = new AssetBuildContext
                {
                    Output = instance,
                    Database = database,
                    Serializers = serializers,
                };

                Assert.True(builder.Build(asset, context).IsOk);
            }

            ContentDatabase reread = new ContentDatabase(mount, serializers, "rasset");
            ResourceManager manager = new ResourceManager(reread);
            ParticleEffectFactory factory = new ParticleEffectFactory();
            manager.AddFactory(factory);

            Proxy<ParticleEffectResource> bound = manager.Bind<ParticleEffectResource>(id);
            ParticleEffectResource? resource = bound.Get;
            Assert.NotNull(resource);
            Assert.Equal(1, resource.Effect.SystemCount);

            ParticleSystem? cooked = resource.Effect.GetSystem(0);
            Assert.NotNull(cooked);
            Assert.Equal(1000, cooked.MaxParticles);
            Assert.Equal(777UL, cooked.Seed);
            Assert.Equal(ParticleBlendMode.Alpha, cooked.BlendMode);
            Assert.Equal(40.0f, cooked.Emitter.SpawnRate, 0.001f);
            Assert.Equal(2, cooked.InitializerCount);
            Assert.Equal(2, cooked.BehaviorCount);

            // And it RUNS: a clone whose modules came back as the wrong types spawns nothing.
            ParticleEffectInstance instance2 = new ParticleEffectInstance(resource.Effect);
            instance2.Update(0.1f);
            Assert.True(cooked.AliveCount > 0);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    /// A system's texture is an edit time PATH, which the build resolves to the cooked
    /// texture's identity, and the factory then binds to a live proxy.
    [Fact]
    public void ATexturePathResolvesToAnIdentityAndBinds()
    {
        const string Root = "scratch_particles_pipeline_texture";
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        try
        {
            Register();

            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);

            Guid effectId;
            Guid textureId;
            {
                ContentDatabase database = new ContentDatabase(mount, serializers, "rasset");

                Instance? textureInstance =
                    database.RootGroup!.CreateInstance("smoketex", TextureType);
                Assert.NotNull(textureInstance);
                textureId = textureInstance.Id;

                TextureResource record = new TextureResource
                {
                    Width = 2,
                    Height = 2,
                    Format = TextureFormat.RGBA8Unorm,
                };

                Assert.True(textureInstance.WriteObject(record).IsOk);
                byte[] pixels = new byte[2 * 2 * 4];
                Assert.True(textureInstance.WriteData("data", pixels).IsOk);

                Instance? effectInstance =
                    database.RootGroup.CreateInstance("effect", EffectType);
                Assert.NotNull(effectInstance);
                effectId = effectInstance.Id;

                ParticleEffectAsset asset = new ParticleEffectAsset();
                ParticleSystem system = asset.Effect.AddSystem(500);
                system.RenderMode = ParticleRenderMode.Billboard;
                system.AddInitializer<LifetimeInitializer>().Lifetime = new RangeFloat(1.0f);
                asset.SetSystemTexturePath(0, "smoketex");

                AssetBuildContext context = new AssetBuildContext
                {
                    Output = effectInstance,
                    Database = database,
                    Serializers = serializers,
                };

                Assert.True(new ParticleEffectAssetBuilder().Build(asset, context).IsOk);
            }

            // Headless GPU: the null device gives the texture factory a device to build through.
            IBackend backend = Diligent.RHI.Null.NullRhi.CreateBackend();
            IDevice device = backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;
            ContentDatabase database2 = new ContentDatabase(mount, serializers, "rasset");
            ResourceManager manager = new ResourceManager(database2);
            ParticleEffectFactory effects = new ParticleEffectFactory();
            TextureFactory textures = new TextureFactory(device);
            manager.AddFactory(effects);
            manager.AddFactory(textures);

            Proxy<ParticleEffectResource> bound = manager.Bind<ParticleEffectResource>(effectId);
            ParticleEffectResource? resource = bound.Get;
            Assert.NotNull(resource);

            // The path became the texture's cooked identity during the build...
            Assert.Equal(textureId, resource.Effect.GetSystem(0)!.TextureRef.Id);

            // ...and the factory bound the system's reference, which follows the texture's
            // reloads.
            Texture? texture = resource.Effect.GetSystem(0)!.TextureRef.Get;
            Assert.NotNull(texture);
            Assert.True(texture.GpuTexture.IsValid);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    /// Its builder's version moved with the product's (each emitter its start delay), which is
    /// what cooks the old products again: the recipe folds the version in.
    [Fact]
    public void TheBuildersVersionMovedWithTheProducts()
    {
        Assert.Equal(15, new ParticleEffectAssetBuilder().Version);
        Assert.Equal(11u, ParticleEffectResource.DataVersion);
        Assert.Equal(10u, ParticleEffectAsset.DataVersion);
    }

    /// An emitter's start delay persists; a version 2 asset, written before it, reads with none,
    /// and nothing after it shifts.
    [Fact]
    public void AStartDelayPersistsAndAVersionTwoAssetHasNone()
    {
        Register();
        MemoryStream buffer = new MemoryStream();
        XmlSerializerContext writeContext = new XmlSerializerContext(buffer, SerializeMode.Write);
        ParticleEffectAsset asset = new ParticleEffectAsset();
        ParticleSystem ring = asset.Effect.AddSystem(16);
        ring.Emitter.StartDelay = 0.25f;
        ring.Trail.MaxPoints = 23;
        asset.Serialize(writeContext.Serializer);
        writeContext.Flush(buffer);
        string text = Encoding.UTF8.GetString(buffer.Bytes);

        ParticleEffectAsset read = ReadText(text);
        Assert.Equal(0.25f, read.Effect.GetSystem(0)!.Emitter.StartDelay);

        // The same asset as version 2 wrote it: no start delay and no offset (which came after),
        // the payload's version 2.
        string delayLine = "<f32 name=\"startDelay\">0.25</f32>";
        string version = $"<u32 name=\"version\">{ParticleEffectAsset.DataVersion}</u32>";
        Assert.Contains(delayLine, text, StringComparison.Ordinal);
        Assert.Contains(version, text, StringComparison.Ordinal);
        string older = AsVersion(text, 2).Replace(delayLine, string.Empty, StringComparison.Ordinal);

        ParticleEffectAsset readOlder = ReadText(older);
        Assert.Equal(0.0f, readOlder.Effect.GetSystem(0)!.Emitter.StartDelay);
        Assert.Equal(23, readOlder.Effect.GetSystem(0)!.Trail.MaxPoints);
    }

    /// A system's stretch scale persists; a version 1 asset, written before it, reads with the
    /// 0.1 its stretched billboards drew with, and nothing after it shifts.
    [Fact]
    public void AStretchScalePersistsAndAVersionOneAssetKeepsTheOldOne()
    {
        Register();
        MemoryStream buffer = new MemoryStream();
        XmlSerializerContext writeContext = new XmlSerializerContext(buffer, SerializeMode.Write);
        ParticleEffectAsset asset = new ParticleEffectAsset();
        ParticleSystem rain = asset.Effect.AddSystem(16);
        rain.RenderMode = ParticleRenderMode.StretchedBillboard;
        rain.StretchScale = 0.5f;
        rain.Trail.MaxPoints = 23;
        asset.Serialize(writeContext.Serializer);
        writeContext.Flush(buffer);
        string text = Encoding.UTF8.GetString(buffer.Bytes);

        ParticleEffectAsset read = ReadText(text);
        Assert.Equal(0.5f, read.Effect.GetSystem(0)!.StretchScale);

        // The same asset as version 1 wrote it: no stretch, start delay or offset (which came
        // after), the payload's version 1.
        string stretchLine = "<f32 name=\"stretch\">0.5</f32>";
        string delayLine = "<f32 name=\"startDelay\">0</f32>";
        string version = $"<u32 name=\"version\">{ParticleEffectAsset.DataVersion}</u32>";
        Assert.Contains(stretchLine, text, StringComparison.Ordinal);
        Assert.Contains(delayLine, text, StringComparison.Ordinal);
        Assert.Contains(version, text, StringComparison.Ordinal);
        string older = AsVersion(text, 1).Replace(stretchLine, string.Empty, StringComparison.Ordinal)
            .Replace(delayLine, string.Empty, StringComparison.Ordinal);

        ParticleEffectAsset readOlder = ReadText(older);
        Assert.Equal(0.1f, readOlder.Effect.GetSystem(0)!.StretchScale);
        Assert.Equal(23, readOlder.Effect.GetSystem(0)!.Trail.MaxPoints);
    }

    /// A system's offset persists; a version 3 asset, written before it, reads with its systems
    /// at their entity, and nothing after it shifts.
    [Fact]
    public void AnOffsetPersistsAndAVersionThreeAssetHasNone()
    {
        Register();
        MemoryStream buffer = new MemoryStream();
        XmlSerializerContext writeContext = new XmlSerializerContext(buffer, SerializeMode.Write);
        ParticleEffectAsset asset = new ParticleEffectAsset();
        ParticleSystem flash = asset.Effect.AddSystem(16);
        flash.Offset = new Float3(0.5f, 1.25f, -2.0f);
        flash.Trail.MaxPoints = 23;
        asset.Serialize(writeContext.Serializer);
        writeContext.Flush(buffer);
        string text = Encoding.UTF8.GetString(buffer.Bytes);

        ParticleEffectAsset read = ReadText(text);
        Assert.Equal(new Float3(0.5f, 1.25f, -2.0f), read.Effect.GetSystem(0)!.Offset);

        string version = $"<u32 name=\"version\">{ParticleEffectAsset.DataVersion}</u32>";
        Assert.Contains(version, text, StringComparison.Ordinal);
        Assert.Contains("<object name=\"offset\">", text, StringComparison.Ordinal);
        string older = AsVersion(text, 3);
        Assert.DoesNotContain("name=\"offset\"", older, StringComparison.Ordinal);

        ParticleEffectAsset readOlder = ReadText(older);
        Assert.Equal(Float3.Zero, readOlder.Effect.GetSystem(0)!.Offset);
        Assert.Equal(23, readOlder.Effect.GetSystem(0)!.Trail.MaxPoints);
    }

    /// A system's depth bias persists; a version 4 asset, written before it, reads with none,
    /// and nothing after it shifts.
    [Fact]
    public void ADepthBiasPersistsAndAVersionFourAssetHasNone()
    {
        Register();
        MemoryStream buffer = new MemoryStream();
        XmlSerializerContext writeContext = new XmlSerializerContext(buffer, SerializeMode.Write);
        ParticleEffectAsset asset = new ParticleEffectAsset();
        ParticleSystem flash = asset.Effect.AddSystem(16);
        flash.DepthBias = 1.5f;
        flash.Trail.MaxPoints = 23;
        asset.Serialize(writeContext.Serializer);
        writeContext.Flush(buffer);
        string text = Encoding.UTF8.GetString(buffer.Bytes);

        ParticleEffectAsset read = ReadText(text);
        Assert.Equal(1.5f, read.Effect.GetSystem(0)!.DepthBias);

        Assert.Contains("<f32 name=\"depthBias\">1.5</f32>", text, StringComparison.Ordinal);
        string older = AsVersion(text, 4);
        Assert.DoesNotContain("depthBias", older, StringComparison.Ordinal);

        ParticleEffectAsset readOlder = ReadText(older);
        Assert.Equal(0.0f, readOlder.Effect.GetSystem(0)!.DepthBias);
        Assert.Equal(23, readOlder.Effect.GetSystem(0)!.Trail.MaxPoints);
    }

    /// A trail's texture mode persists; a version 8 asset, written before it, draws the centre
    /// column, and nothing after it shifts.
    [Fact]
    public void ATrailsTextureModePersistsAndAVersionEightAssetDrawsTheColumn()
    {
        Register();
        MemoryStream buffer = new MemoryStream();
        XmlSerializerContext writeContext = new XmlSerializerContext(buffer, SerializeMode.Write);
        ParticleEffectAsset asset = new ParticleEffectAsset();
        ParticleSystem bolt = asset.Effect.AddSystem(16);
        bolt.Trail.TextureMode = TrailTextureMode.Stretch;
        bolt.LodMinRate = 0.375f;
        asset.Serialize(writeContext.Serializer);
        writeContext.Flush(buffer);
        string text = Encoding.UTF8.GetString(buffer.Bytes);

        Assert.Equal(TrailTextureMode.Stretch,
            ReadText(text).Effect.GetSystem(0)!.Trail.TextureMode);
        string olderText = AsVersion(text, 8);
        Assert.DoesNotContain("textureMode", olderText, StringComparison.Ordinal);
        ParticleSystem older = ReadText(olderText).Effect.GetSystem(0)!;
        Assert.Equal(TrailTextureMode.Column, older.Trail.TextureMode);
        Assert.Equal(0.375f, older.LodMinRate);
    }

    /// A system's distortion settings persist; a version 9 asset, written before them, reads
    /// with the defaults, and nothing after them shifts.
    [Fact]
    public void ASystemsDistortionPersistsAndAVersionNineAssetHasTheDefaults()
    {
        Register();
        MemoryStream buffer = new MemoryStream();
        XmlSerializerContext writeContext = new XmlSerializerContext(buffer, SerializeMode.Write);
        ParticleEffectAsset asset = new ParticleEffectAsset();
        ParticleSystem haze = asset.Effect.AddSystem(16);
        haze.BlendMode = ParticleBlendMode.Distortion;
        haze.DistortionShape = DistortionShape.Ring;
        haze.DistortionStrength = -0.3f;
        haze.DistortionScroll = new Float2(0.25f, 0.5f);
        haze.DistortionRadius = 0.6f;
        haze.DistortionWidth = 0.15f;
        haze.Emitter.SpawnRate = 7.0f;
        asset.Serialize(writeContext.Serializer);
        writeContext.Flush(buffer);
        string text = Encoding.UTF8.GetString(buffer.Bytes);

        ParticleSystem read = ReadText(text).Effect.GetSystem(0)!;
        Assert.Equal(ParticleBlendMode.Distortion, read.BlendMode);
        Assert.Equal(DistortionShape.Ring, read.DistortionShape);
        Assert.Equal(-0.3f, read.DistortionStrength);
        Assert.Equal(new Float2(0.25f, 0.5f), read.DistortionScroll);
        Assert.Equal(0.6f, read.DistortionRadius);
        Assert.Equal(0.15f, read.DistortionWidth);

        string olderText = AsVersion(text, 9);
        Assert.DoesNotContain("distortionShape", olderText, StringComparison.Ordinal);
        ParticleSystem older = ReadText(olderText).Effect.GetSystem(0)!;
        Assert.Equal(DistortionShape.Texture, older.DistortionShape);
        Assert.Equal(0.1f, older.DistortionStrength);
        Assert.Equal(7.0f, older.Emitter.SpawnRate);
    }

    /// A sub-emitter's Every persists; a version 7 asset, written before it, reads with the
    /// default, and nothing after it shifts.
    [Fact]
    public void ASubEmittersEveryPersistsAndAVersionSevenAssetHasTheDefault()
    {
        Register();
        MemoryStream buffer = new MemoryStream();
        XmlSerializerContext writeContext = new XmlSerializerContext(buffer, SerializeMode.Write);
        ParticleEffectAsset asset = new ParticleEffectAsset();
        ParticleSystem bolt = asset.Effect.AddSystem(16);
        SubEmitterLink link = SubEmitterLink.Default();
        link.Trigger = ParticleEventType.Distance;
        link.Every = 0.75f;
        link.ChildSystemIndex = 0;
        bolt.SubEmitters.Add(link);
        bolt.LodMinRate = 0.375f;
        asset.Serialize(writeContext.Serializer);
        writeContext.Flush(buffer);
        string text = Encoding.UTF8.GetString(buffer.Bytes);

        SubEmitterLink read = ReadText(text).Effect.GetSystem(0)!.SubEmitters[0];
        Assert.Equal(ParticleEventType.Distance, read.Trigger);
        Assert.Equal(0.75f, read.Every);
        ParticleSystem older = ReadText(AsVersion(text, 7)).Effect.GetSystem(0)!;
        Assert.Equal(SubEmitterLink.Default().Every, older.SubEmitters[0].Every);
        Assert.Equal(0.375f, older.LodMinRate);
    }

    /// A flipbook's random start persists; a version 6 asset, written before it, reads with
    /// none, and nothing after it shifts.
    [Fact]
    public void AFlipbooksRandomStartPersistsAndAVersionSixAssetHasNone()
    {
        Register();
        MemoryStream buffer = new MemoryStream();
        XmlSerializerContext writeContext = new XmlSerializerContext(buffer, SerializeMode.Write);
        ParticleEffectAsset asset = new ParticleEffectAsset();
        ParticleSystem flames = asset.Effect.AddSystem(16);
        flames.Flipbook.RandomStart = true;
        flames.LodMinRate = 0.375f;
        asset.Serialize(writeContext.Serializer);
        writeContext.Flush(buffer);
        string text = Encoding.UTF8.GetString(buffer.Bytes);

        Assert.True(ReadText(text).Effect.GetSystem(0)!.Flipbook.RandomStart);
        Assert.Contains("<bool name=\"randomStart\">true</bool>", text, StringComparison.Ordinal);
        ParticleSystem older = ReadText(AsVersion(text, 6)).Effect.GetSystem(0)!;
        Assert.False(older.Flipbook.RandomStart);
        Assert.Equal(0.375f, older.LodMinRate);
    }

    /// An asset from before the lifetime curves scaled the start colour reads drawing as it did:
    /// under an alpha curve its colour initializer's alpha becomes one (the curve replaced it),
    /// under a colour curve the whole start colour white; a system without a curve keeps its own.
    [Fact]
    public void AVersionFiveAssetsCurveColoursDrawAsTheyDid()
    {
        Register();
        Float4 tint = new Float4(0.78f, 0.72f, 0.62f, 0.75f);
        string none = WrittenWithCurve(tint, 0);
        string alpha = WrittenWithCurve(tint, 1);
        string colour = WrittenWithCurve(tint, 2);

        Assert.Equal(tint, StartTint(ReadText(alpha)));
        Assert.Equal(tint, StartTint(ReadText(AsVersion(none, 5))));
        Assert.Equal(new Float4(0.78f, 0.72f, 0.62f, 1.0f), StartTint(ReadText(AsVersion(alpha, 5))));
        Assert.Equal(new Float4(1, 1, 1, 1), StartTint(ReadText(AsVersion(colour, 5))));
    }

    /// One system tinted `tint`, under no curve (0), an alpha curve (1) or a colour curve (2).
    private static string WrittenWithCurve(Float4 tint, int curve)
    {
        MemoryStream buffer = new MemoryStream();
        XmlSerializerContext writeContext = new XmlSerializerContext(buffer, SerializeMode.Write);
        ParticleEffectAsset asset = new ParticleEffectAsset();
        ParticleSystem system = asset.Effect.AddSystem(8);
        system.AddInitializer<ColorInitializer>().Color = RangeColor.Constant(tint);
        if (curve == 1)
        {
            system.AddBehavior<AlphaOverLifetimeBehavior>().Curve =
                ParticleCurveFloat.Linear(1.0f, 0.0f);
        }
        else if (curve == 2)
        {
            system.AddBehavior<ColorOverLifetimeBehavior>().Curve =
                ParticleCurveColor.Linear(new Float4(1, 0, 0, 1), new Float4(0, 0, 1, 0));
        }

        asset.Serialize(writeContext.Serializer);
        writeContext.Flush(buffer);
        return Encoding.UTF8.GetString(buffer.Bytes);
    }

    private static Float4 StartTint(ParticleEffectAsset asset) =>
        ((ColorInitializer)asset.Effect.GetSystem(0)!.GetInitializer(0)!).Color.Min;

    /// The text as an asset of an older version wrote it, for the fields from layout 4 on: each
    /// one that came after `version` gone and the payload's version set. A test of an older
    /// field takes that field out itself.
    private static string AsVersion(string text, uint version)
    {
        string older = text.Replace(
            $"<u32 name=\"version\">{ParticleEffectAsset.DataVersion}</u32>",
            $"<u32 name=\"version\">{version}</u32>", StringComparison.Ordinal);
        if (version < 4)
        {
            older = System.Text.RegularExpressions.Regex.Replace(older,
                "<object name=\"offset\">.*?</object>", string.Empty,
                System.Text.RegularExpressions.RegexOptions.Singleline);
        }

        if (version < 10)
        {
            older = System.Text.RegularExpressions.Regex.Replace(older,
                "<object name=\"distortionScroll\">.*?</object>", string.Empty,
                System.Text.RegularExpressions.RegexOptions.Singleline);
            older = System.Text.RegularExpressions.Regex.Replace(older,
                "<[a-z0-9]+ name=\"distortion[A-Za-z]+\">[^<]*</[a-z0-9]+>", string.Empty);
        }

        if (version < 9)
        {
            older = System.Text.RegularExpressions.Regex.Replace(older,
                "<[a-z0-9]+ name=\"textureMode\">[^<]*</[a-z0-9]+>", string.Empty);
        }

        if (version < 8)
        {
            older = System.Text.RegularExpressions.Regex.Replace(older,
                "<f32 name=\"every\">[^<]*</f32>", string.Empty);
        }

        if (version < 7)
        {
            older = System.Text.RegularExpressions.Regex.Replace(older,
                "<bool name=\"randomStart\">[^<]*</bool>", string.Empty);
        }

        if (version < 5)
        {
            older = System.Text.RegularExpressions.Regex.Replace(older,
                "<f32 name=\"depthBias\">[^<]*</f32>", string.Empty);
        }

        return older;
    }

    private static ParticleEffectAsset ReadText(string text)
    {
        MemoryStream stream = new MemoryStream();
        _ = stream.Write(Encoding.UTF8.GetBytes(text));
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        XmlSerializerContext readContext = new XmlSerializerContext(stream, SerializeMode.Read);
        ParticleEffectAsset read = new ParticleEffectAsset();
        read.Serialize(readContext.Serializer);
        Assert.True(readContext.Serializer.IsPayloadOk);
        Assert.Equal(1, read.Effect.SystemCount);
        return read;
    }

    /// PaperKid's Sparkle as git had it before the asset had an envelope of its own (its data
    /// version 0: two systems, the effect's empty links list) reads as the editor reads it,
    /// nothing lost; and the same asset with effect-level links (written in that layout: one into
    /// Flash, one into nothing) has them on its systems, as they behaved.
    [Fact]
    public void AVersionZeroAssetReadsItsEffectLinksOntoItsSystems()
    {
        Register();
        ParticleEffectAsset? asset = ReadFixture("SparkleV0.xasset",
            "scratch_pfx_v0_db", out string reason);
        Assert.NotNull(asset);
        Assert.Equal(2, asset.Effect.SystemCount);
        Assert.Equal("Glints", asset.Effect.GetSystem(0)!.Name);
        Assert.Equal("Flash", asset.Effect.GetSystem(1)!.Name);
        Assert.Empty(asset.Effect.GetSystem(0)!.SubEmitters);
        Assert.Empty(asset.Effect.GetSystem(1)!.SubEmitters);
        Assert.Equal("Textures/SoftDot", asset.SystemTexturePath(1));

        ParticleEffectAsset? linked = ReadFixture("SparkleV0Links.xasset",
            "scratch_pfx_v0_links_db", out reason);
        Assert.NotNull(linked);
        ParticleEffect fx = linked.Effect;
        Assert.Equal(2, fx.SystemCount);

        // Every module the file names is one this build knows: none dropped on read.
        Assert.Equal(5, fx.GetSystem(0)!.InitializerCount);
        Assert.Equal(4, fx.GetSystem(0)!.BehaviorCount);
        Assert.Equal(5, fx.GetSystem(1)!.InitializerCount);
        Assert.Equal(2, fx.GetSystem(1)!.BehaviorCount);
        Assert.Single(fx.GetSystem(0)!.SubEmitters);
        Assert.Equal(1, fx.GetSystem(0)!.SubEmitters[0].ChildSystemIndex);
        Assert.Equal(40, fx.GetSystem(0)!.SubEmitters[0].SpawnCount);
        Assert.Empty(fx.GetSystem(1)!.SubEmitters);
    }

    /// Written now, the asset carries its own envelope at version 1 and reads back as itself.
    [Fact]
    public void AnAssetWrittenNowCarriesItsVersionAndReadsBack()
    {
        Register();
        MemoryStream buffer = new MemoryStream();
        XmlSerializerContext writeContext = new XmlSerializerContext(buffer, SerializeMode.Write);
        ParticleEffectAsset asset = new ParticleEffectAsset();
        ParticleSystem shells = asset.Effect.AddSystem(16);
        _ = asset.Effect.AddSystem(16);
        SubEmitterLink link = SubEmitterLink.Default();
        link.ChildSystemIndex = 1;
        shells.SubEmitters.Add(link);
        asset.Serialize(writeContext.Serializer);
        writeContext.Flush(buffer);

        string text = Encoding.UTF8.GetString(buffer.Bytes);
        Assert.Contains("dataVersions", text, StringComparison.Ordinal);
        Assert.Contains("subEmitters", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\"links\"", text, StringComparison.Ordinal);

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        XmlSerializerContext readContext = new XmlSerializerContext(buffer, SerializeMode.Read);
        ParticleEffectAsset read = new ParticleEffectAsset();
        read.Serialize(readContext.Serializer);
        Assert.True(readContext.Serializer.IsPayloadOk);
        Assert.Equal(2, read.Effect.SystemCount);
        Assert.Single(read.Effect.GetSystem(0)!.SubEmitters);
        Assert.Equal(1, read.Effect.GetSystem(0)!.SubEmitters[0].ChildSystemIndex);
    }

    /// What each system draws with is declared as a reference, so a cook of the effect cooks it.
    [Fact]
    public void AnEffectDeclaresWhatItsSystemsDrawWithAsReferencesSoACookOfItCooksThem()
    {
        ParticleEffectAsset asset = new ParticleEffectAsset();
        ParticleSystem sparks = asset.Effect.AddSystem(64);
        ParticleSystem debris = asset.Effect.AddSystem(64);
        Guid texture = new Guid(0x11, 0x1, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        Guid mesh = new Guid(0x22, 0x2, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        Guid material = new Guid(0x33, 0x3, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        sparks.TextureRef = new Ref<Texture>(texture);
        debris.MeshRef = new Ref<Diligent.Geometry.StaticMesh>(mesh);

        // An empty slot.
        debris.MaterialRefs.Add(new Ref<Diligent.Materials.Material>(Guid.Empty));
        debris.MaterialRefs.Add(new Ref<Diligent.Materials.Material>(material));
        ParticleEffectAssetBuilder builder = new ParticleEffectAssetBuilder();
        AssetBuildContext context = new AssetBuildContext();
        AssetDependencies deps = new AssetDependencies();
        builder.ScanDependencies(asset, context, deps);
        Assert.Equal(3, deps.References.Count);
        Assert.Equal(texture, deps.References[0]);
        Assert.Equal(mesh, deps.References[1]);
        Assert.Equal(material, deps.References[2]);
        Assert.Empty(deps.Reads);
    }

    private static void Register()
    {
        ParticlesPipeline.RegisterAll();
        ParticleResources.RegisterAll();
        ParticleModules.RegisterModules();
        TextureResources.RegisterAll();
    }

    // A fixture beside this project's sources, found up from where the tests run.
    private static bool Fixture(string name, out string text)
    {
        text = string.Empty;
        string dir = CurrentDirectory;
        for (int i = 0; i < 8; i++)
        {
            foreach (string under in new[]
            {
                "Code/Plugins/Particles/Particles.Pipeline.Tests",
                "Plugins/Particles/Particles.Pipeline.Tests",
            })
            {
                string file = Path.Join(Path.Join(dir, under), name);
                if (FileExists(file))
                {
                    text = System.IO.File.ReadAllText(file);
                    return true;
                }
            }

            string parent = Path.Parent(dir).ToString();
            if (parent == dir)
            {
                break;
            }

            dir = parent;
        }

        return false;
    }

    // The fixture read through an instance's envelope as an editor reads an authored one, its
    // guid the instance's, or null with the reason.
    private static ParticleEffectAsset? ReadFixture(string name, string scratch,
        out string outReason)
    {
        Assert.True(Fixture(name, out string text), name);
        _ = RemoveDirectoryRecursive(scratch);
        _ = CreateDirectory(scratch);
        try
        {
            NativeFileSystem mount = new NativeFileSystem(scratch);
            SerializerFactory serializers =
                (stream, mode) => new XmlSerializerContext(stream, mode);
            ContentDatabase database = new ContentDatabase(mount, serializers, "xasset");
            Instance? instance = database.RootGroup!.CreateInstance("Sparkle",
                typeof(ParticleEffectAsset).FullName!);
            Assert.NotNull(instance);

            // The fixture's own id is another's: the instance's in its place.
            text = text.Replace("c0314b33-c9fc-1248-9a29-b93e8f2dff8a",
                instance.Id.ToString(), StringComparison.Ordinal);
            MemoryStream stream = new MemoryStream();
            _ = stream.Write(Encoding.UTF8.GetBytes(text));
            _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
            StringBuilder error = new StringBuilder();
            ISerializable? read = instance.ReadObjectFrom(stream, error);
            outReason = error.ToString();
            return read as ParticleEffectAsset;
        }
        finally
        {
            _ = RemoveDirectoryRecursive(scratch);
        }
    }
}
