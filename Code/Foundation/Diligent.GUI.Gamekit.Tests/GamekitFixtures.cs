using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Imaging;
using Diligent.VG.SVG;

namespace Diligent.GUI.Gamekit.Tests;

/// What the gamekit tests share.
internal static class GamekitFixtures
{
    /// A root of a GUI of its own.
    public static SceneRoot NewScene() => new SceneRoot(new GUIContext());

    /// `styles` styling by `css`.
    public static void UseSheet(StyleManager styles, string css)
    {
        ArgumentNullException.ThrowIfNull(styles);

        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css, sheet);
        styles.StyleSheet = sheet;
    }

    public static TimeSpan Seconds(double s) =>
        TimeSpan.FromTicks((long)(s * TimeSpan.TicksPerSecond));

    /// doctest's Approx: within a relative epsilon (scaled by 1 plus the larger magnitude).
    public static bool Near(float a, float b, float epsilon = 1.2e-5f) =>
        MathF.Abs(a - b) < epsilon * (1.0f + MathF.Max(MathF.Abs(a), MathF.Abs(b)));
}

/// A root (400 by 300) holding a stack of its size.
internal class Bed
{
    public Bed()
    {
        Root = GamekitFixtures.NewScene();
        Root.Size = new Float2(400.0f, 300.0f);
        Stack = new ScreenStack
        {
            Size = new Float2(400.0f, 300.0f),
        };

        Root.AddChild(Stack);
    }

    public SceneRoot Root { get; }

    public ScreenStack Stack { get; }

    public EventDispatcher D => Root.EventDispatcher;

    /// The focused widget's id ("" with none).
    public string Focused
    {
        get
        {
            return (D.FocusNode is UIWidget focus) ? focus.Id : string.Empty;
        }
    }

    public void Layout() => Root.UpdateLayout();

    public void Frame() => Root.Context.Update(TimeSpan.Zero);

    public void Escape() => D.InjectKeyDown((uint)KeyCode.Escape);

    /// A screen with a button `id` 80 by 30 at (`x`, 10).
    public static Screen MakeScreen(string id, float x = 10.0f)
    {
        Screen screen = new Screen();
        Button button = new Button
        {
            Id = id,
            Position = new Float2(x, 10.0f),
            Size = new Float2(80.0f, 30.0f),
        };

        screen.AddChild(button);
        return screen;
    }
}

/// A stack under a sheet: screens enter from transparent and leave to it, over 0.4 s.
internal sealed class StyledBed : Bed
{
    public StyledBed()
    {
        GamekitFixtures.UseSheet(Styles,
            "screen { opacity: 1; transition: opacity 0.4s linear; }"
            + "screen:entering { opacity: 0; } screen:leaving { opacity: 0; }");

        Styles.ApplyTree(Root);
    }

    public StyleManager Styles { get; } = new StyleManager();

    /// One frame as a host runs it: the GUI's update, then the style pass.
    public void Frame(double seconds)
    {
        Root.Context.Update(GamekitFixtures.Seconds(seconds));
        Styles.ApplyTree(Root);
    }
}

/// Records the named events a node is told, as "name" or "name:detail".
internal sealed class Log
{
    public List<string> Heard { get; } = [];

    public void Watch(Node node, string name)
    {
        ArgumentNullException.ThrowIfNull(node);

        _ = node.AddNamedListener(name, e =>
        {
            NamedEvent named = (NamedEvent)e;
            string line = named.Name;
            if (named.Detail.Length != 0)
            {
                line += ":" + named.Detail;
            }

            Heard.Add(line);
        });
    }

    public void Watch(Node node, string first, string second)
    {
        Watch(node, first);
        Watch(node, second);
    }

    public void Watch(Node node, string first, string second, string third)
    {
        Watch(node, first);
        Watch(node, second);
        Watch(node, third);
    }
}

/// Documents by path, for PushDocument.
internal sealed class Documents : ResourceProvider
{
    public override ImageData? LoadImage(ReadOnlySpan<char> path) => null;

    public override bool LoadText(ReadOnlySpan<char> path, StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        if (!path.Equals("pause.xml", StringComparison.Ordinal))
        {
            return false;
        }

        _ = outText.Append(
            "<Screen pauses=\"true\" covers=\"true\"><Button id=\"resume\"/>"
            + "<Label id=\"who\" text=\"{{name}}\"/></Screen>");

        return true;
    }

    public override SVGDocument? LoadSvg(ReadOnlySpan<char> path) => null;
}
