using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Sprites.Resource;
using Diligent.Textures;
using Diligent.Textures.Pipeline;
using Diligent.VFS;
using Diligent.Xml;
using Diligent.Xml.Serialization;
using Xunit;

using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.IO.Path;

namespace Diligent.Sprites.Pipeline.Tests;

/// A sheet's property list brought in with its texture, cooked from the asset alone, and brought
/// in again; and an atlas saved before atlases held their frames.
public sealed class SpriteAtlasImportTests
{
    private const string Sheet = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
        + "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" "
        + "\"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n<plist version=\"1.0\">"
        + "<dict><key>frames</key><dict>"
        + "<key>hero_idle_000.png</key><dict>"
        + "<key>frame</key><string>{{2,2},{32,48}}</string>"
        + "<key>offset</key><string>{0,0}</string><key>rotated</key><false/>"
        + "<key>sourceSize</key><string>{32,48}</string></dict>"
        + "<key>hero_idle_001.png</key><dict>"
        + "<key>frame</key><string>{{36,2},{32,48}}</string>"
        + "<key>offset</key><string>{0,0}</string><key>rotated</key><true/>"
        + "<key>sourceSize</key><string>{32,48}</string></dict>"
        + "</dict><key>metadata</key><dict><key>format</key><integer>2</integer>"
        + "<key>size</key><string>{128,64}</string>"
        + "<key>textureFileName</key><string>hero_pages.png</string></dict></dict></plist>";

