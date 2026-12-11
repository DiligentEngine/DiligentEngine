using System.Collections.Generic;
using System.Reflection;
using Diligent.Content;
using Diligent.Core;
using Diligent.Imaging;
using Diligent.Pipeline.Importer;
using Diligent.Textures.Compression;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.IO.Path;

namespace Diligent.Textures.Pipeline.Tests;

/// The importer: what preset a dropped file gets, and what the plan says it would create.
public sealed class TextureImportTests
{
    [Fact]
    public void TheAuthoringHelpersApplyTheRightPreset()
    {
        TextureAsset surface = new TextureAsset();
        TextureImporter.Import2D("art/brick.png", ImageColorSpace.Srgb, surface);
        Assert.Equal("art/brick.png", surface.FileName.Value);
        Assert.Equal(ImageColorSpace.Srgb, surface.ColorSpace);
        Assert.True(surface.GenerateMipmaps);
        Assert.Equal(TextureFilter.MipmapLinear, surface.MinFilter);

        TextureAsset sky = new TextureAsset();
        TextureImporter.ImportEquirectangular("sky/dusk.hdr", sky);
        Assert.Equal(ImageColorSpace.Linear, sky.ColorSpace);
        Assert.Equal(TextureWrap.ClampToEdge, sky.WrapU);
        Assert.False(sky.GenerateMipmaps);
    }

    [Fact]
    public void TheProfilesConfigureUsageAndColourSpaceWithTheSampler()
    {
        TextureAsset asset = new TextureAsset();

        asset.SetupForNormalMap();
        Assert.Equal(TextureUsage.Normal, asset.Usage);
        Assert.Equal(ImageColorSpace.Linear, asset.ColorSpace);
        Assert.True(asset.GenerateMipmaps, "it rides the surface sampler");
        Assert.Equal(TextureWrap.Repeat, asset.WrapU);

        asset.SetupForDataMask();
        Assert.Equal(TextureUsage.Mask, asset.Usage);
        Assert.Equal(ImageColorSpace.Linear, asset.ColorSpace);

        asset.SetupForUI();
        Assert.Equal(TextureUsage.Color, asset.Usage);
        Assert.Equal(ImageColorSpace.Srgb, asset.ColorSpace);
        Assert.False(asset.GenerateMipmaps);

        asset.SetupForEquirectangularSkybox();
        Assert.Equal(TextureUsage.HDR, asset.Usage);
        Assert.Equal(ImageColorSpace.Linear, asset.ColorSpace);

        asset.SetupForCubemapSkybox();
        Assert.Equal(TextureUsage.HDR, asset.Usage);
        Assert.Equal(ImageColorSpace.Linear, asset.ColorSpace);
        Assert.Equal(TextureShape.Cubemap, asset.Shape);
    }

    [Fact]
    public void UsageIsInferredFromTexturePackNameTokens()
    {
        Assert.Equal(TextureUsage.Normal, TextureUsageInference.Infer("foo_nor_gl_4k"));
        Assert.Equal(TextureUsage.Normal, TextureUsageInference.Infer("brick_NORMAL"));

        // ambientCG.
        Assert.Equal(TextureUsage.Normal, TextureUsageInference.Infer("Rock030_NormalGL"));
        Assert.Equal(TextureUsage.Normal,
            TextureUsageInference.Infer("Rock030_1K-JPG_NormalDX"));
        Assert.Equal(TextureUsage.Mask, TextureUsageInference.Infer("bar_disp_2k"));
        Assert.Equal(TextureUsage.Mask, TextureUsageInference.Infer("ground_rough_1k"));
        Assert.Equal(TextureUsage.Mask, TextureUsageInference.Infer("kit_orm"));
        Assert.Equal(TextureUsage.Mask, TextureUsageInference.Infer("trim_AO_2k"));

        // Everything else keeps the colour default, including the near misses the boundary rule
        // exists for: a token only counts when a separator, a digit or the end follows it.
        Assert.Equal(TextureUsage.Color, TextureUsageInference.Infer("grass_diff"));
        Assert.Equal(TextureUsage.Color, TextureUsageInference.Infer("my_armor"));
        Assert.Equal(TextureUsage.Color, TextureUsageInference.Infer("town_north"));

        // The token that decided it, for the import window's note.
        Assert.Equal(TextureUsage.Normal,
            TextureUsageInference.Infer("foo_nor_gl_4k", out string token));
        Assert.Equal("_nor", token);
        Assert.Equal(TextureUsage.Mask, TextureUsageInference.Infer("kit_orm", out token));
        Assert.Equal("_orm", token);
        Assert.Equal(TextureUsage.Color, TextureUsageInference.Infer("grass_diff", out token));
        Assert.Equal(string.Empty, token);
    }

