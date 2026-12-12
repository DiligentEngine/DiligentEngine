using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Xunit;

namespace Diligent.Editor.Play.Tests;

/// The Game tab's resolution dropdown and how it puts the game on its target.
public class GameResolutionTests
{
    [Fact]
    public void TheProjectsFirstThenThePresetsThePreviewsThePanel()
    {
        // Nothing at all: the project's entry (the panel's size) and the panel's.
        List<GameResolutionChoice> bare = [];
        GameResolution.Collect(null, null, null, bare);
        Assert.Equal(2, bare.Count);
        Assert.Equal(GameResolution.ProjectKey, bare[0].Key);
        Assert.Equal("Project (panel size)", bare[0].Label);
        Assert.Equal(0u, bare[0].Width);
        Assert.Equal(GameResolution.PanelKey, bare[1].Key);

        ProjectSettings settings = new ProjectSettings
        {
            RenderWidth = 640,
            RenderHeight = 360,
        };

        ExportPresetSet presets = new ExportPresetSet();

        // Draws at the project's size: not offered.
        presets.Presets.Add(new ExportPreset { Name = "Desktop" });
        presets.Presets.Add(new ExportPreset
        {
            Name = "Handheld",
            OverridesRender = true,
            RenderWidth = 1280,
            RenderHeight = 800,
        });

        GamePreviewSettings previews = new GamePreviewSettings();
        previews.Presets.Add(new GamePreviewResolution("QHD", 2560, 1440));

        // Skipped.
        previews.Presets.Add(new GamePreviewResolution("Broken", 0, 1440));

        List<GameResolutionChoice> choices = [];
        GameResolution.Collect(settings, presets, previews, choices);
        Assert.Equal(4, choices.Count);
        Assert.Equal("Project 640x360", choices[0].Label);
        Assert.Equal(640u, choices[0].Width);
        Assert.Equal("export:Handheld", choices[1].Key);
        Assert.Equal("Handheld 1280x800", choices[1].Label);
        Assert.Equal("preset:QHD", choices[2].Key);
        Assert.Equal(1440u, choices[2].Height);
        Assert.Equal(GameResolution.PanelKey, choices[3].Key);
        Assert.Equal(0u, choices[3].Width);

        string before = Signature(choices, settings);

        // A preset held its own way (a phone-facing Web preset): offered at the project's size,
        // named with its orientation, which the tab previews it with.
        presets.Presets.Add(new ExportPreset
        {
            Name = "Web",
            OverridesOrientation = true,
            Orientation = ScreenOrientation.Landscape,
        });

        List<GameResolutionChoice> held = [];
        GameResolution.Collect(settings, presets, previews, held);
        Assert.Equal(5, held.Count);
        Assert.Equal("export:Web", held[2].Key);
        Assert.Equal("Web 640x360, landscape", held[2].Label);
        Assert.Equal(640u, held[2].Width);
        Assert.True(held[2].OverridesOrientation);
        Assert.Equal(ScreenOrientation.Landscape, held[2].Orientation);
        Assert.False(held[1].OverridesOrientation, "the handheld keeps the project's");

        // The signature follows an orientation too.
        Assert.NotEqual(before, Signature(held, settings));
    }

    /// The Game tab puts the game on its target as the player puts it in a window, so the phone
    /// preview (a portrait 720x1560 screen) turns a landscape game as a phone does.
    [Fact]
    public void TheGameOnAPreviewedPhoneIsTurnedAsAPhoneTurnsIt()
    {
        uint w = GameResolution.PhonePreviewWidth;
        uint h = GameResolution.PhonePreviewHeight;
        Assert.Equal((h * 9) - (w / 2), w * 19);

        // A landscape game with no resolution of its own: the phone's pixels, turned.
        ContentFit turned = GameResolution.GameFitOn(w, h, 0, 0, FitMode.Letterbox,
            ScreenOrientation.Landscape);
        Assert.Equal(ContentRotation.ThreeQuarter, turned.Rotation);
        Assert.True(Near(turned.ContentSize.X, 1560));
        Assert.True(Near(turned.ContentSize.Y, 720));
        Assert.Equal(FitMode.Stretch, turned.Mode);

        // With one: that resolution, by its fit, turned.
        ContentFit sized = GameResolution.GameFitOn(w, h, 1280, 720, FitMode.Letterbox,
            ScreenOrientation.Landscape);
        Assert.Equal(ContentRotation.ThreeQuarter, sized.Rotation);
        Assert.True(Near(sized.ContentSize.X, 1280));
        Assert.Equal(FitMode.Letterbox, sized.Mode);

        // Held any way, or on a target of its own shape: never turned.
        Assert.Equal(ContentRotation.None,
            GameResolution.GameFitOn(w, h, 0, 0, FitMode.Letterbox, ScreenOrientation.Any)
                .Rotation);

        ContentFit panel = GameResolution.GameFitOn(1600, 900, 0, 0, FitMode.Letterbox,
            ScreenOrientation.Landscape);
        Assert.Equal(ContentRotation.None, panel.Rotation);
        Assert.True(Near(panel.ContentSize.X, 1600));
    }

    /// A preset that changes neither size nor orientation but starts at its own quality level plays
    /// differently, so the Game tab offers it, and plays at its level while it is chosen.
    [Fact]
    public void AnExportPresetsOwnQualityLevelMakesItAnEntryCarryingTheLevel()
    {
        ProjectSettings settings = new ProjectSettings
        {
            RenderWidth = 1280,
            RenderHeight = 720,
        };

        ExportPresetSet presets = new ExportPresetSet();
        presets.Presets.Add(new ExportPreset { Name = "Desktop" });

        ExportPreset phone = new ExportPreset
        {
            Name = "Phone",
            QualityLevelId = Guid.NewGuid(),
        };

        presets.Presets.Add(phone);

        List<GameResolutionChoice> choices = [];
        GameResolution.Collect(settings, presets, null, choices);

        int found = -1;
        for (int i = 0; i < choices.Count; i++)
        {
            Assert.NotEqual("export:Desktop", choices[i].Key);
            if (choices[i].Key == "export:Phone")
            {
                found = i;
            }
        }

        Assert.True(found >= 0);
        Assert.Equal(phone.QualityLevelId, choices[found].QualityLevelId);
        Assert.Contains("its quality level", choices[found].Label, StringComparison.Ordinal);
        Assert.Equal(Guid.Empty, choices[0].QualityLevelId);
    }

    private static bool Near(float a, float b) =>
        System.Math.Abs(a - b) <= (0.001f * System.Math.Max(1.0f, System.Math.Abs(b)));

    private static string Signature(List<GameResolutionChoice> choices, ProjectSettings settings)
    {
        StringBuilder text = new StringBuilder();
        GameResolution.Signature(choices, settings, text);
        return text.ToString();
    }
}
