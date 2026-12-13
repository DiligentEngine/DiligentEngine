using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Editor.App;
using Diligent.Editor.ViewportTools;
using Diligent.GUI;
using Diligent.Scenes;

namespace Terrain;

// The vegetation brushes' panels, made of the editor's tool panel kit, as the terrain's are, so
// the footprint brushes read the same: Paint Vegetation's plane (numbered from 1 as its keys
// are, each naming in its tooltip what grows on it; the chosen plane's growth said under the
// row, where one long "Grows:" line ran on) and its mode (Paint, Erase, Smooth); Paint Props'
// layer (by name) and its mode (Paint, Erase); each with its radius and the rest, and a line of
// help for its keys. Two rows rather than one, because erasing is per plane (per layer): the
// target stays lit whatever the mode.

/// Paint Vegetation's panel.
public sealed class VegetationPaintPanelProvider : IViewportToolPanelProvider
{
    public string ToolId => "vegetation.paint";

    public Node? CreatePanel(IViewportTool tool, in ViewportToolHostContext context)
    {
        // The id matched, so the type is known.
        if (tool is not VegetationPaintTool t)
        {
            return null;
        }

        uint resolved = VegetationToolPanels.PlaneCount(context.Scene);
        uint count = (resolved > 0) ? resolved : 4;

        // What each plane grows; the note below the row asks them again.
        List<string> readers = [];
        VegetationToolPanels.PlaneReaders(context.Scene, count, readers);
        ToolPanelBody body = new ToolPanelBody();

        // The plane, from 1 as its keys are, each saying what grows on it.
        List<ToolPanelChoice> planes = [];
        for (uint i = 0; i < count; i++)
        {
            string tooltip = $"Plane {i + 1}: ";
            tooltip += (readers[(int)i].Length != 0)
                ? $"grows {readers[(int)i]}"
                : "nothing reads it yet";
            if (i < 9)
            {
                tooltip += $" ({i + 1})";
            }

            planes.Add(new ToolPanelChoice
            {
                Label = (i + 1).ToString(CultureInfo.InvariantCulture),
                Tooltip = tooltip,
            });
        }

        body.AddChoices("Plane", CollectionsMarshal.AsSpan(planes), () => (int)t.Plane,
            i => t.SetPlane((uint)i));

        // What a stroke grows: the chosen plane's layers.
        body.AddNote(outText =>
        {
            uint plane = t.Plane;
            if ((plane < (uint)readers.Count) && (readers[(int)plane].Length != 0))
            {
                _ = outText.Append($"Grows {readers[(int)plane]}.");
            }
            else
            {
                _ = outText.Append("No procedural layer reads this plane: a layer with Mask "
                    + "placement names it.");
            }
        });

        ToolPanelChoice[] modes =
        [
            VegetationToolPanels.Word("Paint", "Paint the plane"),
            VegetationToolPanels.Word("Erase", "Clear the plane under the brush (0)"),
            VegetationToolPanels.Word("Smooth", "Feather its edges without repainting (-)"),
        ];

        body.AddChoices("Mode", modes, () => t.IsSmooth ? 2 : (t.IsEraser ? 1 : 0), i =>
        {
            t.SetEraser(i == 1);
            t.SetSmooth(i == 2);
        });

        body.AddSlider("Radius", 0.5, 128.0, 0.5, () => t.Radius,
            v => t.SetRadius((float)v));
        body.AddSlider("Strength", 0.0, 1.0, 0.05, () => t.Strength,
            v => t.SetStrength((float)v));
        body.AddSlider("Spacing", 0.05, 1.0, 0.05, () => t.Spacing,
            v => t.SetSpacing((float)v));
        body.AddCheck("Airbrush", () => t.IsAirbrush, on => t.SetAirbrush(on));
        body.AddHelp("Drag to paint. 1 to 9 pick a plane, 0 erases, the minus key smooths, "
            + "Shift+wheel sizes the brush.");
        body.Sync();
        return body;
    }
}

/// Paint Props' panel.
public sealed class VegetationScatterPanelProvider : IViewportToolPanelProvider
{
    public string ToolId => "vegetation.scatter";

    public Node? CreatePanel(IViewportTool tool, in ViewportToolHostContext context)
    {
        // The id matched, so the type is known.
        if (tool is not VegetationScatterTool t)
        {
            return null;
        }

        ToolPanelBody body = new ToolPanelBody();
        List<ToolPanelChoice> choices = [];
        VegetationToolPanels.LayerChoices(context.Scene, choices);
        if (choices.Count != 0)
        {
            body.AddChoices("Layer", CollectionsMarshal.AsSpan(choices), () => (int)t.Layer,
                i => t.SetLayer((uint)i));
        }
        else
        {
            body.AddHelp("No prop layers here: add one to the Terrain Vegetation component.");
        }

        ToolPanelChoice[] modes =
        [
            VegetationToolPanels.Word("Paint", "Place props"),
            VegetationToolPanels.Word("Erase",
                "Remove the layer's props under the brush (0)"),
        ];

        body.AddChoices("Mode", modes, () => t.IsEraser ? 1 : 0, i => t.SetEraser(i == 1));
        body.AddSlider("Radius", 0.5, 128.0, 0.5, () => t.Radius,
            v => t.SetRadius((float)v));
        body.AddSlider("Density", 0.0, 64.0, 0.05, () => t.Density,
            v => t.SetDensity((float)v));
        body.AddSlider("Strength", 0.0, 1.0, 0.05, () => t.Strength,
            v => t.SetStrength((float)v));
        body.AddSlider("Prop Spacing", 0.0, 8.0, 0.1, () => t.Spacing,
            v => t.SetSpacing((float)v));
        body.AddHelp("Drag to place. Density is props per square metre; prop spacing keeps "
            + "props apart, in their mesh's radii. 1 to 9 pick a layer, 0 erases, Shift+wheel "
            + "sizes the brush.");
        body.Sync();
        return body;
    }
}