    /// A new usage brings its profile's colour space, wrap and mipmaps; another setting changed
    /// brings nothing along.
    [Fact]
    public void ANewUsageBringsItsProfilesColourSpaceWrapAndMipmaps()
    {
        TextureFileImporter importer = new TextureFileImporter();

        // Color: sRGB, repeat, mipmaps.
        TextureImportOptions options = new TextureImportOptions();
        Assert.True(options.FindSetting("Usage", out FieldInfo? usage));
        Assert.True(options.FindSetting("Mipmaps", out FieldInfo? mipmaps));
        Assert.NotNull(usage);
        Assert.NotNull(mipmaps);
        options.Usage = TextureUsage.Mask;
        importer.SettingChanged(options, usage);
        Assert.Equal(ImageColorSpace.Linear, options.ColorSpace);
        Assert.True(options.GenerateMipmaps);
        Assert.Equal(TextureWrap.Repeat, options.Wrap);
        options.Usage = TextureUsage.HDR;
        importer.SettingChanged(options, usage);
        Assert.Equal(ImageColorSpace.Linear, options.ColorSpace);
        Assert.False(options.GenerateMipmaps);
        Assert.Equal(TextureWrap.ClampToEdge, options.Wrap);
        options.Usage = TextureUsage.Color;
        importer.SettingChanged(options, usage);
        Assert.Equal(ImageColorSpace.Srgb, options.ColorSpace);
        Assert.True(options.GenerateMipmaps);

        // Another setting changed brings nothing along.
        options.ColorSpace = ImageColorSpace.Linear;
        importer.SettingChanged(options, mipmaps);
        Assert.Equal(ImageColorSpace.Linear, options.ColorSpace);
    }

    /// The settings start as the file's preset, its usage guessed from its name with the reason in
    /// the usage's note; the import takes what is set.
    [Fact]
    public void TheSettingsStartAsTheFilesPresetItsUsageGuessedWithTheReasonTheImportTakesThem()
    {
        TextureFileImporter importer = new TextureFileImporter();
        ImportOptions? created = importer.CreateOptions();
        TextureImportOptions? options = created as TextureImportOptions;
        Assert.NotNull(options);
        List<FieldInfo> settings = [];
        options.GetSettings(settings);
        Assert.Equal(5, settings.Count);
        Assert.True(options.FindSetting("Usage", out FieldInfo? usage));
        Assert.NotNull(usage);

        // A normal map by its name: Normal and linear, and the note says which token decided it.
        importer.InitializeOptions("/somewhere/rock_nor_gl.png", options);
        Assert.Equal(TextureUsage.Normal, options.Usage);
        Assert.Equal(ImageColorSpace.Linear, options.ColorSpace);
        Assert.True(options.GenerateMipmaps);
        importer.DescribeSetting("/somewhere/rock_nor_gl.png", options, null, usage,
            out string effect, out string reason);
        Assert.Equal("Its name has \"_nor\"", effect);
        Assert.Equal(string.Empty, reason);

        // Another usage chosen: the note says what the name suggested.
        options.Usage = TextureUsage.Mask;
        importer.DescribeSetting("/somewhere/rock_nor_gl.png", options, null, usage, out effect,
            out reason);
        Assert.Equal("Its name suggests Normal", effect);

        // A plain name: Color, sRGB, and nothing to say.
        importer.InitializeOptions("/somewhere/brick.png", options);
        Assert.Equal(TextureUsage.Color, options.Usage);
        Assert.Equal(ImageColorSpace.Srgb, options.ColorSpace);
        importer.DescribeSetting("/somewhere/brick.png", options, null, usage, out effect,
            out reason);
        Assert.Equal(string.Empty, effect);

        // An .hdr: an environment, said so.
        importer.InitializeOptions("/somewhere/dusk.hdr", options);
        Assert.Equal(TextureUsage.HDR, options.Usage);
        Assert.False(options.GenerateMipmaps);
        importer.DescribeSetting("/somewhere/dusk.hdr", options, null, usage, out effect,
            out reason);
        Assert.Equal("An .hdr is an environment", effect);

        // The import takes what is set: a mask with no mipmaps, clamped.
        using TexturePipelineFixture fixture = new TexturePipelineFixture("import_settings");
        string loose = fixture.PathIn("brick.png");
        _ = WriteFile(loose, [0x89, 0x50, 0x4E, 0x47, 1, 2]);
        options.Usage = TextureUsage.Mask;
        options.ColorSpace = ImageColorSpace.Linear;
        options.GenerateMipmaps = false;
        options.Wrap = TextureWrap.ClampToEdge;
        ImportContext context = new ImportContext(fixture.Root);
        Result<Instance> instance = importer.Import(loose, context, fixture.Database.RootGroup,
            options, null, null);
        Assert.True(instance.IsOk);
        TextureAsset? asset = instance.Value.ReadObject() as TextureAsset;
        Assert.NotNull(asset);
        Assert.Equal(TextureUsage.Mask, asset.Usage);
        Assert.Equal(ImageColorSpace.Linear, asset.ColorSpace);
        Assert.False(asset.GenerateMipmaps);
        Assert.Equal(TextureWrap.ClampToEdge, asset.WrapU);
        Assert.Equal(TextureWrap.ClampToEdge, asset.WrapV);
    }

