using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Sprites.Resource;
using Diligent.Textures;
using Diligent.Textures.Pipeline;
using Diligent.VFS;
using Xunit;

using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.IO.Path;

namespace Diligent.Sprites.Pipeline.Tests;

/// A cocos2d sheet brought in with its texture, cooked, and brought in again.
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
    public void ASheetImportsWithItsTextureCooksItsFramesAndKeepsItsClipsOnReimport()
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

            Instance? sheetInstance = group.GetInstance("hero_pages_sheet");
            Assert.NotNull(sheetInstance);
            Assert.Equal(sheetInstance.Id, atlas.Texture);
            TextureAsset texture = Assert.IsType<TextureAsset>(sheetInstance.ReadObject());
            Assert.Equal("hero_pages.png", texture.FileName.Value);
            Assert.Equal(TextureFilter.Nearest, texture.MagFilter);
            Assert.False(texture.GenerateMipmaps);

            // The cook reads the frames from the copied list.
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
            AssetBuildContext build = new AssetBuildContext
            {
                Sources = new NativeFileSystem(sources),
                Output = output,
            };
            Assert.True(new SpriteAtlasAssetBuilder().Build(atlas, build).IsOk);
            SpriteAtlasSource product = Assert.IsType<SpriteAtlasSource>(output.ReadObject());
            Assert.Equal(sheetInstance.Id, product.TextureId);
            Assert.Equal((128, 64), (product.SheetWidth, product.SheetHeight));
            Assert.Equal(32.0f, product.PixelsPerUnit);
            Assert.Equal(2, product.Frames.Count);
            Assert.True(product.Frames[1].Rotated);
            Assert.Equal("idle", Assert.Single(product.Clips).Name);

            // Brought in again over itself: the frames come from the file, the clips and scale stay.
            context.OnConflict = ImportConflictChoice.Replace;
            Result<Instance> again = importer.Import(plist, context, group, null, null, null);
            Assert.True(again.IsOk);
            Assert.Equal(made.Value.Id, again.Value.Id);
            SpriteAtlasAsset kept = Assert.IsType<SpriteAtlasAsset>(again.Value.ReadObject());
            Assert.Equal("idle", Assert.Single(kept.Clips).Name);
            Assert.Equal(32.0f, kept.PixelsPerUnit);
            Assert.Equal(sheetInstance.Id, kept.Texture);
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

    private static bool WriteText(string path, string text) =>
        WriteFile(path, System.Text.Encoding.UTF8.GetBytes(text)).IsOk;
}
