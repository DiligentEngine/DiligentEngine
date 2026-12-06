using System;
using System.Collections.Generic;
using System.Text;
using Diligent.RHI;
using Xunit;

namespace Diligent.RenderGraph.Tests;

/// What validation finds in a graph, and what it leaves alone.
public class RGValidationTests
{
    private static bool HasError(List<ValidationMessage> messages)
    {
        foreach (ValidationMessage message in messages)
        {
            if (message.Severity == ValidationSeverity.Error)
            {
                return true;
            }
        }

        return false;
    }

    private static bool Mentions(List<ValidationMessage> messages, string fragment)
    {
        foreach (ValidationMessage message in messages)
        {
            if (message.Message.Contains(fragment, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// Reading a transient NOTHING has written is an error: the pass will sample whatever was in
    /// the pooled texture.
    [Fact]
    public void AnUninitialisedReadIsAnError()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle never = graph.CreateTransient("NeverWritten",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));

        _ = graph.AddRenderPass("Reader", builder =>
        {
            _ = builder.ReadTexture(never);
            _ = builder.NeverCull();
        });

        List<ValidationMessage> messages = [];
        GraphValidator.Validate(graph, messages);

        Assert.True(HasError(messages));
        Assert.True(Mentions(messages, "NeverWritten"));
    }

    /// An IMPORTED or PERSISTENT resource was filled in by whoever owns it, which is what those
    /// lifetimes mean, so reading one is not a finding.
    [Fact]
    public void ReadingAnImportedResourceIsFine()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle imported = graph.ImportTarget("Imported", TextureHandle.Invalid,
            TextureViewHandle.Invalid);
        RGHandle persistent = graph.RegisterPersistent("History", TextureHandle.Invalid,
            TextureViewHandle.Invalid);

        _ = graph.AddRenderPass("Reader", builder =>
        {
            _ = builder.ReadTexture(imported);
            _ = builder.ReadTexture(persistent);
            _ = builder.NeverCull();
            _ = builder.SetExecute(encoder => { });
        });

        List<ValidationMessage> messages = [];
        GraphValidator.Validate(graph, messages);

        Assert.False(HasError(messages));
    }

    /// A pass written EARLIER in the frame counts, which is what makes this an ordering check
    /// rather than a set membership one.
    [Fact]
    public void AWriteEarlierInTheFrameCounts()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle color = graph.CreateTransient("Color",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));

        _ = graph.AddRenderPass("Writer", builder =>
        {
            _ = builder.SetColorTarget(0, color, LoadOp.Clear, StoreOp.Store);
            _ = builder.SetExecute(encoder => { });
        });
        _ = graph.AddRenderPass("Reader", builder =>
        {
            _ = builder.ReadTexture(color);
            _ = builder.NeverCull();
            _ = builder.SetExecute(encoder => { });
        });

        List<ValidationMessage> messages = [];
        GraphValidator.Validate(graph, messages);

