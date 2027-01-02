namespace Diligent.Fonts.Pipeline.Tests;

using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Fonts.HarfBuzz;
using Diligent.Fonts.Resource;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Resource;
using Diligent.VFS;
using Diligent.Xml;
using Diligent.Xml.Serialization;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.Math;

/// The font cook: a typeface file baked into a rasteriser free product.
///
/// Rasteriser free is the point. What binds at runtime carries the glyph metrics and the atlas image
/// already, so a player links no font library at all.
public sealed class FontAssetCookTests
{
    private const string SourceRoot = "scratch_fonts_pipeline_src";
    private const string CookedRoot = "scratch_fonts_pipeline_out";
    private const string SourceName = "test.ttf";
    private const string ProductType = "Diligent.Fonts.Resource.FontResource";

    /// A coverage ramp: one entry per authored size, each with its own baked atlas.
    [Fact]
    public void ARasterRampCooksAnEntryPerSize()
    {
        MakeRoots();
        try
        {
            if (!FontTestFile.StageInto(SourceRoot, SourceName))
            {
                // No data in this checkout, so nothing to measure.
                return;
            }

            FontsPipeline.RegisterAll();
            FontResources.RegisterAll();

            NativeFileSystem sourceMount = new NativeFileSystem(SourceRoot);
            NativeFileSystem cookedMount = new NativeFileSystem(CookedRoot);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);

            Guid id;
            {
                ContentDatabase database = new ContentDatabase(cookedMount, serializers, "rasset");
                Instance? instance = database.RootGroup.CreateInstance("uifont", ProductType);
                Assert.NotNull(instance);
                id = instance.Id;

                FontAsset asset = new FontAsset
                {
                    Family = "TestMono",
                    FirstCodepoint = 32,

                    // ASCII keeps the bake quick.
                    LastCodepoint = 126,
                    AtlasWidth = 512,
                    AtlasHeight = 512,
                };
                asset.FileName.Set(SourceName);
                asset.Sizes.Clear();
                asset.Sizes.Add(12.0f);
                asset.Sizes.Add(24.0f);

                FontAssetBuilder builder = new FontAssetBuilder();
                Assert.Equal(typeof(FontAsset), builder.AssetType);
                Assert.Equal(typeof(FontResource), builder.ProductType);

                AssetBuildContext context = new AssetBuildContext
                {
                    Sources = sourceMount,
                    Output = instance,
                };
                Assert.True(builder.Build(asset, context).IsOk);
            }

            ContentDatabase reopened = new ContentDatabase(cookedMount, serializers, "rasset");
            using ResourceManager manager = new ResourceManager(reopened);
            manager.AddFactory(new FontFactory());

            Font? font = manager.Bind<Font>(id).Get;
            Assert.NotNull(font);
            Assert.Equal("TestMono", font.Family);
            Assert.Equal(2, font.EntryCount);

            // The font file came along (a shaper reads its tables), and every entry's font lends it.
            Assert.True(font.SourceData.Length > 1000);
            Assert.True(font.EntryAt(0).Font!.SourceData.Overlaps(font.SourceData),
                "every entry's font lends the product's own bytes");
            Assert.Equal(font.SourceData.Length, font.EntryAt(1).Font!.SourceData.Length);

            FontEntry? entry = font.ClosestEntry(12.0f);
            Assert.NotNull(entry);
            Assert.True(IsNear(entry.PixelHeight, 12.0f));

            Assert.NotNull(entry.Font);
            Assert.True(entry.Font.HasGlyph('A'));
            Assert.True(entry.Font.GetGlyphInfo('A').AdvanceWidth > 0.0f);
            Assert.True(entry.Font.Metrics.Ascent > 0.0f);

            Assert.NotNull(entry.Atlas);
            Assert.Equal(AtlasMode.Coverage, entry.Atlas.Mode);
            Assert.True(entry.Atlas.Contains(entry.Atlas.GlyphFor('A')));

            float cursor = 0.0f;
            Assert.True(entry.Atlas.GetGlyphQuad(entry.Atlas.GlyphFor('A'), ref cursor, 0.0f,
                out _));

            // The advance moved.
            Assert.True(cursor > 0.0f);

            Assert.NotNull(entry.AtlasImage);
            Assert.Equal(512u, entry.AtlasImage.Width);

            // Expanded to RGBA.
            Assert.Equal(512 * 512 * 4, entry.AtlasImage.PixelData.Length);
        }
        finally
        {
            RemoveRoots();
        }
    }

    /// The distance field bake: ONE entry whatever the ramp says, since a field is resolution
    /// independent and scales instead of being re-baked per size.
    [Fact]
    public void ADistanceFieldBakeCooksOneScalableEntry()
    {
        MakeRoots();
        try
        {
            if (!FontTestFile.StageInto(SourceRoot, SourceName))
            {
                return;
            }

            FontsPipeline.RegisterAll();
            FontResources.RegisterAll();

            NativeFileSystem sourceMount = new NativeFileSystem(SourceRoot);
            NativeFileSystem cookedMount = new NativeFileSystem(CookedRoot);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);

            Guid id;
            {
                ContentDatabase database = new ContentDatabase(cookedMount, serializers, "rasset");
                Instance? instance = database.RootGroup.CreateInstance("uifont", ProductType);
                Assert.NotNull(instance);
                id = instance.Id;

                FontAsset asset = new FontAsset
                {
                    Mode = FontBakeMode.DistanceField,
                    DistanceFieldSize = 32.0f,

                    // An effects font's wider field.
                    DistanceFieldRange = 8.0f,
                    FirstCodepoint = 'A',

                    // A small range keeps the bake quick.
                    LastCodepoint = 'Z',
                    AtlasWidth = 256,
                    AtlasHeight = 256,
                };
                asset.FileName.Set(SourceName);

                AssetBuildContext context = new AssetBuildContext
                {
                    Sources = sourceMount,
                    Output = instance,
                };
                Assert.True(new FontAssetBuilder().Build(asset, context).IsOk);
            }

            ContentDatabase reopened = new ContentDatabase(cookedMount, serializers, "rasset");
            using ResourceManager manager = new ResourceManager(reopened);
            manager.AddFactory(new FontFactory());

            Font? font = manager.Bind<Font>(id).Get;
            Assert.NotNull(font);
            Assert.Equal(1, font.EntryCount);

            FontEntry entry = font.EntryAt(0);
            Assert.NotNull(entry.Atlas);
            Assert.Equal(AtlasMode.DistanceField, entry.Atlas.Mode);
            Assert.True(IsNear(entry.Atlas.DistanceFieldRange, 8.0f), "the asset's range, cooked");
            Assert.True(entry.Atlas.Contains(entry.Atlas.GlyphFor('Q')));
            Assert.NotNull(entry.AtlasImage);

            // A distance field carries DISTANCES, not colour, so decoding it as sRGB would bend
            // every edge it describes.
            Assert.Equal(Diligent.Image.ImageColorSpace.Linear, entry.AtlasImage.ColorSpace);
        }
        finally
        {
            RemoveRoots();
        }
    }

    /// A cooked distance-field font draws everything HarfBuzz shapes from its range: the joined
    /// Arabic forms no codepoint maps to are baked and their regions kept. A cook that kept only the
    /// codepoints' own glyphs drew joined Arabic, and every fi ligature, as nothing.
    [Fact]
    public void ADistanceFieldCookKeepsTheGlyphsShapingReaches()
    {
        MakeRoots();
        try
        {
            if (!FontTestFile.StageInto(SourceRoot, SourceName, FontTestFile.DejaVuMono))
            {
                return;
            }

            FontsPipeline.RegisterAll();
            FontResources.RegisterAll();

            NativeFileSystem sourceMount = new NativeFileSystem(SourceRoot);
            NativeFileSystem cookedMount = new NativeFileSystem(CookedRoot);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);

            Guid id;
            {
                ContentDatabase database = new ContentDatabase(cookedMount, serializers, "rasset");
                Instance? instance = database.RootGroup.CreateInstance("uifont", ProductType);
                Assert.NotNull(instance);
                id = instance.Id;

                FontAsset asset = new FontAsset
                {
                    Mode = FontBakeMode.DistanceField,
                    DistanceFieldSize = 32.0f,

                    // The Arabic letters.
                    FirstCodepoint = 0x0621,
                    LastCodepoint = 0x064A,
                    AtlasWidth = 1024,
                    AtlasHeight = 1024,
                };
                asset.FileName.Set(SourceName);

                AssetBuildContext context = new AssetBuildContext
                {
                    Sources = sourceMount,
                    Output = instance,
                };
                Assert.True(new FontAssetBuilder().Build(asset, context).IsOk);
            }

            try
            {
                ContentDatabase reopened =
                    new ContentDatabase(cookedMount, serializers, "rasset");
                using ResourceManager manager = new ResourceManager(reopened);
                manager.AddFactory(new FontFactory());
                Font? font = manager.Bind<Font>(id).Get;
                Assert.NotNull(font);
                FontEntry entry = font.EntryAt(0);
                Assert.NotNull(entry.Font);
                Assert.NotNull(entry.Atlas);

                ITextShaper shaper = HarfBuzzShaping.CreateShaper();
                List<GlyphPosition> glyphs = [];
                Assert.True(shaper.ShapeText(entry.Font, "سلام", glyphs).IsOk);
                Assert.Equal(3, glyphs.Count);
                int joinedForms = 0;
                foreach (GlyphPosition glyph in glyphs)
                {
                    Assert.True(entry.Atlas.Contains(glyph.GlyphId),
                        $"glyph {glyph.GlyphId} has its place in the atlas");
                    bool nominal = false;
                    for (int codepoint = 0x0621; codepoint <= 0x064A; codepoint++)
                    {
                        nominal = nominal || (entry.Atlas.GlyphFor(codepoint) == glyph.GlyphId);
                    }

                    if (!nominal)
                    {
                        joinedForms++;
                    }
                }

                Assert.True(joinedForms > 0, "and some are forms no codepoint maps to");
            }
            finally
            {
                // The builder installed it.
                HarfBuzzShaping.Uninstall();
            }
        }
        finally
        {
            RemoveRoots();
        }
    }

    /// Builds run in parallel on job workers; installing HarfBuzz from Build raced another worker's
    /// shaper lookup, so the builder installs it when it is made.
    [Fact]
    public void TheFontBuilderInstallsHarfBuzzWhenMadeNotAsItBuilds()
    {
        HarfBuzzShaping.Uninstall();
        Assert.False(HarfBuzzShaping.IsInstalled);
        FontAssetBuilder builder = new FontAssetBuilder();
        Assert.True(HarfBuzzShaping.IsInstalled);
        HarfBuzzShaping.Uninstall();
        Assert.NotNull(builder);
    }

    /// The distance field's range is an appended field: it round trips through the asset's text, and
    /// an asset saved before it takes the 4-texel default.
    [Fact]
    public void TheDistanceFieldRangeRoundTripsAndAnOlderAssetTakesTheDefault()
    {
        FontAsset asset = new FontAsset
        {
            Mode = FontBakeMode.DistanceField,
            DistanceFieldRange = 8.0f,
        };
        string text;
        {
            XmlSerializer writer = new XmlSerializer();
            ((ISerializable)asset).Serialize(writer);
            text = writer.GetOutput();
        }

        {
            XmlDocument document = new XmlDocument();
            Assert.True(document.Parse(text).IsOk(), text);
            XmlSerializer reader = new XmlSerializer(document);
            FontAsset back = new FontAsset();
            ((ISerializable)back).Serialize(reader);
            Assert.True(reader.IsOk);
            Assert.True(IsNear(back.DistanceFieldRange, 8.0f), text);
        }

        // Saved before it: the key removed, as every font asset written until now.
        string key = "<f32 name=\"distanceFieldRange\">8</f32>";
        Assert.Contains(key, text, StringComparison.Ordinal);
        string older = text.Replace(key, string.Empty, StringComparison.Ordinal);
        XmlDocument olderDocument = new XmlDocument();
        Assert.True(olderDocument.Parse(older).IsOk(), older);
        XmlSerializer olderReader = new XmlSerializer(olderDocument);
        FontAsset olderBack = new FontAsset();
        ((ISerializable)olderBack).Serialize(olderReader);
        Assert.True(olderReader.IsOk);
        Assert.True(IsNear(olderBack.DistanceFieldRange, 4.0f));
        Assert.Equal(FontBakeMode.DistanceField, olderBack.Mode);
    }

    [Fact]
    public void TheImporterClaimsFontExtensionsOnly()
    {
        FontAssetImporter importer = new FontAssetImporter();
        Assert.True(importer.Accepts("ttf"));
        Assert.True(importer.Accepts("otf"));
        Assert.True(importer.Accepts("ttc"));
        Assert.False(importer.Accepts("png"));
        Assert.False(importer.Accepts("xasset"));
    }

    /// An imported font bakes a distance field, sharp at every size, named for its file.
    [Fact]
    public void AnImportedFontBakesADistanceField()
    {
        MakeRoots();
        try
        {
            if (!FontTestFile.StageInto(SourceRoot, SourceName))
            {
                // No data in this checkout, so nothing to import.
                return;
            }

            FontsPipeline.RegisterAll();
            NativeFileSystem dbMount = new NativeFileSystem(CookedRoot);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase sourceDb = new ContentDatabase(dbMount, serializers, "asset");
            ImportContext context = new ImportContext(new NativeFileSystem(SourceRoot));
            Result<Instance> made = new FontAssetImporter().Import(
                Diligent.Core.IO.Path.Join(SourceRoot, SourceName), context, sourceDb.RootGroup,
                null, null, null);
            Assert.True(made.IsOk);
            FontAsset? asset = made.Value.ReadObject() as FontAsset;
            Assert.NotNull(asset);
            Assert.Equal(FontBakeMode.DistanceField, asset!.Mode);
            Assert.Equal("test", asset.Family);
        }
        finally
        {
            RemoveRoots();
        }
    }

    /// A source file that is not there is an ERROR rather than an empty font.
    [Fact]
    public void AMissingSourceFileFailsTheBuild()
    {
        MakeRoots();
        try
        {
            FontsPipeline.RegisterAll();
            FontResources.RegisterAll();

            NativeFileSystem sourceMount = new NativeFileSystem(SourceRoot);
            NativeFileSystem cookedMount = new NativeFileSystem(CookedRoot);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);
            ContentDatabase database = new ContentDatabase(cookedMount, serializers, "rasset");
            Instance? instance = database.RootGroup.CreateInstance("uifont", ProductType);
            Assert.NotNull(instance);

            FontAsset asset = new FontAsset();
            asset.FileName.Set("does_not_exist.ttf");

            AssetBuildContext context = new AssetBuildContext
            {
                Sources = sourceMount,
                Output = instance,
            };
            Assert.False(new FontAssetBuilder().Build(asset, context).IsOk);
        }
        finally
        {
            RemoveRoots();
        }
    }

    /// A coverage ramp asked for a size past its largest bake is drawn scaled up from that bake,
    /// and its glyphs are drawn at the scale its layout places them: twice the bake, twice the
    /// glyph and twice the advance. A title scaled up so drew glyphs larger than their spacing,
    /// overlapping one another.
    [Fact]
    public void ACoverageSizePastTheLargestBakeDrawsGlyphsAtTheScaleTheyArePlaced()
    {
        MakeRoots();
        try
        {
            if (!FontTestFile.StageInto(SourceRoot, SourceName))
            {
                return;
            }

            FontsPipeline.RegisterAll();
            FontResources.RegisterAll();

            NativeFileSystem sourceMount = new NativeFileSystem(SourceRoot);
            NativeFileSystem cookedMount = new NativeFileSystem(CookedRoot);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);

            Guid id;
            {
                ContentDatabase database = new ContentDatabase(cookedMount, serializers, "rasset");
                Instance? instance = database.RootGroup.CreateInstance("uifont", ProductType);
                Assert.NotNull(instance);
                id = instance.Id;

                FontAsset asset = new FontAsset
                {
                    Family = "TestMono",
                    FirstCodepoint = 32,
                    LastCodepoint = 126,
                    AtlasWidth = 512,
                    AtlasHeight = 512,
                };
                asset.FileName.Set(SourceName);
                asset.Sizes.Clear();
                asset.Sizes.Add(24.0f);

                AssetBuildContext context = new AssetBuildContext
                {
                    Sources = sourceMount,
                    Output = instance,
                };
                Assert.True(new FontAssetBuilder().Build(asset, context).IsOk);
            }

            ContentDatabase reopened = new ContentDatabase(cookedMount, serializers, "rasset");
            using ResourceManager manager = new ResourceManager(reopened);
            manager.AddFactory(new FontFactory());
            using ResourceFontService service = new ResourceFontService();
            service.AddFont(manager.Bind<Font>(id).Get);

            CachedFont? at24 = service.GetFont("TestMono", 24.0f);
            CachedFont? at48 = service.GetFont("TestMono", 48.0f);
            Assert.NotNull(at24);
            Assert.NotNull(at48);
            Assert.Equal(48.0f, at48.Font.PixelHeight);

            int glyph = at24.Atlas.GlyphFor('H');
            Assert.True(at24.Atlas.GetGlyphQuadAt(glyph, 0.0f, 0.0f, out GlyphQuad small));
            Assert.True(at48.Atlas.GetGlyphQuadAt(at48.Atlas.GlyphFor('H'), 0.0f, 0.0f,
                out GlyphQuad large));

            float smallHeight = small.Y1 - small.Y0;
            float largeHeight = large.Y1 - large.Y0;
            Assert.True(IsNear(largeHeight, smallHeight * 2.0f, 0.5f),
                $"the glyph is drawn {largeHeight} tall at 48, against {smallHeight} at 24");

            // And placed at the same scale, by the shaper every label lays out through.
            List<GlyphPosition> smallPositions = [];
            List<GlyphPosition> largePositions = [];
            Assert.True(at24.Shaper!.ShapeText(at24.Font, "HH", smallPositions).IsOk);
            Assert.True(at48.Shaper!.ShapeText(at48.Font, "HH", largePositions).IsOk);
            Assert.True(IsNear(largePositions[1].X, smallPositions[1].X * 2.0f, 0.5f),
                $"the second glyph is placed at {largePositions[1].X} at 48, against {smallPositions[1].X} at 24");
        }
        finally
        {
            RemoveRoots();
        }
    }

    private static bool IsNear(float a, float b, float tolerance = 0.01f) =>
        Abs(a - b) <= tolerance;

    private static void MakeRoots()
    {
        foreach (string root in new[] { SourceRoot, CookedRoot })
        {
            _ = RemoveDirectoryRecursive(root);
            _ = CreateDirectory(root);
        }
    }

    private static void RemoveRoots()
    {
        _ = RemoveDirectoryRecursive(SourceRoot);
        _ = RemoveDirectoryRecursive(CookedRoot);
    }
}
