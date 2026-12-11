using System;
using Diligent.Core;
using Xunit;

using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.Tests;

/// The top of a tree laid out in no GUI, as a SceneRoot is in one: a fixed size (its code's width
/// and height), and the display scale its edges round to.
internal sealed class ScaledRoot : Node
{
    private float m_displayScale = 1.0f;

    protected override float TopPixelScale => m_displayScale;

    /// Device pixels per logical unit: every edge of the tree rounds to that grid.
    public void SetDisplayScale(float scale)
    {
        float was = m_displayScale;
        m_displayScale = CoreMath.Max(scale, 0.01f);
        Scale = new Float2(m_displayScale, m_displayScale);
        if (m_displayScale != was)
        {
            // Every edge rounds to the new grid.
            RequestLayoutTree();
            Invalidate();
        }
    }
}

/// A root that holds what a GUI's root holds for its tree: an element table, an action manager and
/// a mutation queue; and the host's last drawn frame, as a test sets it.
internal sealed class GuiRoot : Node
{
    public ElementTable Table { get; } = new ElementTable();

    public ActionManager Actions { get; } = new ActionManager();

    public MutationQueue Queue { get; } = new MutationQueue();

    public uint LastFrame { get; set; }

    public override ElementTable? ElementTable => Table;

    public override ActionManager? ActionManager => Actions;

    public override MutationQueue? MutationQueue => Queue;

    public override uint LastDrawnFrame => LastFrame;
}

/// A layout bed: a root of a given size (400 x 300 unless told), which the tree under it hangs
/// from.
internal sealed class Bed
{
    public Bed(float width = 400.0f, float height = 300.0f)
    {
        Root.Size = new Float2(width, height);
    }

    public ScaledRoot Root { get; } = new ScaledRoot();

    /// The layout pass; how many containers laid out.
    public uint Layout() => Root.UpdateLayout();
}

/// What the node and layout tests share.
internal static class NodeFixtures
{
    /// doctest's Approx: within a relative epsilon (scaled by 1 plus the larger magnitude).
    public static bool Near(float a, float b, float epsilon = 1.2e-5f) =>
        CoreMath.Abs(a - b)
        < epsilon * (1.0f + CoreMath.Max(CoreMath.Abs(a), CoreMath.Abs(b)));

    /// A new node styled by `style`, the last child of `parent`, which holds it.
    public static Node Box(Node parent, Action<LayoutStyle> style)
    {
        Node node = new Node();
        node.EditLayoutStyle(style);
        parent.AddChild(node);
        return node;
    }

    /// A new unstyled node, the last child of `parent`.
    public static Node Box(Node parent)
    {
        Node node = new Node();
        parent.AddChild(node);
        return node;
    }

    /// A new node `w` by `h` pixels, the last child of `parent`.
    public static Node Fixed(Node parent, float w, float h) => Box(parent, s =>
    {
        s.Width = LayoutLength.Px(w);
        s.Height = LayoutLength.Px(h);
    });

    public static void CheckRect(Node node, float x, float y, float w, float h)
    {
        Assert.True(Near(node.Position.X, x), $"x {node.Position.X}, expected {x}");
        Assert.True(Near(node.Position.Y, y), $"y {node.Position.Y}, expected {y}");
        Assert.True(Near(node.Size.X, w), $"width {node.Size.X}, expected {w}");
        Assert.True(Near(node.Size.Y, h), $"height {node.Size.Y}, expected {h}");
    }
}
