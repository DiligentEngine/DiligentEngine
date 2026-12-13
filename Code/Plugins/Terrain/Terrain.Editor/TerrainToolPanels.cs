using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;
using Diligent.GUI;

namespace Terrain;

// The terrain brushes' panels, made of the editor's tool panel kit so they read as one:
// Sculpt's mode (Raise, Lower, Smooth, Flatten), Paint Layers' layer (each its albedo's
// picture, numbered from 1 as the keys are) and its mode (Paint, Erase, Smooth; they were
// letters on the layer row), Cut Holes' mode (Cut, Fill), each with its radius and what else
// it has, and a line of help for its keys. Each provider downcasts the active tool to its
// concrete one (the id matched, the seam's contract) to read and write what the UI-free tool
// cannot expose; the kit asks them again each frame, so the tool's keys show in it.

/// Sculpt's panel.
public sealed class SculptPanelProvider : IViewportToolPanelProvider
{
    public string ToolId => "terrain.sculpt";

    public Node? CreatePanel(IViewportTool tool, in ViewportToolHostContext context)
    {
        if (tool is not TerrainSculptTool t)
        {
            return null;
        }

        ToolPanelBody body = new ToolPanelBody();
        ToolPanelChoice[] modes =
        [
            TerrainToolPanels.Word("Raise", "Push the surface up (1)"),
            TerrainToolPanels.Word("Lower", "Push it down (2)"),
            TerrainToolPanels.Word("Smooth",
                "Even out bumps toward their neighbours (3)"),
            TerrainToolPanels.Word("Flatten",
                "Pull toward the height Ctrl+click picked (4)"),
        ];

        body.AddChoices(string.Empty, modes, () => (int)t.Mode,
            i => t.SetMode((SculptMode)i));
        body.AddSlider("Radius", 0.5, 128.0, 0.5, () => t.Radius,
            v => t.SetRadius((float)v));
        body.AddSlider("Strength", 0.0, 50.0, 0.5, () => t.Strength,
            v => t.SetStrength((float)v));
        body.AddHelp("Drag to sculpt. 1 to 4 pick the mode, Shift+wheel sizes the brush, "
            + "Ctrl+click picks Flatten's height.");
        body.Sync();
        return body;
    }
}

/// Paint Layers' panel.
public sealed class SplatPanelProvider : IViewportToolPanelProvider
{
    public string ToolId => "terrain.splat";

    public Node? CreatePanel(IViewportTool tool, in ViewportToolHostContext context)
    {
        if (tool is not TerrainSplatTool t)
        {
            return null;
        }

        ThumbnailService? thumbs = context.EditorContext?.Thumbnails;
        EditorContext? editorContext = context.EditorContext;
        LayerSet layers = new LayerSet();
        LayerSet.Resolve(context.Scene, layers);
        ToolPanelBody body = new ToolPanelBody();

        // The base, shown and never chosen: it is never painted, erasing reveals it.
        if (layers.Count > 0)
        {
            Guid baseId = layers.BaseId;
            ToolPanelChoice baseShown = new ToolPanelChoice
            {
                Tooltip = "The base layer: "
                    + TerrainToolPanels.AlbedoName(editorContext, baseId)
                    + ". It is never painted; Erase reveals it.",
                Icon = "Editor/Icons/texture.svg",
            };

            if ((thumbs != null) && (baseId != Guid.Empty))
            {
                baseShown.Picture = () => thumbs.Get(baseId);
            }

            body.AddPicture("Base (erase to reveal)", baseShown);
        }

        // The layers, numbered from 1 as their keys are (and the Terrain page names them),
        // each its albedo's picture once there is one. With no terrain resolved, four.
        uint count = (layers.Count > 0) ? layers.Count : 4;
        List<ToolPanelChoice> choices = [];
        for (uint i = 0; i < count; i++)
        {
            Guid albedo = (i < (uint)layers.Ids.Count) ? layers.Ids[(int)i] : Guid.Empty;
            string tooltip;
            if (layers.Count > 0)
            {
                tooltip = $"Layer {i + 1}: "
                    + TerrainToolPanels.AlbedoName(editorContext, albedo);
                if (i < 9)
                {
                    tooltip += $" ({i + 1})";
                }
            }
            else
            {
                tooltip = $"Layer {i + 1}";
            }

            ToolPanelChoice choice = new ToolPanelChoice
            {
                Label = (i + 1).ToString(CultureInfo.InvariantCulture),
                Tooltip = tooltip,
            };

            if ((thumbs != null) && (albedo != Guid.Empty))
            {
                choice.Icon = "Editor/Icons/texture.svg";
                choice.Picture = () => thumbs.Get(albedo);
            }

            choices.Add(choice);
        }

        body.AddChoices("Layer", System.Runtime.InteropServices.CollectionsMarshal
            .AsSpan(choices), () => (int)t.PaletteIndex, i => t.SetPaletteIndex((uint)i));

        ToolPanelChoice[] modes =
        [
            TerrainToolPanels.Word("Paint", "Paint the layer"),
            TerrainToolPanels.Word("Erase",
                "Fade what was painted, revealing the base layer (0)"),
            TerrainToolPanels.Word("Smooth",
                "Feather painted seams without repainting either side (-)"),
        ];

        body.AddChoices("Mode", modes, () => t.IsEraser ? 1 : (t.IsSmooth ? 2 : 0), i =>
        {
            if (i == 0)
            {
                // Back to painting it.
                t.SetPaletteIndex(t.PaletteIndex);
            }
            else if (i == 1)
            {
                t.SetEraser(true);
            }
            else
            {
                t.SetSmooth(true);
            }
        });

        body.AddSlider("Radius", 0.5, 128.0, 0.5, () => t.Radius,
            v => t.SetRadius((float)v));
        body.AddSlider("Strength", 0.0, 1.0, 0.05, () => t.Strength,
            v => t.SetStrength((float)v));

        // Spacing: how close the stamps fall along a stroke, a share of the radius (low and
        // soft blends smoothly; high leaves dabs).
        body.AddSlider("Spacing", 0.05, 1.0, 0.05, () => t.Spacing,
            v => t.SetSpacing((float)v));

        // Airbrush: stamps on a clock while held, building up where the brush rests.
        body.AddCheck("Airbrush", () => t.IsAirbrush, on => t.SetAirbrush(on));
        body.AddHelp("Drag to paint. 1 to 9 pick a layer, 0 erases, the minus key smooths, "
            + "Shift+wheel sizes the brush.");
        body.Sync();
        return body;
    }
}