    [Fact]
    public void ADroppedFileIsCopiedIntoSourcesAndLinked()
    {
        using TexturePipelineFixture fixture = new TexturePipelineFixture("import");

        // A loose file outside the project. The bytes need not be a real image: the IMPORT copies
        // and links, and the cook is what would decode.
        string loose = fixture.PathIn("loose_wall.png");
        _ = WriteFile(loose, [0x89, 0x50, 0x4E, 0x47, 4, 5]);

        TextureFileImporter importer = new TextureFileImporter();
        ImportContext context = new ImportContext(fixture.Root);
        Result<Instance> instance = importer.Import(loose, context, fixture.Database.RootGroup,
            null, null, null);
        Assert.True(instance.IsOk);

        TextureAsset? asset = instance.Value.ReadObject() as TextureAsset;
        Assert.NotNull(asset);
        Assert.Equal("loose_wall.png", asset.FileName.Value);

        // An unrecognised name takes the surface preset.
        Assert.Equal(TextureUsage.Color, asset.Usage);
        Assert.True(asset.GenerateMipmaps);
    }

    [Fact]
    public void ANormalMapSuffixImportsAsLinearNormalUsage()
    {
        using TexturePipelineFixture fixture = new TexturePipelineFixture("import_normal");

        string loose = fixture.PathIn("loose_wall_nor_4k.png");
        _ = WriteFile(loose, [0x89, 0x50, 0x4E, 0x47]);

        TextureFileImporter importer = new TextureFileImporter();
        ImportContext context = new ImportContext(fixture.Root);
        Result<Instance> instance = importer.Import(loose, context, fixture.Database.RootGroup,
            null, null, null);
        Assert.True(instance.IsOk);

        TextureAsset? asset = instance.Value.ReadObject() as TextureAsset;
        Assert.NotNull(asset);
        Assert.Equal(TextureUsage.Normal, asset.Usage);
        Assert.Equal(ImageColorSpace.Linear, asset.ColorSpace);
    }

    [Fact]
    public void DescribeImportListsOneAssetAndASelectionRenamesIt()
    {
        TextureFileImporter importer = new TextureFileImporter();

        ImportPlan plan = new ImportPlan();
        importer.DescribeImport("wall.png", null, null, plan);
        Assert.Single(plan.Entries);
        Assert.Equal(ImportResourceKind.Asset, plan.Entries[0].Kind);
        Assert.Equal("wall", plan.Entries[0].SourceName);
        Assert.Equal("wall", plan.Entries[0].TargetName);

        // The review dialog's rename travels on the BASE options, this importer having none of its
        // own, and the creation site reads it back through the selection accessor.
        ImportOptions options = new ImportOptions();
        options.Selection.Add(new ImportPlanEntry(ImportResourceKind.Asset, "wall",
            "wall_albedo"));
        Assert.Equal("wall_albedo", options.SelectionName(ImportResourceKind.Asset, "wall"));
        Assert.True(options.SelectionEnabled(ImportResourceKind.Asset, "wall"));

        // And a resource the selection says nothing about is still imported: no opinion is not the
        // same as an exclusion.
        Assert.True(options.SelectionEnabled(ImportResourceKind.Asset, "something-else"));
    }

    /// A cube's six faces land together in its group's folder, its asset named for the set and
    /// naming the +X face there; its other faces are that face's companions, which move with it.
    [Fact]
    public void ACubesFacesLandInItsGroupsFolderAndAreItsCompanions()
    {
        using TexturePipelineFixture fixture = new TexturePipelineFixture("cube_folder");
        string loose = fixture.PathIn("loose");
        Assert.True(CreateDirectory(loose));
        string[] faces = ["sky_px", "sky_nx", "sky_py", "sky_ny", "sky_pz", "sky_nz"];
        foreach (string face in faces)
        {
            Assert.True(WriteFile(Join(loose, $"{face}.png"), [0x89, 0x50]).IsOk);
        }

        string sources = fixture.PathIn("Sources");
        Assert.True(CreateDirectory(sources));
        Group group = fixture.Database.RootGroup.CreateGroup("Sky")!;

        TextureFileImporter importer = new TextureFileImporter();
        ImportContext context = new ImportContext(sources);
        Result<Instance> imported = importer.Import(Join(loose, "sky_ny.png"), context, group,
            null, null, null);
        Assert.True(imported.IsOk);
        Assert.Equal("sky", imported.Value.Name);
        TextureAsset? asset = imported.Value.ReadObject() as TextureAsset;
        Assert.NotNull(asset);
        Assert.Equal("Sky/sky_px.png", asset.FileName.Value);
        foreach (string face in faces)
        {
            Assert.True(FileExists(Join(sources, $"Sky/{face}.png")), face);
        }

        List<string> companions = [];
        asset.CompanionFiles(Join(sources, asset.FileName.Value), companions);
        Assert.Equal(5, companions.Count);
        Assert.Equal("sky_nx.png", companions[0]);
        Assert.Equal("sky_nz.png", companions[4]);

        // A plain texture has none.
        asset.Shape = TextureShape.Texture2D;
        List<string> none = [];
        asset.CompanionFiles(Join(sources, asset.FileName.Value), none);
        Assert.Empty(none);
    }
}