/// The vegetation brush panels' registration, and what they read of the scene.
public static class VegetationToolPanels
{
    private static VegetationPaintPanelProvider? s_paint;
    private static VegetationScatterPanelProvider? s_scatter;

    /// Idempotent, first wins per tool id.
    public static void Register()
    {
        s_paint ??= new VegetationPaintPanelProvider();
        ViewportToolPanelRegistry.Global.Register(s_paint);
        s_scatter ??= new VegetationScatterPanelProvider();
        ViewportToolPanelRegistry.Global.Register(s_scatter);
    }

    /// Takes the brush panels back (the plugin unloading); Register restores them.
    public static void Unregister()
    {
        if (s_paint != null)
        {
            ViewportToolPanelRegistry.Global.Unregister(s_paint);
        }

        if (s_scatter != null)
        {
            ViewportToolPanelRegistry.Global.Unregister(s_scatter);
        }
    }

    /// A choice by its word.
    public static ToolPanelChoice Word(string label, string tooltip) =>
        new ToolPanelChoice
        {
            Label = label,
            Tooltip = tooltip,
        };

    /// The plane count of the scene's first resolved vegetation mask (0: none resolved).
    public static uint PlaneCount(Scene? scene)
    {
        TerrainVegetationComponentManager? manager =
            scene?.GetSystem<TerrainVegetationComponentManager>();
        if (manager == null)
        {
            return 0;
        }

        uint planes = 0;
        manager.ForEach((ref TerrainVegetationComponent component, EntityHandle owner) =>
        {
            VegetationMask? mask = component.Mask.Get;
            if ((planes == 0) && (mask != null) && !mask.IsEmpty)
            {
                planes = mask.PlaneCount;
            }
        });

        return planes;
    }

    /// The procedural layers that read each of `planeCount` mask planes ("Grass, Flowers";
    /// empty for none), one string each, appended: the brush paints a plane, and a layer is
    /// what gives the plane meaning.
    public static void PlaneReaders(Scene? scene, uint planeCount, List<string> outReaders)
    {
        ArgumentNullException.ThrowIfNull(outReaders);

        int start = outReaders.Count;
        for (uint i = 0; i < planeCount; i++)
        {
            outReaders.Add(string.Empty);
        }

        TerrainVegetationComponentManager? manager =
            scene?.GetSystem<TerrainVegetationComponentManager>();
        if (manager == null)
        {
            return;
        }

        manager.ForEach((ref TerrainVegetationComponent component, EntityHandle owner) =>
        {
            if (component.ProceduralLayers == null)
            {
                return;
            }

            for (int i = 0; i < component.ProceduralLayers.Count; i++)
            {
                ProceduralVegetationLayer layer = component.ProceduralLayers[i];
                if (((layer.Placement != VegetationPlacement.Mask)
                    && (layer.Placement != VegetationPlacement.SplatTimesMask))
                    || (layer.MaskPlane >= planeCount))
                {
                    continue;
                }

                int at = start + (int)layer.MaskPlane;
                string line = outReaders[at];
                if (line.Length != 0)
                {
                    line += ", ";
                }

                line += (layer.Name.Length == 0) ? $"Procedural layer {i + 1}" : layer.Name;
                outReaders[at] = line;
            }
        });
    }

    /// The prop layers of the scene's first vegetation component that has any, as choices by
    /// name, appended: one whose mesh does not resolve says so (props of it place, but nothing
    /// draws).
    public static void LayerChoices(Scene? scene, List<ToolPanelChoice> outChoices)
    {
        ArgumentNullException.ThrowIfNull(outChoices);

        TerrainVegetationComponentManager? manager =
            scene?.GetSystem<TerrainVegetationComponentManager>();
        if (manager == null)
        {
            return;
        }

        bool taken = false;
        manager.ForEach((ref TerrainVegetationComponent component, EntityHandle owner) =>
        {
            if (taken || (component.PropLayers == null) || (component.PropLayers.Count == 0))
            {
                return;
            }

            taken = true;
            for (int i = 0; i < component.PropLayers.Count; i++)
            {
                PropVegetationLayer layer = component.PropLayers[i];
                string tooltip;
                if (layer.Mesh.Get == null)
                {
                    tooltip = "Its mesh does not resolve: props place, but nothing draws";
                }
                else
                {
                    tooltip = $"Layer {i + 1}";
                    if (i < 9)
                    {
                        tooltip += $" ({i + 1})";
                    }
                }

                outChoices.Add(new ToolPanelChoice
                {
                    Label = (layer.Name.Length == 0) ? $"Prop layer {i + 1}" : layer.Name,
                    Tooltip = tooltip,
                });
            }
        });
    }
}