/// Cut Holes' panel.
public sealed class HolePanelProvider : IViewportToolPanelProvider
{
    public string ToolId => "terrain.hole";

    public Node? CreatePanel(IViewportTool tool, in ViewportToolHostContext context)
    {
        if (tool is not TerrainHoleTool t)
        {
            return null;
        }

        ToolPanelBody body = new ToolPanelBody();
        ToolPanelChoice[] modes =
        [
            TerrainToolPanels.Word("Cut",
                "Cut the surface under the brush: nothing draws, collides, walks or grows "
                + "there (1)"),
            TerrainToolPanels.Word("Fill", "Fill a cut back in (2)"),
        ];

        body.AddChoices(string.Empty, modes, () => (t.Mode == HoleMode.Cut) ? 0 : 1,
            i => t.SetMode((i == 0) ? HoleMode.Cut : HoleMode.Fill));
        body.AddSlider("Radius", 0.5, 128.0, 0.5, () => t.Radius,
            v => t.SetRadius((float)v));
        body.AddHelp("Drag to cut or fill. 1 cuts, 2 fills, Shift+wheel sizes the brush.");
        body.Sync();
        return body;
    }
}

/// The terrain brush panels' registration.
public static class TerrainToolPanels
{
    private static SculptPanelProvider? s_sculpt;
    private static SplatPanelProvider? s_splat;
    private static HolePanelProvider? s_hole;

    /// Registers every brush panel with the global registry; idempotent, first wins per tool
    /// id.
    public static void Register()
    {
        s_sculpt ??= new SculptPanelProvider();
        s_splat ??= new SplatPanelProvider();
        s_hole ??= new HolePanelProvider();
        ViewportToolPanelRegistry.Global.Register(s_sculpt);
        ViewportToolPanelRegistry.Global.Register(s_splat);
        ViewportToolPanelRegistry.Global.Register(s_hole);
    }

    /// Takes the brush panels back (the plugin unloading); Register restores them.
    public static void Unregister()
    {
        if (s_sculpt != null)
        {
            ViewportToolPanelRegistry.Global.Unregister(s_sculpt);
        }

        if (s_splat != null)
        {
            ViewportToolPanelRegistry.Global.Unregister(s_splat);
        }

        if (s_hole != null)
        {
            ViewportToolPanelRegistry.Global.Unregister(s_hole);
        }
    }

    /// A choice by its word.
    public static ToolPanelChoice Word(string label, string tooltip) =>
        new ToolPanelChoice
        {
            Label = label,
            Tooltip = tooltip,
        };

    /// A layer's albedo by its asset's name: at a swatch's size a displacement map picked in
    /// place of its diffuse looks the same, the name tells them apart.
    public static string AlbedoName(EditorContext? context, Guid id)
    {
        if (id == Guid.Empty)
        {
            return "no albedo";
        }

        Diligent.Content.Instance? instance = context?.Project?.SourceDb.GetInstance(id);
        return (instance != null) ? instance.Name : "its albedo is missing";
    }
}
