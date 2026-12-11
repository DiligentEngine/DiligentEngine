using System;
using System.Collections.Generic;
using System.Reflection;
using Diligent.Content;
using Diligent.Core;
using Diligent.Pipeline.Importer;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.ModelImporter.Tests;

/// What the import dialog offers, and what turning it off actually stops.
[Collection("ModelImporter")]
public sealed class ModelImportOptionTests
{
    [Fact]
    public void TheDefaultsImportEverythingAndTheRestAreOptIn()
    {
        ModelFileImporter importer = new ModelFileImporter();
        ImportOptions created = importer.CreateOptions();
        Assert.NotNull(created);

        ModelImportOptions? options = created as ModelImportOptions;
        Assert.NotNull(options);
        Assert.True(options.ImportTextures);
        Assert.True(options.ImportMaterials);
        Assert.True(options.ImportAnimations);
        Assert.True(options.GeneratePrefab);
        Assert.True(options.GenerateLods);
        Assert.False(options.GenerateScene);
        Assert.False(options.GenerateCollision);
        Assert.False(options.CollisionConvex);
        Assert.False(options.RootMotion);

        List<FieldInfo> settings = [];
        options.GetSettings(settings);

        // Scale and Up axis first, then Root motion and Generate LODs among the rest.
        Assert.Equal(11, settings.Count);
        Assert.Equal("Scale", ImportOptions.SettingLabel(settings[0]));
        Assert.Equal("Textures", ImportOptions.SettingLabel(settings[2]));
        Assert.Equal(1.0f, options.Scale);
        Assert.Equal(ModelUpAxis.Y, options.UpAxis);
        Assert.True(options.FindSetting("Generate collision", out _));
        Assert.True(options.FindSetting("convex collision", out FieldInfo? convex));
        Assert.NotNull(convex);
        Assert.True(convex.GetCustomAttribute<VisibleWhenAttribute>() != null,
            "shown only while Generate collision is on");
    }

    /// The settings as text, a line each, read back into fresh options; a line naming nothing, or a
    /// value that does not read, is skipped.
    [Fact]
    public void TheSettingsAsTextALineEachReadBackALineNamingNothingSkipped()
    {
        ModelImportOptions from = new ModelImportOptions
        {
            Scale = 0.01f,
            UpAxis = ModelUpAxis.Z,
            GenerateScene = true,
            ImportTextures = false,
        };
        string text = from.SettingsText();
        Assert.StartsWith("Scale=", text, StringComparison.Ordinal);
        Assert.Contains("\nUpAxis=Z\n", text, StringComparison.Ordinal);
        Assert.Contains("\nGenerateScene=true\n", text, StringComparison.Ordinal);
        Assert.Contains("\nImportTextures=false\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Selection", text, StringComparison.Ordinal);

        ModelImportOptions to = new ModelImportOptions();
        to.ReadSettingsText(text);
        Assert.True(Abs(to.Scale - 0.01f) < 1e-6f);
        Assert.Equal(ModelUpAxis.Z, to.UpAxis);
        Assert.True(to.GenerateScene);
        Assert.False(to.ImportTextures);
        Assert.True(to.ImportMaterials, "as recorded: on");

        // What an older or another importer recorded: unknown names and bad values change nothing.
        ModelImportOptions kept = new ModelImportOptions();
        kept.ReadSettingsText(
            "NoSuchSetting=true\nScale=wide\nUpAxis=Sideways\nGeneratePrefab=false\nRootMotion=yes\n");
        Assert.Equal(1.0f, kept.Scale);
        Assert.Equal(ModelUpAxis.Y, kept.UpAxis);
        Assert.False(kept.GeneratePrefab);
        Assert.False(kept.RootMotion);
    }

    /// Textures, materials and the skeleton with its clips each have a setting that leaves them out,
    /// one its options have, a bool on by default.
    [Fact]
    public void TexturesMaterialsAndTheSkeletonWithItsClipsEachHaveASettingThatLeavesThemOut()
    {
        ModelFileImporter importer = new ModelFileImporter();
        ImportOptions options = importer.CreateOptions();
        ReadOnlySpan<ImportResourceKind> kinds =
        [
            ImportResourceKind.Texture, ImportResourceKind.Material,
            ImportResourceKind.Skeleton, ImportResourceKind.AnimationClip,
        ];
        foreach (ImportResourceKind kind in kinds)
        {
            string name = importer.KindSetting(kind);
            Assert.True(name.Length != 0);
            FieldInfo? setting = options.FindBoolSetting(name);
            Assert.NotNull(setting);
            Assert.True((bool)setting.GetValue(options)!, "on by default");
        }

        Assert.True(
            importer.KindSetting(ImportResourceKind.Skeleton)
                == importer.KindSetting(ImportResourceKind.AnimationClip),
            "one setting for both");
        Assert.True(importer.KindSetting(ImportResourceKind.Mesh).Length == 0);
        Assert.True(options.FindBoolSetting("Scale") == null, "not a bool");
        Assert.Null(options.FindBoolSetting("NoSuchSetting"));

        // What it reads is the setting itself.
        options.FindBoolSetting("ImportTextures")!.SetValue(options, false);
        Assert.False(((ModelImportOptions)options).ImportTextures);
    }

    /// Geometry ALWAYS imports; the three toggles gate everything else, and nothing of those types
    /// is left in the group.
    [Fact]
    public void TurningTheTogglesOffLeavesGeometryAlone()
    {
        using ImportFixture fixture = new ImportFixture("scratch_model_options");
        string dropped = fixture.WriteDroppedFile("character.glb", "x");

        LoadedModel prepared = new LoadedModel();
        ModelFixture.Character(prepared.Model);

        ModelImportOptions options = new ModelImportOptions
        {
            ImportTextures = false,
            ImportMaterials = false,
            ImportAnimations = false,
        };

        ModelFileImporter importer = new ModelFileImporter();
        Result<Instance> imported = importer.Import(dropped, fixture.Context, fixture.RootGroup,
            options, prepared, null);
        Assert.True(imported.IsOk);

        ModelManifestAsset? manifest = ImportFixture.ReadManifest(imported.Value);
        Assert.NotNull(manifest);
        Assert.Equal(2, manifest.Manifest.MeshGuid.Count);
        Assert.Empty(manifest.Manifest.MaterialGuid);
        Assert.Equal(Guid.Empty, manifest.Manifest.SkeletonGuid);
        Assert.Empty(manifest.Manifest.AnimationGuid);

        foreach (Instance instance in imported.Value.OwningGroup.Instances)
        {
            Assert.NotEqual("Diligent.Textures.Pipeline.TextureAsset", instance.TypeName);
            Assert.NotEqual("Diligent.Materials.Pipeline.MaterialAsset", instance.TypeName);
            Assert.NotEqual("Diligent.Animation.Pipeline.SkeletonAsset", instance.TypeName);
            Assert.NotEqual("Diligent.Animation.Pipeline.AnimationClipAsset", instance.TypeName);
        }
    }
}
