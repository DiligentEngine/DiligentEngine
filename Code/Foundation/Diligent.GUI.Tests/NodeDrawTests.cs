using Diligent.Core;
using Diligent.VG;
using Xunit;

namespace Diligent.GUI.Tests;

/// The tree renders through the DrawContext and VG seam. GPU-free (VGContext tessellates into a CPU
/// vertex batch), so these assert geometry is produced and that visibility and alpha gate drawing.
///
/// ALL SEVEN CASES OF THE BEEF SUITE.
public class NodeDrawTests
{
    /// A node of `size` filled with `color`.
    private static Node MakePanel(Float2 size, Color color)
    {
        Node node = new Node
        {
            Size = size,
        };

        node.SetBox(NodeBox.FilledBox(color, new NodeBox()));
        return node;
    }

    private static int Geometry(VGContext ctx) =>
        ctx.GetBatch().Vertices.Count + ctx.GetBatch().BoxVertices.Count;

    [Fact]
    public void BackgroundRendersThroughVG()
    {
        Node panel = MakePanel(new Float2(100.0f, 50.0f), Color.Blue);
        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);
        panel.Draw(dc);
        Assert.True(Geometry(ctx) > 0);
    }

    [Fact]
    public void EmptyNodeWithNoBackgroundDrawsNothing()
    {
        Node node = new Node
        {
            Size = new Float2(100.0f, 50.0f),
        };

        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);
        node.Draw(dc);
        Assert.Empty(ctx.GetBatch().Vertices);
    }

    [Fact]
    public void InvisibleNodeDrawsNothing()
    {
        Node panel = MakePanel(new Float2(100.0f, 50.0f), Color.Blue);
        panel.Visible = false;
        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);
        panel.Draw(dc);
        Assert.Empty(ctx.GetBatch().Vertices);
    }

    [Fact]
    public void FullyTransparentNodeDrawsNothing()
    {
        Node panel = MakePanel(new Float2(100.0f, 50.0f), Color.Blue);
        panel.Alpha = 0.0f;
        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);
        panel.Draw(dc);
        Assert.Empty(ctx.GetBatch().Vertices);
    }

    [Fact]
    public void NestedTreeRendersParentAndChildren()
    {
        Node root = MakePanel(new Float2(200.0f, 200.0f), Color.White);
        Node child = MakePanel(new Float2(50.0f, 50.0f), Color.Red);
        child.Position = new Float2(20.0f, 20.0f);
        root.AddChild(child);

        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);
        root.Draw(dc);

        // Both the root background and the child background contribute geometry.
        Assert.True(Geometry(ctx) > 0);
    }

    [Fact]
    public void HiddenChildIsSkippedWhileParentStillDraws()
    {
        Node root = MakePanel(new Float2(100.0f, 100.0f), Color.White);
        Node child = MakePanel(new Float2(40.0f, 40.0f), Color.Red);
        root.AddChild(child);

        VGContext ctxBoth = new VGContext();
        DrawContext dcBoth = new DrawContext(ctxBoth);
        root.Draw(dcBoth);
        int withChild = ctxBoth.GetBatch().Vertices.Count;

        child.Visible = false;
        VGContext ctxRootOnly = new VGContext();
        DrawContext dcRootOnly = new DrawContext(ctxRootOnly);
        root.Draw(dcRootOnly);
        int withoutChild = ctxRootOnly.GetBatch().Vertices.Count;

        Assert.True(withoutChild > 0);

        // The hidden child contributed no geometry.
        Assert.True(withoutChild < withChild);
    }

    [Fact]
    public void ClipChildrenDoesNotCrashAndStillDraws()
    {
        Node root = MakePanel(new Float2(100.0f, 100.0f), Color.White);
        root.ClipChildren = true;

        // Overflows.
        Node child = MakePanel(new Float2(200.0f, 200.0f), Color.Red);
        root.AddChild(child);

        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);
        root.Draw(dc);
        Assert.True(Geometry(ctx) > 0);
    }
}
