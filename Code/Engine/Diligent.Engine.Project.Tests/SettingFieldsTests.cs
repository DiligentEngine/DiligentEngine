namespace Diligent.Engine.Project.Tests;

using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Settings;
using Xunit;

/// The settings describe themselves: the dialog and the MCP tools read these, so a setting added
/// with a [Setting] is offered by both, and one without is offered by neither.
public sealed class SettingFieldsTests
{
    /// The player's window in a few words, and the settings that sum a project up, by their short
    /// labels in declaration order.
    [Fact]
    public void TheWindowInAFewWordsAndTheSettingsThatSumAProjectUp()
    {
        ProjectSettings settings = new ProjectSettings();
        Assert.Equal("1280 × 720, windowed", settings.WindowSummary());
        settings.WindowWidth = 1920;
        settings.WindowHeight = 1080;
        settings.WindowMode = WindowMode.Fullscreen;
        Assert.Equal("1920 × 1080, fullscreen", settings.WindowSummary());
        settings.WindowMode = WindowMode.Borderless;
        Assert.True(settings.WindowSummary() == "borderless, the display's size",
            "the display's size, not the setting's");

        List<FieldAccessor> fields = [];
        SettingFields.Of(typeof(ProjectSettings), fields);
        StringBuilder summary = new StringBuilder();
        foreach (FieldAccessor field in fields)
        {
            string? label = SettingFields.Summary(field);
            if (label != null)
            {
                _ = summary.Append((summary.Length == 0) ? string.Empty : ",").Append(label);
            }
        }

        Assert.Equal("Default scene,Input map,Run behavior,UI font", summary.ToString());
    }

    /// Each setting names the group it shows in, the Project Settings dialog's tab; one that names
    /// none (an export preset's) is General.
    [Fact]
    public void EachSettingNamesItsCategoryAndNoneIsGeneral()
    {
        List<FieldAccessor> fields = [];
        SettingFields.Of(typeof(ProjectSettings), fields);
        List<string> order = [];
        foreach (FieldAccessor field in fields)
        {
            string category = SettingFields.Category(field);
            if (!order.Contains(category))
            {
                order.Add(category);
            }

            if (field.Name == "RenderWidth")
            {
                Assert.Equal("Display", category);
            }

            if (field.Name == "UiFontIds")
            {
                Assert.Equal("UI", category);
            }

            if (field.Name == "GuiStyleSheetIds")
            {
                Assert.Equal("UI", category);
            }

            if (field.Name == "GuiLoadingDocumentId")
            {
                Assert.Equal("Startup", category);
            }

            if ((field.Name == "QualityLevelIds") || (field.Name == "DefaultQualityId"))
            {
                Assert.Equal("Quality", category);
            }
        }

        Assert.Equal("General,Startup,UI,Display,Quality", string.Join(',', order));

        Assert.Equal("General", SettingFields.DefaultCategory);
        bool probed = false;
        foreach (FieldAccessor field in FieldAccessors.Of(typeof(Probe)))
        {
            if (field.Name != "Unsorted")
            {
                continue;
            }

            Assert.Equal("General", SettingFields.Category(field));
            probed = true;
        }

        Assert.True(probed);
    }