        Assert.False(HasError(messages));
    }

    /// A pass with no body records nothing, which is a warning rather than an error: it draws the
    /// right thing, namely nothing.
    [Fact]
    public void AnEmptyPassIsAWarning()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);

        _ = graph.AddRenderPass("Empty", builder => builder.NeverCull());

        List<ValidationMessage> messages = [];
        GraphValidator.Validate(graph, messages);

        Assert.False(HasError(messages));
        Assert.True(Mentions(messages, "no execute callback"));
    }

    /// A BUNDLE pass has a body too, so it is not empty.
    [Fact]
    public void ABundlePassIsNotEmpty()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);

        _ = graph.AddRenderPass("Bundles", builder =>
        {
            _ = builder.NeverCull();
            _ = builder.SetBundleExecute((encoder, bundles) => { });
        });

        List<ValidationMessage> messages = [];
        GraphValidator.Validate(graph, messages);

        Assert.False(Mentions(messages, "no execute callback"));
    }

    /// A resource written twice with NO READ in between: the first write was thrown away.
    [Fact]
    public void ARedundantWriteIsAWarning()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle color = graph.CreateTransient("Color",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));

        _ = graph.AddRenderPass("First", builder =>
        {
            _ = builder.SetColorTarget(0, color, LoadOp.Clear, StoreOp.Store);
            _ = builder.SetExecute(encoder => { });
        });
        _ = graph.AddRenderPass("Second", builder =>
        {
            _ = builder.SetColorTarget(0, color, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
            _ = builder.SetExecute(encoder => { });
        });

        List<ValidationMessage> messages = [];
        GraphValidator.Validate(graph, messages);

        Assert.True(Mentions(messages, "already written"));
        Assert.False(HasError(messages), "wasteful rather than wrong");
    }

    /// A read between the two writes CONSUMES the first, so it was not wasted.
    [Fact]
    public void AReadBetweenTwoWritesIsNoFinding()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle color = graph.CreateTransient("Color",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));
        RGHandle other = graph.CreateTransient("Other",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));

        _ = graph.AddRenderPass("Write", builder =>
        {
            _ = builder.SetColorTarget(0, color, LoadOp.Clear, StoreOp.Store);
            _ = builder.SetExecute(encoder => { });
        });
        _ = graph.AddRenderPass("Read", builder =>
        {
            _ = builder.ReadTexture(color);
            _ = builder.SetColorTarget(0, other, LoadOp.Clear, StoreOp.Store);
            _ = builder.SetExecute(encoder => { });
        });
        _ = graph.AddRenderPass("WriteAgain", builder =>
        {
            _ = builder.SetColorTarget(0, color, LoadOp.Clear, StoreOp.Store);
            _ = builder.NeverCull();
            _ = builder.SetExecute(encoder => { });
        });

        List<ValidationMessage> messages = [];
        GraphValidator.Validate(graph, messages);

        Assert.False(Mentions(messages, "already written"));
    }

    [Fact]
    public void ACleanGraphHasNothingToSay()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle color = graph.CreateTransient("Color",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));
        RGHandle output = graph.ImportTarget("Output", TextureHandle.Invalid,
            TextureViewHandle.Invalid, ResourceState.Present);

        _ = graph.AddRenderPass("Scene", builder =>
        {
            _ = builder.SetColorTarget(0, color, LoadOp.Clear, StoreOp.Store);
            _ = builder.SetExecute(encoder => { });
        });
        _ = graph.AddRenderPass("Present", builder =>
        {
            _ = builder.ReadTexture(color);
            _ = builder.SetColorTarget(0, output, LoadOp.Clear, StoreOp.Store);
            _ = builder.SetExecute(encoder => { });
        });

        List<ValidationMessage> messages = [];
        GraphValidator.Validate(graph, messages);

        Assert.Empty(messages);
    }

    [Fact]
    public void TheReportSaysWhenThereIsNothingToReport()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);

        StringBuilder report = new StringBuilder();
        GraphValidator.ValidateToString(graph, report);
        Assert.Contains("OK (no issues)", report.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheReportListsWhatItFound()
    {
        using RenderGraph graph = new RenderGraph(null);
        graph.BeginFrame(0);
        RGHandle never = graph.CreateTransient("NeverWritten",
            new RGTextureDesc(TextureFormat.RGBA8Unorm));

        _ = graph.AddRenderPass("Reader", builder =>
        {
            _ = builder.ReadTexture(never);
            _ = builder.NeverCull();
        });

        StringBuilder report = new StringBuilder();
        GraphValidator.ValidateToString(graph, report);
        string text = report.ToString();

        Assert.Contains("issue(s)", text, StringComparison.Ordinal);
        Assert.Contains("[ERROR]", text, StringComparison.Ordinal);
        Assert.Contains("[WARNING]", text, StringComparison.Ordinal);
        Assert.Contains("NeverWritten", text, StringComparison.Ordinal);
    }
}
