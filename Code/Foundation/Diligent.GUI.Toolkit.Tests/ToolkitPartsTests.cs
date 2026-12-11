using System;
using System.Globalization;
using Xunit;
using static Diligent.GUI.ToolkitTests.ToolkitFixtures;

namespace Diligent.GUI.ToolkitTests;

/// The toolkit's sheet reaches the parts its widgets draw: a sheet styles a widget's `tag::part`
/// only for the parts its CollectStyleParts names, and the ruler, the dopesheet, the curve view,
/// the graph view, the gradient strip and a property's preview named none, so each drew its colours
/// from code whatever the theme said.
public class ToolkitPartsTests
{
    [Fact]
    public void TheSheetReachesEveryPartTheTimelineCurveGraphAndGradientViewsDraw()
    {
        SceneRoot root = NewRoot(800.0f, 600.0f);
        TimeRuler ruler = new TimeRuler();
        Dopesheet sheet = new Dopesheet();
        CurveView curves = new CurveView();
        GraphView graph = new GraphView();
        GradientView gradient = new GradientView();
        PropertyValuePreview preview = new PropertyValuePreview();
        Node[] nodes = [ruler, sheet, curves, graph, gradient, preview];
        foreach (Node node in nodes)
        {
            root.AddChild(node);
        }

        StyleManager styles = new StyleManager();
        StyleSheet css = new StyleSheet();

        // Its tokens under it, as an application puts them.
        string theme = string.Create(
            CultureInfo.InvariantCulture,
            $"{Theme.DefaultThemeCSS}\n{Toolkit.ToolkitSheetCSS()}");
        CSSParser.Parse(theme, css);
        styles.UserAgentSheet = css;
        styles.ApplyTree(root);

        Assert.True(Styled(ruler, "tick", "marker", "marker-chosen", "playhead"));
        Assert.True(
            Styled(
                sheet,
                "labels",
                "separator",
                "key",
                "summary",
                "selected",
                "playhead",
                "selection-box"));
        Assert.True(Styled(curves, "grid", "selected", "playhead", "selection-box"));
        Assert.True(
            Styled(
                graph,
                "grid",
                "grid-major",
                "node-link",
                "link-selected",
                "link-highlight",
                "link-drag",
                "link-refused",
                "selection-box"));
        Assert.NotNull(gradient.Strip);
        Assert.True(Styled(gradient.Strip, "selected"));
        Assert.True(Styled(preview, "curve"));
    }

    private static bool Styled(UINode widget, params string[] parts)
    {
        bool all = true;
        foreach (string part in parts)
        {
            bool has = widget.GetPartStyle(part).HasBackground;
            if (!has)
            {
                Console.WriteLine($"not styled: {part}");
            }

            all = all && has;
        }

        return all;
    }
}