    [Fact]
    public void TheProjectSettingsListTheirSettingsInDeclarationOrderEachWithItsKind()
    {
        List<FieldAccessor> fields = [];
        SettingFields.Of(typeof(ProjectSettings), fields);
        List<string> keys = [];
        foreach (FieldAccessor field in fields)
        {
            keys.Add(SettingFields.Key(field));
        }

        // The engine stamp, the path mirror and what an older manifest carried are not settings.
        Assert.Equal(
            "name,defaultSceneId,defaultInputMapId,runBehaviorClass,"
            + "defaultUiFontId,uiFontIds,renderWidth,renderHeight,renderFit,windowWidth,"
            + "windowHeight,windowMode,windowResizable,presentMode,orientation,guiStyleSheetIds,"
            + "guiReferenceWidth,guiReferenceHeight,guiLoadingDocumentId,qualityLevelIds,defaultQualityId,mcpFolders",
            string.Join(',', keys));

        Assert.Equal(SettingKind.Text, KindOf(fields, "Name"));
        Assert.Equal(SettingKind.Asset, KindOf(fields, "DefaultSceneId"));
        Assert.Equal(SettingKind.AssetList, KindOf(fields, "UiFontIds"));
        Assert.Equal(SettingKind.AssetList, KindOf(fields, "GuiStyleSheetIds"));
        Assert.Equal(SettingKind.Asset, KindOf(fields, "GuiLoadingDocumentId"));
        Assert.Equal(SettingKind.AssetList, KindOf(fields, "QualityLevelIds"));
        Assert.Equal(SettingKind.Asset, KindOf(fields, "DefaultQualityId"));
        Assert.Equal(SettingKind.Count, KindOf(fields, "RenderWidth"));
        Assert.Equal(SettingKind.TextList, KindOf(fields, "McpFolders"));
        Assert.Equal(SettingKind.Choice, KindOf(fields, "RenderFit"));
        Assert.Equal(SettingKind.Flag, KindOf(fields, "WindowResizable"));
        Assert.Equal(SettingKind.Choice, KindOf(fields, "Orientation"));
        Assert.Equal(SettingKind.Choice, KindOf(fields, "PresentMode"));

        foreach (FieldAccessor field in fields)
        {
            SettingAttribute setting = SettingFields.Setting(field)!;
            Assert.NotEmpty(setting.Label);
            if (field.Name == "GuiLoadingDocumentId")
            {
                Assert.Equal("Loading screen", setting.Label);
                Assert.Equal("GuiDocumentAsset", setting.AssetType);
                Assert.Equal("(built-in)", setting.EmptyText);
            }

            if (field.Name == "GuiStyleSheetIds")
            {
                Assert.True((setting.AssetType == "GuiStyleSheetAsset")
                    && (setting.EmptyText == "(none)"));
            }

            if (field.Name == "WindowWidth")
            {
                SettingFields.CountRange(field, out uint least, out uint most);
                Assert.True((least == 1) && (most == 16384));
            }

            if (field.Name == "RenderWidth")
            {
                SettingFields.CountRange(field, out uint least, out uint most);
                Assert.True((least == 0) && (most == 16384), "nought: the output's own size");
            }
        }

        // A count with no range takes every uint.
        bool unbounded = false;
        foreach (FieldAccessor field in FieldAccessors.Of(typeof(Probe)))
        {
            if (field.Name != "AnyCount")
            {
                continue;
            }

            SettingFields.CountRange(field, out uint least, out uint most);
            Assert.True((least == 0) && (most == uint.MaxValue));
            unbounded = true;
        }

        Assert.True(unbounded);
    }

    [Fact]
    public void AChoiceIsReadAndWrittenByItsCaseAndNamesItsCases()
    {
        ProjectSettings settings = new ProjectSettings();
        List<FieldAccessor> fields = [];
        SettingFields.Of(typeof(ProjectSettings), fields);
        foreach (FieldAccessor field in fields)
        {
            if (field.Name == "WindowMode")
            {
                Assert.Equal((long)WindowMode.Windowed,
                    SettingFields.ReadChoice(settings, field));
                SettingFields.WriteChoice(settings, field, (long)WindowMode.Borderless);
                Assert.Equal(WindowMode.Borderless, settings.WindowMode);
                Assert.Equal((long)WindowMode.Borderless,
                    SettingFields.ReadChoice(settings, field));
                Assert.Equal("Windowed, Fullscreen, Borderless",
                    SettingFields.ChoiceNames(field.FieldType));
            }

            if (field.Name == "RenderFit")
            {
                SettingFields.WriteChoice(settings, field, (long)FitMode.IntegerScale);
                Assert.Equal(FitMode.IntegerScale, settings.RenderFit);
            }

            if (field.Name == "WindowWidth")
            {
                // The Beef wrote through the field's ADDRESS; the port writes the field.
                Assert.True(field.SetBoxed(settings, 800u));
                Assert.Equal(800u, settings.WindowWidth);
            }
        }
    }

    [Fact]
    public void ThePathMirrorFollowsItsGuid()
    {
        ProjectSettings settings = new ProjectSettings();
        Guid scene = Guid.NewGuid();
        settings.DefaultSceneId = scene;
        settings.RefreshPathMirrors(id => (id == scene) ? "Scenes/Main.scene" : string.Empty);
        Assert.Equal("Scenes/Main.scene", settings.DefaultScene);
        settings.DefaultSceneId = Guid.Empty;
        settings.RefreshPathMirrors(id => "Scenes/Main.scene");
        Assert.True(settings.DefaultScene.Length == 0, "an unset guid clears its mirror");
    }

    private static SettingKind KindOf(List<FieldAccessor> fields, string name)
    {
        foreach (FieldAccessor field in fields)
        {
            if (field.Name == name)
            {
                _ = SettingFields.KindOf(field, out SettingKind kind);
                return kind;
            }
        }

        Assert.Fail($"no setting {name}");
        return SettingKind.Text;
    }

    /// A setting that names no category, and a count with no range.
    internal sealed class Probe
    {
        [Setting("Unsorted")]
        public string Unsorted = string.Empty;

        [Setting("Any count")]
        public uint AnyCount = 0;
    }
}
