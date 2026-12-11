using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI.Tests;

/// What the scene, dispatcher, popup and style-engine suites share.
///
/// NO RELEASE, AND NO CONTEXT RELEASE EITHER. The Beef's NewScene made a GUIContext, handed it to
/// the root, and released its own reference because the root's kept it; the collector does both,
/// so the suites lose the `defer root.ReleaseRef()` that followed every call.
public static class SceneFixtures
{
    /// What the probes drew, in order. DrawRoot clears it.
    public static List<string> DrawLog { get; } = [];

    /// A root of a GUI of its own, `width` by `height`, unsized for 0 by 0.
    public static SceneRoot NewScene(float width = 0.0f, float height = 0.0f)
    {
        SceneRoot root = new SceneRoot(new GUIContext());
        if ((width > 0.0f) || (height > 0.0f))
        {
            root.Size = new Float2(width, height);
        }

        return root;
    }

    /// A new node at `x`, `y`, `w` by `h`; the last child of `parent` when one is given.
    public static Node NewNode(float x, float y, float w, float h, Node? parent = null)
    {
        Node node = new Node
        {
            Size = new Float2(w, h),
            Position = new Float2(x, y),
        };

        parent?.AddChild(node);
        return node;
    }

    /// A new widget at `x`, `y`, `w` by `h` with the id `id`, the last child of `parent`.
    public static UIWidget NewWidget(Node? parent, float x, float y, float w, float h,
        ReadOnlySpan<char> id = default)
    {
        UIWidget widget = new UIWidget
        {
            Position = new Float2(x, y),
            Size = new Float2(w, h),
        };

        if (id.Length != 0)
        {
            widget.Id = id.ToString();
        }

        parent?.AddChild(widget);
        return widget;
    }

    /// A new probe `name` at `at`, of `size`, the last child of `parent` when one is given.
    public static Probe NewProbe(Node? parent, ReadOnlySpan<char> name, Float2 at, Float2 size)
    {
        Probe probe = new Probe(name)
        {
            Position = at,
            Size = size,
        };

        parent?.AddChild(probe);
        return probe;
    }

    /// Options for a popup placed against the point `point`, of `kind`.
    public static PopupOptions At(Float2 point, PopupKind kind = PopupKind.Auto) =>
        new PopupOptions
        {
            Kind = kind,
            AnchorRect = new Rect(point.X, point.Y, 0.0f, 0.0f),
            HasAnchorRect = true,
        };

    /// A press and its release at `at`.
    public static void Click(EventDispatcher d, Float2 at)
    {
        ArgumentNullException.ThrowIfNull(d);

        d.InjectMouseDown(at, MouseButton.Left);
        d.InjectMouseUp(at, MouseButton.Left);
    }

    /// Draws `root` as Draw does, with no frame counted, the draw log cleared first.
    public static void DrawRoot(SceneRoot root)
    {
        ArgumentNullException.ThrowIfNull(root);

        DrawLog.Clear();
        root.Draw(new DrawContext(new VGContext()));
    }

    /// One frame of the GUI's clock, 16 ms, by ticks.
    public static TimeSpan Frame => Seconds(0.016);

    public static TimeSpan Seconds(double s) =>
        new TimeSpan((long)(s * TimeSpan.TicksPerSecond));
}

/// A widget that records that it drew, by its name, in SceneFixtures.DrawLog.
public partial class Probe : UIWidget
{
    private readonly string m_name;

    public Probe(ReadOnlySpan<char> name) => m_name = name.ToString();

    public override void OnDraw(DrawContext ctx, Rect localBounds) =>
        SceneFixtures.DrawLog.Add(m_name);
}
