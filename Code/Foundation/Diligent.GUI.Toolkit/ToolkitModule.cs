namespace Diligent.GUI;

// GUI.Toolkit: editor widgets: tool and status bars, the property grid, colour, curves, gradients,
// the timeline, node graphs, the breadcrumb bar. Docking is not here (GUI.Docking), nor the code
// editor (GUI.Code).
//
// ToolkitSheet.cs: the default sheet, over the theme's tokens. ToolBar.cs: tool bars over the
// command model. StatusBar.cs: status bars of registered items and messages. PropertySource.cs:
// what a property grid reads and edits through. PropertyBag.cs: a source of its own values in
// memory. PropertyEditor.cs: a grid's editors and how it chooses them. PropertyEditors.cs: the
// editors of bools, numbers, text, enums and flags. PropertyGrid.cs and PropertyGrid.Rows.cs: the
// grid of a source's properties. ReflectedSource.cs with .Rows and .Values: the GUI's reflection as
// a property source. TimeAxis.cs: one time axis and its ruler. TimelineSource.cs: what a dopesheet
// reads and edits through. CurveSource.cs: what a curve view reads and edits through. CurveView.cs:
// a source's curves on one canvas. GradientView.cs: a gradient's stops, edited as a value.
// Dopesheet.cs: a timeline's channels as rows of keys. CurveEditors.cs: the grid's curve and
// gradient editors, and the defaults. GraphSource.cs: what a graph view reads and edits through.
// GraphNodePicker.cs: the kinds of node a graph view adds, with a search. GraphView.cs with .Parts,
// .Input and .Draw: a graph source's nodes on a canvas. BreadcrumbBar.cs: where a view is, as
// segments to navigate by. Its widgets' reflection is their [GuiReflect] and [GuiProperty]
// attributes: the elements markup places, their sources given in code.

public static partial class Toolkit
{
    private static bool s_toolkitElementsRegistered;

    /// Registers the toolkit's element types (ElementTypes.Register), once: a host calls it at
    /// start-up beside RegisterGuiElements, so markup and scripts can make them.
    public static void RegisterToolkitElements()
    {
        if (s_toolkitElementsRegistered)
        {
            return;
        }

        s_toolkitElementsRegistered = true;
        ElementTypes.Register(ToolButton.StaticGuiType);
        ElementTypes.Register(ToolMenuButton.StaticGuiType);
        ElementTypes.Register(ToolBar.StaticGuiType);
        ElementTypes.Register(StatusItem.StaticGuiType);
        ElementTypes.Register(StatusBar.StaticGuiType);
        ElementTypes.Register(PropertyGrid.StaticGuiType);
        ElementTypes.Register(TimeRuler.StaticGuiType);
        ElementTypes.Register(CurveView.StaticGuiType);
        ElementTypes.Register(GradientView.StaticGuiType);
        ElementTypes.Register(Dopesheet.StaticGuiType);
        ElementTypes.Register(GraphView.StaticGuiType);
        ElementTypes.Register(BreadcrumbBar.StaticGuiType);
    }
}
