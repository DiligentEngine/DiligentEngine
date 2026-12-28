using Diligent.Materials;
using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Render;
using Diligent.Resource;
using Diligent.RHI;
using Diligent.Scenes;
using Diligent.Sprites;
using Diligent.Sprites.Resource;
using Diligent.Textures.Resource;
using Diligent.VFS;
using Xunit;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Engine.Render.Tests;

/// A sprite drawing a frame of an atlas, and the pivot a sprite stands on.
public sealed class SpriteAtlasExtractTests
{
    /// The sheet's texture without a device: a product holding a view no device made, which
    /// extraction only passes along.
    private sealed class SheetFactory : IResourceFactory
    {
        public static readonly TextureViewHandle View = new TextureViewHandle(0, (1 << 24) | 7);
        public static readonly SamplerHandle Sampler = new SamplerHandle(0, (1 << 24) | 9);

        public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<Texture>();

        public Type CookedType => typeof(TextureResource);

        public object? Create(ResourceManager manager, Instance instance)
        {
            Texture texture = new Texture();
            texture.Adopt(null!, default, View, Sampler, 128, 64, TextureFormat.RGBA8Unorm);
            return texture;
        }
    }

    [Fact]
    public void ASpriteDrawsItsAtlasFrameStandingOnItsPivot()
    {
        const string root = "scratch_sprite_atlas_extract";
        _ = RemoveDirectoryRecursive(root);
        _ = CreateDirectory(root);
        try
        {
            SerializableRegistry serializables = new SerializableRegistry();
            TextureResources.RegisterAll(serializables);
            SpriteTypes.RegisterAll(serializables);
            SpriteResources.RegisterAll(serializables);
            ContentDatabase database = new ContentDatabase(new NativeFileSystem(root),
                (stream, mode) => new BinarySerializerContext(stream, mode), "asset",
                serializables);
            Instance sheet = database.RootGroup.CreateInstance("hero_sheet",
                "Diligent.Textures.Resource.TextureResource")!;
            Assert.True(sheet.WriteObject(new TextureResource()).IsOk);

            // The sheet's size left to its texture; a 32 by 48 picture trimmed to 20 by 30.
            Instance atlasInstance = database.RootGroup.CreateInstance("hero",
                "Diligent.Sprites.Resource.SpriteAtlasSource")!;
            Assert.True(atlasInstance.WriteObject(new SpriteAtlasSource
            {
                TextureId = sheet.Id,
                PixelsPerUnit = 16.0f,
                Frames =
                [
                    new SpriteFrame("idle_0.png", 36, 2, 20, 30)
                    {
                        Offset = new Float2(1.0f, -4.0f),
                        SourceWidth = 32,
                        SourceHeight = 48,
                        Rotated = true,
                    },
                ],
            }).IsOk);

            using ResourceManager manager = new ResourceManager(database);
            manager.AddFactory(new SheetFactory());
            manager.AddFactory(new SpriteAtlasFactory());

            using Scene scene = new Scene("world");
            SpriteComponentManager sprites = scene.AddSystem<SpriteComponentManager>();
            EntityHandle hero = scene.CreateEntity("Hero");
            ref SpriteComponent sprite = ref sprites.Add(hero);
            sprite.Atlas.SetId(atlasInstance.Id);
            sprite.Frame = "idle_0.png";
            sprite.Pivot = new Float2(0.5f, 0.0f);
            sprite.ResolveResources(manager);
            scene.UpdateTransforms();

            using (ExtractedScene snapshot = new ExtractedScene())
            {
                RenderExtract.ExtractSpritesInto(scene, snapshot, 1);
                Assert.Equal(1, snapshot.Size);
                SpriteRenderData data = (SpriteRenderData)snapshot.Items[0]!;
                Assert.Equal(SheetFactory.View, data.Texture);
                Assert.Equal(SheetFactory.Sampler, data.Sampler); // the sheet's own sampling
                Assert.Equal(new Float2(20.0f / 16.0f, 30.0f / 16.0f), data.Size);
                Assert.Equal(new Float2(1.0f / 16.0f, 20.0f / 16.0f), data.Offset);
                Assert.Equal(new Float4(36.0f / 128.0f, 2.0f / 64.0f, 30.0f / 128.0f,
                    20.0f / 64.0f), data.UvRect);
                Assert.True(data.UvRotated);
            }

            // A frame the atlas does not have draws nothing, as an unset texture does.
            sprites.Edit(hero).Frame = "missing";
            using (ExtractedScene snapshot = new ExtractedScene())
            {
                RenderExtract.ExtractSpritesInto(scene, snapshot, 1);
                Assert.Equal(0, snapshot.Size);
            }
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    [Fact]
    public void AWholeTextureStandsOnItsPivotToo()
    {
        using Scene scene = new Scene("world");
        SpriteComponentManager sprites = scene.AddSystem<SpriteComponentManager>();
        EntityHandle entity = scene.CreateEntity("Sign");
        ref SpriteComponent sprite = ref sprites.Add(entity);
        sprite.Texture = new TextureViewHandle(0, (1 << 24) | 1);
        sprite.Size = new Float2(2.0f, 4.0f);
        sprite.Pivot = new Float2(0.0f, 0.0f);
        scene.UpdateTransforms();

        using ExtractedScene snapshot = new ExtractedScene();
        RenderExtract.ExtractSpritesInto(scene, snapshot, 1);
        SpriteRenderData data = (SpriteRenderData)snapshot.Items[0]!;
        Assert.Equal(new Float2(2.0f, 4.0f), data.Size);
        Assert.Equal(new Float2(1.0f, 2.0f), data.Offset);
        Assert.False(data.UvRotated);
        Assert.False(data.Sampler.IsValid); // a raw view has no asset to say how it samples
    }

    /// A sprite written before PostTonemap was saved (version 2) reads as drawn before the tone
    /// map, and nothing past its own fields is consumed.
    [Fact]
    public void AVersionTwoSpriteReadsAsDrawnBeforeTheToneMap()
    {
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            writer.PushVersionScope([new SerializedDataVersion(TypeId.Of("sprite"), 2)]);
            Guid texture = Guid.Empty;
            Float2 size = new Float2(2.0f, 3.0f);
            Float4 uvRect = new Float4(0.0f, 0.0f, 1.0f, 1.0f);
            Color tint = new Color(1.0f, 1.0f, 1.0f, 1.0f);
            uint orientation = 0;
            bool additive = false;
            bool visible = true;
            Guid atlas = Guid.Empty;
            string frame = "idle_1.png";
            Float2 pivot = new Float2(0.5f, 0.0f);
            Serializing.SerializeValue(writer, "texture", ref texture);
            writer.Key("size");
            Serializing.Serialize(writer, ref size);
            writer.Key("uvRect");
            Serializing.Serialize(writer, ref uvRect);
            writer.Key("tint");
            Serializing.Serialize(writer, ref tint);
            Serializing.SerializeValue(writer, "orientation", ref orientation);
            Serializing.SerializeValue(writer, "additive", ref additive);
            Serializing.SerializeValue(writer, "visible", ref visible);
            Serializing.SerializeValue(writer, "atlas", ref atlas);
            Serializing.Serialize(writer, "frame", ref frame);
            writer.Key("pivot");
            Serializing.Serialize(writer, ref pivot);
            uint trailing = 77;
            Serializing.SerializeValue(writer, "trailing", ref trailing);
            writer.PopVersionScope();
            Assert.True(writer.IsOk);
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        reader.PushVersionScope([new SerializedDataVersion(TypeId.Of("sprite"), 2)]);
        SpriteComponent sprite = new SpriteComponent();
        sprite.Serialize(reader);
        uint after = 0;
        Serializing.SerializeValue(reader, "trailing", ref after);
        reader.PopVersionScope();
        Assert.True(reader.IsOk);
        Assert.Equal("idle_1.png", sprite.Frame);
        Assert.False(sprite.PostTonemap);
        Assert.Equal(77u, after);
    }

    /// A sprite written before Roll was saved (version 3) reads as unturned, and nothing past
    /// its own fields is consumed. Written and read back at the current version, the roll
    /// survives.
    [Fact]
    public void AVersionThreeSpriteReadsAsUnturned()
    {
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            writer.PushVersionScope([new SerializedDataVersion(TypeId.Of("sprite"), 3)]);
            Guid texture = Guid.Empty;
            Float2 size = new Float2(2.0f, 3.0f);
            Float4 uvRect = new Float4(0.0f, 0.0f, 1.0f, 1.0f);
            Color tint = new Color(1.0f, 1.0f, 1.0f, 1.0f);
            uint orientation = 0;
            bool additive = false;
            bool visible = true;
            Guid atlas = Guid.Empty;
            string frame = string.Empty;
            Float2 pivot = new Float2(0.5f, 0.5f);
            bool postTonemap = true;
            Serializing.SerializeValue(writer, "texture", ref texture);
            writer.Key("size");
            Serializing.Serialize(writer, ref size);
            writer.Key("uvRect");
            Serializing.Serialize(writer, ref uvRect);
            writer.Key("tint");
            Serializing.Serialize(writer, ref tint);
            Serializing.SerializeValue(writer, "orientation", ref orientation);
            Serializing.SerializeValue(writer, "additive", ref additive);
            Serializing.SerializeValue(writer, "visible", ref visible);
            Serializing.SerializeValue(writer, "atlas", ref atlas);
            Serializing.Serialize(writer, "frame", ref frame);
            writer.Key("pivot");
            Serializing.Serialize(writer, ref pivot);
            Serializing.SerializeValue(writer, "postTonemap", ref postTonemap);
            uint trailing = 77;
            Serializing.SerializeValue(writer, "trailing", ref trailing);
            writer.PopVersionScope();
            Assert.True(writer.IsOk);
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        reader.PushVersionScope([new SerializedDataVersion(TypeId.Of("sprite"), 3)]);
        SpriteComponent sprite = new SpriteComponent();
        sprite.Serialize(reader);
        uint after = 0;
        Serializing.SerializeValue(reader, "trailing", ref after);
        reader.PopVersionScope();
        Assert.True(reader.IsOk);
        Assert.True(sprite.PostTonemap);
        Assert.Equal(0.0f, sprite.Roll);
        Assert.Equal(77u, after);

        Core.IO.MemoryStream current = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(current, SerializeMode.Write);
            writer.PushVersionScope([new SerializedDataVersion(TypeId.Of("sprite"), 5)]);
            SpriteComponent turned = new SpriteComponent();
            turned.Roll = -0.5f;
            turned.Serialize(writer);
            writer.PopVersionScope();
            Assert.True(writer.IsOk);
        }

        _ = current.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer currentReader = new BinarySerializer(current, SerializeMode.Read);
        currentReader.PushVersionScope([new SerializedDataVersion(TypeId.Of("sprite"), 5)]);
        SpriteComponent read = new SpriteComponent();
        read.Serialize(currentReader);
        currentReader.PopVersionScope();
        Assert.True(currentReader.IsOk);
        Assert.Equal(-0.5f, read.Roll);
    }

    /// A sprite written before the blend setting (version 4) reads its additive switch into
    /// Blend, keeps its roll, and gets the distortion defaults, consuming nothing past its own
    /// fields. Written and read back at the current version, the distortion settings survive.
    [Fact]
    public void AVersionFourSpritesAdditiveSwitchReadsIntoItsBlend()
    {
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            writer.PushVersionScope([new SerializedDataVersion(TypeId.Of("sprite"), 4)]);
            Guid texture = Guid.Empty;
            Float2 size = new Float2(2.0f, 3.0f);
            Float4 uvRect = new Float4(0.0f, 0.0f, 1.0f, 1.0f);
            Color tint = new Color(1.0f, 1.0f, 1.0f, 1.0f);
            uint orientation = 0;
            bool additive = true;
            bool visible = true;
            Guid atlas = Guid.Empty;
            string frame = string.Empty;
            Float2 pivot = new Float2(0.5f, 0.5f);
            bool postTonemap = false;
            float roll = 0.5f;
            Serializing.SerializeValue(writer, "texture", ref texture);
            writer.Key("size");
            Serializing.Serialize(writer, ref size);
            writer.Key("uvRect");
            Serializing.Serialize(writer, ref uvRect);
            writer.Key("tint");
            Serializing.Serialize(writer, ref tint);
            Serializing.SerializeValue(writer, "orientation", ref orientation);
            Serializing.SerializeValue(writer, "additive", ref additive);
            Serializing.SerializeValue(writer, "visible", ref visible);
            Serializing.SerializeValue(writer, "atlas", ref atlas);
            Serializing.Serialize(writer, "frame", ref frame);
            writer.Key("pivot");
            Serializing.Serialize(writer, ref pivot);
            Serializing.SerializeValue(writer, "postTonemap", ref postTonemap);
            Serializing.SerializeValue(writer, "roll", ref roll);
            uint trailing = 77;
            Serializing.SerializeValue(writer, "trailing", ref trailing);
            writer.PopVersionScope();
            Assert.True(writer.IsOk);
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        reader.PushVersionScope([new SerializedDataVersion(TypeId.Of("sprite"), 4)]);
        SpriteComponent sprite = new SpriteComponent();
        sprite.Serialize(reader);
        uint after = 0;
        Serializing.SerializeValue(reader, "trailing", ref after);
        reader.PopVersionScope();
        Assert.True(reader.IsOk);
        Assert.Equal(SpriteBlend.Additive, sprite.Blend);
        Assert.Equal(0.5f, sprite.Roll);
        Assert.Equal(DistortionShape.Texture, sprite.DistortionShape);
        Assert.Equal(77u, after);

        Core.IO.MemoryStream current = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(current, SerializeMode.Write);
            writer.PushVersionScope([new SerializedDataVersion(TypeId.Of("sprite"), 5)]);
            SpriteComponent wave = new SpriteComponent();
            wave.Blend = SpriteBlend.Distortion;
            wave.DistortionShape = DistortionShape.Swirl;
            wave.DistortionStrength = -0.4f;
            wave.DistortionScroll = new Float2(0.1f, 0.2f);
            wave.DistortionRadius = 0.7f;
            wave.DistortionWidth = 0.05f;
            wave.Serialize(writer);
            writer.PopVersionScope();
            Assert.True(writer.IsOk);
        }

        _ = current.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer currentReader = new BinarySerializer(current, SerializeMode.Read);
        currentReader.PushVersionScope([new SerializedDataVersion(TypeId.Of("sprite"), 5)]);
        SpriteComponent read = new SpriteComponent();
        read.Serialize(currentReader);
        currentReader.PopVersionScope();
        Assert.True(currentReader.IsOk);
        Assert.Equal(SpriteBlend.Distortion, read.Blend);
        Assert.Equal(DistortionShape.Swirl, read.DistortionShape);
        Assert.Equal(-0.4f, read.DistortionStrength);
        Assert.Equal(new Float2(0.1f, 0.2f), read.DistortionScroll);
        Assert.Equal(0.7f, read.DistortionRadius);
        Assert.Equal(0.05f, read.DistortionWidth);
    }

