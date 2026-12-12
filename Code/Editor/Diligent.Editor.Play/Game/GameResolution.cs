using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Engine.Project;

namespace Diligent.Editor.Play;

/// One entry of the Game tab's resolution dropdown.
public sealed class GameResolutionChoice
{
    /// "project", "export:&lt;preset&gt;", "preset:&lt;name&gt;" or "panel".
    public string Key = string.Empty;
    public string Label = string.Empty;

    /// Nought for the panel's own size.
    public uint Width;
    public uint Height;

    /// An export preset held its own way (a phone-facing Web preset says Landscape): the Game tab
    /// previews it so; otherwise the project's orientation applies.
    public bool OverridesOrientation;
    public ScreenOrientation Orientation = ScreenOrientation.Any;

    /// The quality level an export preset starts at (nil: the project's), which the Game tab plays
    /// at while it previews that preset.
    public Guid QualityLevelId;
}

/// One entry of the Game tab's quality dropdown: the previewed preset's level, or one of the
/// project's levels for the session.
public sealed class GameQualityChoice
{
    /// GameResolution.PresetQualityKey, or the level's guid.
    public string Key = string.Empty;

    /// What the dropdown shows: the level's asset path.
    public string Label = string.Empty;

    /// Nil for the preset's entry.
    public Guid LevelId;
}

/// What the Game tab draws at, and how it shows a game: pure, so a test reads it.
public static class GameResolution
{
    public const string ProjectKey = "project";
    public const string PanelKey = "panel";

    /// The quality dropdown's entry that plays at the previewed preset's level (else the
    /// project's).
    public const string PresetQualityKey = "preset";

    /// The Game tab's phone preview: a phone held upright, 9 by 19.5.
    public const uint PhonePreviewWidth = 720;
    public const uint PhonePreviewHeight = 1560;

    /// The game on a `width` x `height` target (the panel, or the previewed phone's screen), as the
    /// player puts it in its window: its render resolution (0 x 0: none) fitted by `fit`, turned a
    /// quarter when `orientation` is not the target's shape, and then at the target's pixels turned
    /// when it has no resolution of its own.
    public static ContentFit GameFitOn(uint width, uint height, uint renderWidth,
        uint renderHeight, FitMode fit, ScreenOrientation orientation)
    {
        float w = width;
        float h = height;
        ContentRotation turn = ContentFit.TurnFor(orientation, w, h);
        bool swaps = (turn == ContentRotation.Quarter) || (turn == ContentRotation.ThreeQuarter);
        bool sized = (renderWidth > 0) && (renderHeight > 0);
        Float2 content = sized
            ? new Float2(renderWidth, renderHeight)
            : (swaps ? new Float2(h, w) : new Float2(w, h));

        return new ContentFit(new Rectangle(0, 0, w, h), content, sized ? fit : FitMode.Stretch, turn);
    }

    /// The orientation's name for a label, empty for Any.
    public static string OrientationLabel(ScreenOrientation orientation) => orientation switch
    {
        ScreenOrientation.Landscape => "landscape",
        ScreenOrientation.Portrait => "portrait",
        _ => string.Empty,
    };

    /// The dropdown's entries, in order: the project's own render resolution (the default); each
    /// export preset that draws at its own size or is held its own way, as that platform would; the
    /// user's preview presets; then the panel's own size. `presets` and `previews` may be null.
    public static void Collect(ProjectSettings? settings, ExportPresetSet? presets,
        GamePreviewSettings? previews, List<GameResolutionChoice> outChoices)
    {
        ArgumentNullException.ThrowIfNull(outChoices);

        GameResolutionChoice project = new GameResolutionChoice
        {
            Key = ProjectKey,
        };

        if ((settings != null) && settings.HasRenderResolution)
        {
            project.Width = settings.RenderWidth;
            project.Height = settings.RenderHeight;
            project.Label = string.Create(CultureInfo.InvariantCulture,
                $"Project {project.Width}x{project.Height}");
        }
        else
        {
            project.Label = "Project (panel size)";
        }

        outChoices.Add(project);

        if (presets != null)
        {
            foreach (ExportPreset preset in presets.Presets)
            {
                // A preset that draws at its own size, is held its own way or starts at its own
                // quality level; one that changes none of them looks as the project does.
                bool ownSize = preset.OverridesRender && (preset.RenderWidth > 0)
                    && (preset.RenderHeight > 0);
                string held = preset.OverridesOrientation
                    ? OrientationLabel(preset.Orientation)
                    : string.Empty;
                bool ownLevel = preset.QualityLevelId != Guid.Empty;
                if (!ownSize && (held.Length == 0) && !ownLevel)
                {
                    continue;
                }

                GameResolutionChoice choice = new GameResolutionChoice
                {
                    Key = $"export:{preset.Name}",
                    Width = ownSize ? preset.RenderWidth : project.Width,
                    Height = ownSize ? preset.RenderHeight : project.Height,
                };

                StringBuilder label = new StringBuilder();
                if (choice.Width > 0)
                {
                    _ = label.Append(CultureInfo.InvariantCulture,
                        $"{preset.Name} {choice.Width}x{choice.Height}");
                }
                else
                {
                    _ = label.Append(CultureInfo.InvariantCulture, $"{preset.Name} (panel size)");
                }

                if (held.Length != 0)
                {
                    _ = label.Append(CultureInfo.InvariantCulture, $", {held}");
                    choice.OverridesOrientation = true;
                    choice.Orientation = preset.Orientation;
                }

                if (ownLevel)
                {
                    _ = label.Append(", its quality level");
                    choice.QualityLevelId = preset.QualityLevelId;
                }

                choice.Label = label.ToString();
                outChoices.Add(choice);
            }
        }

        if (previews != null)
        {
            foreach (GamePreviewResolution preset in previews.Presets)
            {
                if ((preset.Width == 0) || (preset.Height == 0))
                {
                    continue;
                }

                outChoices.Add(new GameResolutionChoice
                {
                    Key = $"preset:{preset.Name}",
                    Label = string.Create(CultureInfo.InvariantCulture,
                        $"{preset.Name} {preset.Width}x{preset.Height}"),
                    Width = preset.Width,
                    Height = preset.Height,
                });
            }
        }

        outChoices.Add(new GameResolutionChoice
        {
            Key = PanelKey,
            Label = "Fit to panel",
        });
    }

    /// What the choices were built from: a rebuild only when it changes.
    public static void Signature(List<GameResolutionChoice> choices, ProjectSettings? settings,
        StringBuilder outSignature)
    {
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(outSignature);

        foreach (GameResolutionChoice choice in choices)
        {
            _ = outSignature.Append(CultureInfo.InvariantCulture,
                $"{choice.Key}={choice.Width}x{choice.Height}@{(int)choice.Orientation}:{choice.QualityLevelId};");
        }

        if (settings != null)
        {
            _ = outSignature.Append(CultureInfo.InvariantCulture,
                $"fit={(int)settings.RenderFit};orientation={(int)settings.Orientation}");
        }
    }
}
