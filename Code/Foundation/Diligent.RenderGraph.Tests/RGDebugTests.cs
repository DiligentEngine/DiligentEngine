using System.Text;
using Diligent.RHI;
using Xunit;

namespace Diligent.RenderGraph.Tests;

/// Turning a graph into something a person can read.
public class RGDebugTests
{
    /// A small graph: one pass writing, one reading, one that nothing consumes.
    private static void BuildGraph(RenderGraph graph)
    {
        graph.BeginFrame(0);
        RGHandle color = graph.CreateTransient("SceneColor",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));
        RGHandle output = graph.ImportTarget("Backbuffer", TextureHandle.Invalid,
            TextureViewHandle.Invalid, ResourceState.Present);
        RGHandle orphaned = graph.CreateTransient("Orphaned",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));

        _ = graph.AddRenderPass("Scene",
            builder => builder.SetColorTarget(0, color, LoadOp.Clear, StoreOp.Store));
        _ = graph.AddRenderPass("Present", builder =>
        {
            _ = builder.ReadTexture(color);
            _ = builder.SetColorTarget(0, output, LoadOp.Clear, StoreOp.Store);
        });
        _ = graph.AddComputePass("Wasted", builder => builder.WriteStorage(orphaned));

        _ = graph.Compile();
    }

    [Fact]
    public void TheDotOutputIsWellFormed()
    {
        using RenderGraph graph = new RenderGraph(null);
        BuildGraph(graph);

        StringBuilder dot = new StringBuilder();
        GraphDebug.ExportDOT(graph, dot);
        string text = dot.ToString();

        Assert.StartsWith("digraph RenderGraph {", text, System.StringComparison.Ordinal);
        Assert.EndsWith("}\n", text, System.StringComparison.Ordinal);
        Assert.Contains("rankdir=LR;", text, System.StringComparison.Ordinal);
        Assert.Contains("Scene", text, System.StringComparison.Ordinal);
        Assert.Contains("SceneColor", text, System.StringComparison.Ordinal);
        Assert.Contains("(imported)", text, System.StringComparison.Ordinal);
        Assert.Contains("->", text, System.StringComparison.Ordinal);
    }

    /// A CULLED pass is drawn dashed and grey, so a pass that vanished and the reason are both on
    /// the page.
    [Fact]
    public void CulledPassesAreDrawnDashed()
    {
        using RenderGraph graph = new RenderGraph(null);
        BuildGraph(graph);

        StringBuilder dot = new StringBuilder();
        GraphDebug.ExportDOT(graph, dot);
        string text = dot.ToString();

        Assert.Contains("style=dashed", text, System.StringComparison.Ordinal);
        Assert.Contains("fontcolor=\"gray\"", text, System.StringComparison.Ordinal);
    }

    [Fact]
    public void TheSummaryCountsEverything()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.SetOutputSize(1280, 720);
        BuildGraph(graph);

        StringBuilder summary = new StringBuilder();
        GraphDebug.ExportSummary(graph, summary);
        string text = summary.ToString();

        Assert.Contains("=== Render Graph Summary ===", text, System.StringComparison.Ordinal);
        Assert.Contains("Passes:", text, System.StringComparison.Ordinal);
        Assert.Contains("culled", text, System.StringComparison.Ordinal);
        Assert.Contains("transient", text, System.StringComparison.Ordinal);
        Assert.Contains("imported", text, System.StringComparison.Ordinal);
        Assert.Contains("1280x720", text, System.StringComparison.Ordinal);
        Assert.Contains("Execution order:", text, System.StringComparison.Ordinal);
        Assert.Contains("[Render] Scene", text, System.StringComparison.Ordinal);
    }

    /// A graph that has not been compiled has no order to print, and says the rest anyway.
    [Fact]
    public void AnUncompiledGraphStillSummarises()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        _ = graph.CreateTransient("Color", new RGTextureDesc(TextureFormat.RGBA8Unorm));

        StringBuilder summary = new StringBuilder();
        GraphDebug.ExportSummary(graph, summary);
        string text = summary.ToString();

        Assert.Contains("Passes: 0 active", text, System.StringComparison.Ordinal);
        Assert.DoesNotContain("Execution order:", text, System.StringComparison.Ordinal);
    }
}