    /// A sprite written before the atlas (version 1) reads as the centred texture it was, the
    /// new fields at their defaults and nothing past its own fields consumed.
    [Fact]
    public void AVersionOneSpriteReadsAsACentredTexture()
    {
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            Guid texture = new Guid(1, 2, 3, [4, 5, 6, 7, 8, 9, 10, 11]);
            Float2 size = new Float2(2.0f, 3.0f);
            Float4 uvRect = new Float4(0.0f, 0.0f, 0.5f, 0.5f);
            Color tint = new Color(1.0f, 1.0f, 1.0f, 1.0f);
            uint orientation = 2;
            bool additive = true;
            bool visible = true;
            Serializing.SerializeValue(writer, "texture", ref texture);
            writer.Key("size");
            Serializing.Serialize(writer, ref size);
            writer.Key("uvRect");
            Serializing.Serialize(writer, ref uvRect);
            writer.Key("tint");
            Serializing.Serialize(writer, ref tint);
            Serializing.SerializeValue(writer, "orientation", ref orientation);
            Serializing.SerializeValue(writer, "additive", ref additive);
            Serializing.SerializeValue(writer, "visible", ref visible);
            uint trailing = 77;
            Serializing.SerializeValue(writer, "trailing", ref trailing);
            Assert.True(writer.IsOk);
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        reader.PushVersionScope([new SerializedDataVersion(TypeId.Of("sprite"), 1)]);
        SpriteComponent sprite = new SpriteComponent();
        sprite.Serialize(reader);
        reader.PopVersionScope();
        Assert.True(reader.IsOk);
        Assert.Equal(new Float2(2.0f, 3.0f), sprite.Size);
        Assert.Equal(SpriteOrientation.WorldAligned, sprite.Orientation);
        Assert.Equal(Guid.Empty, sprite.Atlas.Id);
        Assert.Equal(string.Empty, sprite.Frame);
        Assert.Equal(new Float2(0.5f, 0.5f), sprite.Pivot);

        uint after = 0;
        Serializing.SerializeValue(reader, "trailing", ref after);
        Assert.Equal(77u, after);
    }
}