    [Fact]
    public void ASheetImportsItsFramesIntoTheAtlasCooksFromItAndReplacesOnlyFramesOnReimport()
    {
        const string root = "scratch_sprite_atlas_import";
        _ = RemoveDirectoryRecursive(root);
        string drop = Join(root, "drop");
        string sources = Join(root, "sources");
        _ = CreateDirectory(drop);
        _ = CreateDirectory(sources);
        try
        {
            SpriteTypes.RegisterAll();
            SpriteResources.RegisterAll();
            SpritesPipeline.RegisterAll();
            TexturePipeline.RegisterAll();
            string plist = Join(drop, "hero.plist");
            Assert.True(WriteText(plist, Sheet));
            Assert.True(WriteFile(Join(drop, "hero_pages.png"), [1, 2, 3, 4]).IsOk);

            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase database = new ContentDatabase(new NativeFileSystem(Join(root, "db")),
                serializers, "asset");
            Group group = database.RootGroup;
            ImportContext context = new ImportContext(new NativeFileSystem(sources))
            {
                LedgerPath = ImportPaths.ImportLedgerPath(Join(root, ".cache")),
            };
            SpriteAtlasFileImporter importer = new SpriteAtlasFileImporter();

            ImportPlan plan = new ImportPlan();
            importer.DescribeImport(plist, null, null, plan);
            Assert.NotNull(plan.Find(ImportResourceKind.Texture, "hero_pages_sheet"));

            Result<Instance> made = importer.Import(plist, context, group, null, null, null);
            Assert.True(made.IsOk);
            Assert.Equal("hero", made.Value.Name);
            SpriteAtlasAsset atlas = Assert.IsType<SpriteAtlasAsset>(made.Value.ReadObject());
            Assert.Equal("hero.plist", atlas.FileName.Value);
            Assert.True(atlas.HasOwnFrames);
            Assert.Equal(["hero_idle_000.png", "hero_idle_001.png"],
                atlas.Frames.Items.ConvertAll(frame => frame.Name));
            Assert.True(atlas.Frames.Items[1].Rotated);
            Assert.Equal((128, 64), (atlas.SheetWidth, atlas.SheetHeight));

            Instance? sheetInstance = group.GetInstance("hero_pages_sheet");
            Assert.NotNull(sheetInstance);
            Assert.Equal(sheetInstance.Id, atlas.Texture);
            TextureAsset texture = Assert.IsType<TextureAsset>(sheetInstance.ReadObject());
            Assert.Equal("hero_pages.png", texture.FileName.Value);
            Assert.Equal(TextureFilter.Nearest, texture.MagFilter);
            Assert.False(texture.GenerateMipmaps);

            // The cook reads the asset alone: no sources to read from.
            atlas.PixelsPerUnit = 32.0f;
            atlas.Clips.Add(new SpriteClip
            {
                Name = "idle",
                Frames = ["hero_idle_000.png", "hero_idle_001.png"],
            });
            Assert.True(made.Value.WriteObject(atlas).IsOk);
            ContentDatabase cooked = new ContentDatabase(new NativeFileSystem(Join(root, "out")),
                serializers, "rasset");
            Instance output = cooked.RootGroup.CreateInstance("hero",
                "Diligent.Sprites.Resource.SpriteAtlasSource")!;
            AssetBuildContext build = new AssetBuildContext { Output = output };
            Assert.True(new SpriteAtlasAssetBuilder().Build(atlas, build).IsOk);
            SpriteAtlasSource product = Assert.IsType<SpriteAtlasSource>(output.ReadObject());
            Assert.Equal(sheetInstance.Id, product.TextureId);
            Assert.Equal((128, 64), (product.SheetWidth, product.SheetHeight));
            Assert.Equal(32.0f, product.PixelsPerUnit);
            Assert.Equal(2, product.Frames.Count);
            Assert.True(product.Frames[1].Rotated);
            Assert.Equal("idle", Assert.Single(product.Clips).Name);

            // Brought in again from a changed list: the frames are replaced, the clips, scale and
            // guids stay.
            Assert.True(WriteText(plist, Sheet.Replace("hero_idle_001.png", "hero_idle_009.png",
                System.StringComparison.Ordinal)));
            context.OnConflict = ImportConflictChoice.Replace;
            Result<Instance> again = importer.Import(plist, context, group, null, null, null);
            Assert.True(again.IsOk);
            Assert.Equal(made.Value.Id, again.Value.Id);
            SpriteAtlasAsset kept = Assert.IsType<SpriteAtlasAsset>(again.Value.ReadObject());
            Assert.Equal("idle", Assert.Single(kept.Clips).Name);
            Assert.Equal(32.0f, kept.PixelsPerUnit);
            Assert.Equal(sheetInstance.Id, kept.Texture);
            Assert.Equal(["hero_idle_000.png", "hero_idle_009.png"],
                kept.Frames.Items.ConvertAll(frame => frame.Name));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    [Fact]
    public void AParticleListOrASheetWithoutItsTextureIsRefused()
    {
        const string root = "scratch_sprite_atlas_refused";
        _ = RemoveDirectoryRecursive(root);
        string drop = Join(root, "drop");
        _ = CreateDirectory(drop);
        try
        {
            SpritesPipeline.RegisterAll();
            string particles = Join(drop, "spark.plist");
            Assert.True(WriteText(particles, "<plist><dict><key>maxParticles</key>"
                + "<integer>50</integer></dict></plist>"));
            string lonely = Join(drop, "lonely.plist");
            Assert.True(WriteText(lonely, Sheet));

            ContentDatabase database = new ContentDatabase(new NativeFileSystem(Join(root, "db")),
                (stream, mode) => new BinarySerializerContext(stream, mode), "asset");
            ImportContext context = new ImportContext(new NativeFileSystem(Join(root, "src")));
            SpriteAtlasFileImporter importer = new SpriteAtlasFileImporter();
            Assert.Equal(ErrorCode.NotSupported,
                importer.Import(particles, context, database.RootGroup, null, null, null).Error);
            Assert.Equal(ErrorCode.NotFound,
                importer.Import(lonely, context, database.RootGroup, null, null, null).Error);
            Assert.Empty(database.RootGroup.Instances);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    [Fact]
    public void AnAtlasSavedBeforeItHeldItsFramesCooksThemInMemoryAndUpgradesTouchingNothingElse()
    {
        const string root = "scratch_sprite_atlas_unmoved";
        _ = RemoveDirectoryRecursive(root);
        string sources = Join(root, "sources");
        _ = CreateDirectory(sources);
        try
        {
            SpriteTypes.RegisterAll();
            SpriteResources.RegisterAll();
            SpritesPipeline.RegisterAll();
            Assert.True(WriteText(Join(sources, "hero.plist"), Sheet));

            // The text an atlas was saved as before it held frames: no frames, no sheet size.
            XmlDocument document = new XmlDocument();
            Assert.Equal(XmlResult.Ok, document.Parse("<root><object>"
                + "<string name=\"fileName\">hero.plist</string>"
                + "<string name=\"texture\">9d911b69-08f1-4a5a-b3b6-90ca1ae2eda4</string>"
                + "<f32 name=\"pixelsPerUnit\">47.5</f32>"
                + "<array name=\"clips\" count=\"0\"/></object></root>"));
            SpriteAtlasAsset atlas = new SpriteAtlasAsset();
            XmlSerializer reader = new XmlSerializer(document);
            Serializing.Serialize(reader, atlas);
            Assert.True(reader.IsPayloadOk);
            Assert.False(atlas.HasOwnFrames);
            Assert.Equal(47.5f, atlas.PixelsPerUnit);

            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase cooked = new ContentDatabase(new NativeFileSystem(Join(root, "out")),
                serializers, "rasset");
            Instance output = cooked.RootGroup.CreateInstance("hero",
                "Diligent.Sprites.Resource.SpriteAtlasSource")!;
            AssetBuildContext build = new AssetBuildContext
            {
                Sources = new NativeFileSystem(sources),
                Output = output,
            };
            Assert.True(new SpriteAtlasAssetBuilder().Build(atlas, build).IsOk);
            SpriteAtlasSource product = Assert.IsType<SpriteAtlasSource>(output.ReadObject());
            Assert.Equal(2, product.Frames.Count);
            Assert.Equal((128, 64), (product.SheetWidth, product.SheetHeight));

            // Read in memory: the asset is as it was.
            Assert.Empty(atlas.Frames.Items);
            Assert.False(atlas.HasOwnFrames);

            // Upgraded by a host that writes sources: the frames and size come in, the texture,
            // scale and clips stay as they were.
            Assert.True(atlas.NeedsUpgrade);
            Assert.True(atlas.Upgrade(new NativeFileSystem(sources)).IsOk);
            Assert.False(atlas.NeedsUpgrade);
            Assert.Equal(2, atlas.Frames.Items.Count);
            Assert.Equal((128, 64), (atlas.SheetWidth, atlas.SheetHeight));
            Assert.Equal(System.Guid.Parse("9d911b69-08f1-4a5a-b3b6-90ca1ae2eda4"), atlas.Texture);
            Assert.Equal(47.5f, atlas.PixelsPerUnit);
            Assert.Equal("hero.plist", atlas.FileName.Value);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    [Fact]
    public void TheAtlasWritesItsFramesOneLineEachAndReadsThemBack()
    {
        SpriteAtlasAsset atlas = new SpriteAtlasAsset();
        atlas.FileName.Set("hero.plist");
        atlas.Frames.Items.Add(new SpriteFrame("hero idle 0.png", 2, 2, 32, 48));
        atlas.SheetWidth = 128;
        XmlSerializer writer = new XmlSerializer();
        Serializing.Serialize(writer, atlas);
        string text = writer.GetOutput();
        Assert.Contains("<string>2 2 32 48 - hero idle 0.png</string>", text,
            System.StringComparison.Ordinal);

        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse(text));
        SpriteAtlasAsset read = new SpriteAtlasAsset();
        XmlSerializer reader = new XmlSerializer(document);
        Serializing.Serialize(reader, read);
        Assert.True(reader.IsPayloadOk);
        Assert.Equal("hero idle 0.png", Assert.Single(read.Frames.Items).Name);
        Assert.Equal(128, read.SheetWidth);
    }

    [Fact]
    public void AClipNamingAFrameTheSheetLacksIsWarnedOf()
    {
        SpriteAtlasAsset atlas = new SpriteAtlasAsset { Texture = System.Guid.NewGuid() };
        atlas.Frames.Items.Add(new SpriteFrame("a.png", 0, 0, 4, 4));
        atlas.Clips.Add(new SpriteClip { Name = "walk", Frames = ["a.png", "b.png"] });
        List<string> warnings = [];
        new SpriteAtlasAssetBuilder().Warnings(atlas, warnings);
        Assert.Equal("sprite clip 'walk' names frame 'b.png', which the sheet lacks",
            Assert.Single(warnings));
    }

    private static bool WriteText(string path, string text) =>
        WriteFile(path, System.Text.Encoding.UTF8.GetBytes(text)).IsOk;
}
