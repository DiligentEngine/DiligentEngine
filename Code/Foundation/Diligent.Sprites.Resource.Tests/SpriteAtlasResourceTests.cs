using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Sprites.Resource.Tests;

/// A cooked atlas written to a database and bound through the manager.
public class SpriteAtlasResourceTests
{
    [Fact]
    public void ABoundAtlasFindsItsFramesAndClipsByNameAndNamesItsSheet()
    {
        const string root = "scratch_sprite_atlas";
        _ = RemoveDirectoryRecursive(root);
        _ = CreateDirectory(root);
        try
        {
            SerializableRegistry serializables = new SerializableRegistry();
            SpriteTypes.RegisterAll(serializables);
            SpriteResources.RegisterAll(serializables);
            NativeFileSystem mount = new NativeFileSystem(root);
            ContentDatabase database = new ContentDatabase(mount,
                (stream, mode) => new BinarySerializerContext(stream, mode), "asset",
                serializables);

            Guid sheet = Guid.NewGuid();
            SpriteAtlasSource source = new SpriteAtlasSource
            {
                TextureId = sheet,
                SheetWidth = 128,
                SheetHeight = 64,
                PixelsPerUnit = 32.0f,
                Frames =
                [
                    new SpriteFrame("idle_0.png", 0, 0, 32, 32),
                    new SpriteFrame("idle_1.png", 32, 0, 32, 32) { Rotated = true },
                ],
                Clips =
                [
                    new SpriteClip
                    {
                        Name = "idle",
                        Frames = ["idle_0.png", "idle_1.png"],
                        Loop = false,
                        Events = [new SpriteClipEvent(1, "blink")],
                    },
                ],
            };
            Instance instance = database.RootGroup.CreateInstance("hero",
                "Diligent.Sprites.Resource.SpriteAtlasSource")!;
            Assert.True(instance.WriteObject(source).IsOk);

            using ResourceManager manager = new ResourceManager(database);
            SpriteAtlasFactory factory = new SpriteAtlasFactory();
            manager.AddFactory(factory);
            Proxy<SpriteAtlas> bound = manager.Bind<SpriteAtlas>(instance.Id);
            SpriteAtlas? atlas = bound.Get;
            Assert.NotNull(atlas);
            Assert.Equal(sheet, atlas.TextureId);
            Assert.Null(atlas.Texture); // nothing here makes textures
            Assert.Equal((128, 64), (atlas.SheetWidth, atlas.SheetHeight));
            Assert.Equal(32.0f, atlas.PixelsPerUnit);
            Assert.True(atlas.FindFrame("idle_1.png")!.Rotated);
            Assert.Null(atlas.FindFrame("missing"));
            SpriteClip clip = atlas.FindClip("idle")!;
            Assert.False(clip.Loop);
            Assert.Equal("blink", Assert.Single(clip.Events).Name);
            Assert.Null(atlas.FindClip("walk"));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }
}
