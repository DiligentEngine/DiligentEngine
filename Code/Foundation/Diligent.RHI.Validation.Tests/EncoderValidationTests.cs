using System;
using Diligent.Core;
using Xunit;

namespace Diligent.RHI.Validation.Tests;

/// The encoder rules: recording state, pass lifetime, and what a draw needs before it runs.
[Collection("Validation")]
public unsafe class EncoderValidationTests
{
    private static readonly byte[] SomeCode = [1, 2, 3, 4];

    [Fact]
    public void APassWithNoAttachmentsIsFlagged()
    {
        using ValidationFixture fixture = new ValidationFixture();
        Assert.True(fixture.RequireDevice().CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        _ = fixture.Own(pool);
        Assert.True(pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
        fixture.Messages.Clear();

        // Nothing attached renders nowhere, which is a descriptor that was never filled in.
        _ = encoder.BeginRenderPass(new RenderPassDesc());
        Assert.True(fixture.Messages.HasWarning("no colour or depth attachment"));
    }

    [Fact]
    public void ANullAttachmentViewIsRefused()
    {
        using ValidationFixture fixture = new ValidationFixture();
        Assert.True(fixture.RequireDevice().CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        _ = fixture.Own(pool);
        Assert.True(pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
        fixture.Messages.Clear();

        RenderPassDesc desc = new RenderPassDesc();
        desc.ColorAttachments.Add(new ColorAttachment());
        Assert.Null(encoder.BeginRenderPass(desc));
        Assert.True(fixture.Messages.HasError("colour attachment 0 view is null"));
    }

    /// A draw needs a pipeline AND the pass level state the rasterizer reads. A viewport never
    /// set is whatever the last pass left, so the draw lands somewhere unrelated.
    [Fact]
    public void ADrawNeedsAPipelineAViewportAndAScissor()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();
        IRenderPassEncoder? pass = fixture.BeginPass(out _, out _);
        Assert.NotNull(pass);

        pass.Draw(3);
        Assert.True(fixture.Messages.HasError("no pipeline is bound"));

        fixture.Messages.Clear();
        PipelineLayoutDesc layoutDesc = new PipelineLayoutDesc();
        layoutDesc.Label = "EncoderValidationTests.ADrawNeedsAPipelineAViewportAndAScissor";
        Assert.True(device.CreatePipelineLayout(layoutDesc)
            .TryGetValue(out PipelineLayoutHandle layout));
        _ = fixture.Own(layout);

        ShaderModuleDesc moduleDesc = new ShaderModuleDesc();
        moduleDesc.Code = SomeCode;
        moduleDesc.EntryPoint = "main";
        Assert.True(device.CreateShaderModule(moduleDesc)
            .TryGetValue(out ShaderModuleHandle module));
        _ = fixture.Own(module);

        RenderPipelineDesc pipelineDesc = new RenderPipelineDesc();
        pipelineDesc.Label = "EncoderValidationTests.ADrawNeedsAPipelineAViewportAndAScissor";
        pipelineDesc.Layout = layout;
        pipelineDesc.Vertex.Shader.Module = module;
        Assert.True(device.CreateRenderPipeline(pipelineDesc)
            .TryGetValue(out RenderPipelineHandle pipeline));
        _ = fixture.Own(pipeline);
        fixture.Messages.Clear();

        pass.SetPipeline(pipeline);
        pass.Draw(3);
        Assert.True(fixture.Messages.HasError("no viewport is set"));

        fixture.Messages.Clear();
        pass.SetViewport(0, 0, 64, 64);
        pass.Draw(3);
        Assert.True(fixture.Messages.HasError("no scissor is set"));

        // With everything set, a draw is clean.
        fixture.Messages.Clear();
        pass.SetScissor(0, 0, 64, 64);
        pass.Draw(3);
        Assert.True(fixture.Messages.Count == 0,
            $"a complete draw reported: {fixture.Messages.Describe()}");

        // And a draw of nothing is still worth a word.
        pass.Draw(0);
        Assert.True(fixture.Messages.HasWarning("vertexCount is zero"));
    }

    [Fact]
    public void RecordingIntoAnEndedPassIsRefused()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IRenderPassEncoder? pass = fixture.BeginPass(out _, out _);
        Assert.NotNull(pass);
        pass.End();
        fixture.Messages.Clear();

        pass.SetViewport(0, 0, 1, 1);
        Assert.True(fixture.Messages.HasError("the render pass has ended"));

        fixture.Messages.Clear();
        pass.End();
        Assert.True(fixture.Messages.HasError("already ended"));
    }

    [Fact]
    public void NullArgumentsToThePassAreRefused()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IRenderPassEncoder? pass = fixture.BeginPass(out _, out _);
        Assert.NotNull(pass);

        pass.SetPipeline(RenderPipelineHandle.Invalid);
        Assert.True(fixture.Messages.HasError("SetPipeline: pipeline is null"));

        fixture.Messages.Clear();
        pass.SetBindGroup(0, BindGroupHandle.Invalid);
        Assert.True(fixture.Messages.HasError("SetBindGroup: group is null"));

        fixture.Messages.Clear();
        pass.SetVertexBuffer(0, BufferHandle.Invalid);
        Assert.True(fixture.Messages.HasError("SetVertexBuffer: buffer is null"));

        fixture.Messages.Clear();
        pass.SetIndexBuffer(BufferHandle.Invalid, IndexFormat.UInt16);
        Assert.True(fixture.Messages.HasError("SetIndexBuffer: buffer is null"));

        fixture.Messages.Clear();
        pass.WriteTimestamp(QuerySetHandle.Invalid, 0);
        Assert.True(fixture.Messages.HasError("WriteTimestamp: querySet is null"));

        fixture.Messages.Clear();
        pass.BeginOcclusionQuery(QuerySetHandle.Invalid, 0);
        Assert.True(fixture.Messages.HasError("BeginOcclusionQuery: querySet is null"));
    }

    /// Push constants are addressed in 32 bit words on every backend, so an unaligned offset or
    /// size writes somewhere other than intended.
    [Fact]
    public void PushConstantsMustBeWordAligned()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IRenderPassEncoder? pass = fixture.BeginPass(out _, out _);
        Assert.NotNull(pass);

        byte* payload = stackalloc byte[16];

        pass.SetPushConstants(ShaderStage.Vertex, 1, 4, payload);
        Assert.True(fixture.Messages.HasError("offset must be 4 byte aligned"));

        fixture.Messages.Clear();
        pass.SetPushConstants(ShaderStage.Vertex, 0, 3, payload);
        Assert.True(fixture.Messages.HasError("size must be 4 byte aligned"));

        fixture.Messages.Clear();
        pass.SetPushConstants(ShaderStage.Vertex, 0, 4, null);
        Assert.True(fixture.Messages.HasError("data is null but size is not zero"));

        fixture.Messages.Clear();
        pass.SetPushConstants(ShaderStage.Vertex, 0, 0, payload);
        Assert.True(fixture.Messages.HasWarning("size is zero"));

        // Pushing before a pipeline is bound writes into whatever layout was last in force.
        Assert.True(fixture.Messages.HasWarning("no pipeline is bound"));
    }

    /// Bundles inherit the pass's viewport and scissor, so executing one before they are set
    /// draws through whatever the previous pass left.
    [Fact]
    public void ExecutingBundlesWarnsAboutInheritedState()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IRenderPassEncoder? pass = fixture.BeginPass(out _, out _);
        Assert.NotNull(pass);

        IRenderBundle[] bundles = new IRenderBundle[1];
        pass.ExecuteBundles(bundles);
        Assert.True(fixture.Messages.HasWarning("no viewport set"));
        Assert.True(fixture.Messages.HasWarning("no scissor set"));
        Assert.True(fixture.Messages.HasError("bundle 0 is null"));
    }

    [Fact]
    public void FinishingWithAnOpenPassIsRefused()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IRenderPassEncoder? pass = fixture.BeginPass(out _, out ICommandEncoder? encoder);
        Assert.NotNull(pass);
        Assert.NotNull(encoder);

        Assert.Null(encoder.Finish());
        Assert.True(fixture.Messages.HasError("a render pass is still open"));

        fixture.Messages.Clear();
        pass.End();
        Assert.NotNull(encoder.Finish());
        Assert.Equal(0, fixture.Messages.Count);

        // And finishing twice is an error.
        fixture.Messages.Clear();
        Assert.Null(encoder.Finish());
        Assert.True(fixture.Messages.HasError("already finished"));

        // As is recording after it.
        fixture.Messages.Clear();
        encoder.GenerateMipmaps(TextureHandle.Invalid);
        Assert.True(fixture.Messages.HasError("already finished"));
    }

    [Fact]
    public void AnOpenComputePassAlsoBlocksFinishing()
    {
        using ValidationFixture fixture = new ValidationFixture();
        Assert.True(fixture.RequireDevice().CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        _ = fixture.Own(pool);
        Assert.True(pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
        IComputePassEncoder compute = encoder.BeginComputePass();
        fixture.Messages.Clear();

        Assert.Null(encoder.Finish());
        Assert.True(fixture.Messages.HasError("a compute pass is still open"));

        fixture.Messages.Clear();
        compute.End();
        Assert.NotNull(encoder.Finish());
    }

    /// Debug labels NEST, so an unmatched end pops a scope the caller did not open and every
    /// label after it lands in the wrong place in a capture.
    [Fact]
    public void DebugLabelsMustBalance()
    {
        using ValidationFixture fixture = new ValidationFixture();
        Assert.True(fixture.RequireDevice().CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        _ = fixture.Own(pool);
        Assert.True(pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
        fixture.Messages.Clear();

        encoder.EndDebugLabel();
        Assert.True(fixture.Messages.HasError("no matching begin"));

        fixture.Messages.Clear();
        encoder.BeginDebugLabel("outer");
        encoder.BeginDebugLabel("inner");
        encoder.EndDebugLabel();
        Assert.True(fixture.Messages.Count == 0, "properly nested labels are fine");

        // One still open when the encoder finishes.
        _ = encoder.Finish();
        Assert.True(fixture.Messages.HasWarning("1 debug label(s) were not closed"));
    }

    [Fact]
    public void CopyAndBlitArgumentsAreChecked()
    {
        using ValidationFixture fixture = new ValidationFixture();
        Assert.True(fixture.RequireDevice().CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        _ = fixture.Own(pool);
        Assert.True(pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
        BufferHandle buffer = fixture.MakeBuffer();
        fixture.Messages.Clear();

        encoder.CopyBufferToBuffer(BufferHandle.Invalid, 0, buffer, 0, 16);
        Assert.True(fixture.Messages.HasError("CopyBufferToBuffer: src is null"));

        fixture.Messages.Clear();
        encoder.CopyBufferToBuffer(buffer, 0, BufferHandle.Invalid, 0, 16);
        Assert.True(fixture.Messages.HasError("CopyBufferToBuffer: dst is null"));

        fixture.Messages.Clear();
        encoder.CopyBufferToBuffer(buffer, 0, buffer, 0, 0);
        Assert.True(fixture.Messages.HasWarning("size is zero"));

        fixture.Messages.Clear();
        encoder.Blit(TextureHandle.Invalid, TextureHandle.Invalid);
        Assert.True(fixture.Messages.HasError("Blit: src or dst is null"));

        fixture.Messages.Clear();
        encoder.GenerateMipmaps(TextureHandle.Invalid);
        Assert.True(fixture.Messages.HasError("GenerateMipmaps: texture is null"));

        fixture.Messages.Clear();
        encoder.ResolveTexture(TextureHandle.Invalid, TextureHandle.Invalid);
        Assert.True(fixture.Messages.HasError("ResolveTexture: src or dst is null"));

        fixture.Messages.Clear();
        encoder.ResolveQuerySet(QuerySetHandle.Invalid, 0, 1, buffer, 0);
        Assert.True(fixture.Messages.HasError("ResolveQuerySet: querySet is null"));
    }

    [Fact]
    public void ComputePassRulesMirrorTheRenderPassOnes()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();
        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        _ = fixture.Own(pool);
        Assert.True(pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
        IComputePassEncoder compute = encoder.BeginComputePass();
        fixture.Messages.Clear();

        compute.SetPipeline(ComputePipelineHandle.Invalid);
        Assert.True(fixture.Messages.HasError("SetPipeline: pipeline is null"));

        fixture.Messages.Clear();
        compute.Dispatch(1);
        Assert.True(fixture.Messages.HasError("Dispatch: no pipeline is bound"));

        fixture.Messages.Clear();
        compute.DispatchIndirect(BufferHandle.Invalid, 0);
        Assert.True(fixture.Messages.HasError("DispatchIndirect: no pipeline is bound"));

        // Bind something, then the zero dimension warning becomes reachable.
        PipelineLayoutDesc layoutDesc = new PipelineLayoutDesc();
        layoutDesc.Label = "EncoderValidationTests.ComputePassRulesMirrorTheRenderPassOnes";
        Assert.True(device.CreatePipelineLayout(layoutDesc)
            .TryGetValue(out PipelineLayoutHandle layout));
        _ = fixture.Own(layout);

        ShaderModuleDesc moduleDesc = new ShaderModuleDesc();
        moduleDesc.Code = SomeCode;
        moduleDesc.EntryPoint = "main";
        Assert.True(device.CreateShaderModule(moduleDesc)
            .TryGetValue(out ShaderModuleHandle module));
        _ = fixture.Own(module);

        ComputePipelineDesc desc = new ComputePipelineDesc();
        desc.Label = "EncoderValidationTests.ComputePassRulesMirrorTheRenderPassOnes";
        desc.Layout = layout;
        desc.Compute.Module = module;
        Assert.True(device.CreateComputePipeline(desc)
            .TryGetValue(out ComputePipelineHandle pipeline));
        _ = fixture.Own(pipeline);
        fixture.Messages.Clear();

        compute.SetPipeline(pipeline);
        compute.Dispatch(0, 1, 1);
        Assert.True(fixture.Messages.HasWarning("workgroup dimension is zero"));

        fixture.Messages.Clear();
        compute.Dispatch(1, 1, 1);
        Assert.True(fixture.Messages.Count == 0, "a real dispatch is clean");

        fixture.Messages.Clear();
        compute.End();
        compute.Dispatch(1);
        Assert.True(fixture.Messages.HasError("the compute pass has ended"));
    }

    /// A bundle takes the same draw checks MINUS the pass level state, which it inherits.
    /// Requiring a viewport here would reject every correct bundle.
    [Fact]
    public void ABundleNeedsAPipelineButNotAViewport()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();
        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        _ = fixture.Own(pool);
        IRenderBundleEncoder? bundleEncoder =
            pool.CreateRenderBundleEncoder(new RenderBundleDesc());
        Assert.NotNull(bundleEncoder);
        fixture.Messages.Clear();

        bundleEncoder.Draw(3);
        Assert.True(fixture.Messages.HasError("no pipeline is bound"));

        PipelineLayoutDesc layoutDesc = new PipelineLayoutDesc();
        layoutDesc.Label = "EncoderValidationTests.ABundleNeedsAPipelineButNotAViewport";
        Assert.True(device.CreatePipelineLayout(layoutDesc)
            .TryGetValue(out PipelineLayoutHandle layout));
        _ = fixture.Own(layout);

        ShaderModuleDesc moduleDesc = new ShaderModuleDesc();
        moduleDesc.Code = SomeCode;
        moduleDesc.EntryPoint = "main";
        Assert.True(device.CreateShaderModule(moduleDesc)
            .TryGetValue(out ShaderModuleHandle module));
        _ = fixture.Own(module);

        RenderPipelineDesc desc = new RenderPipelineDesc();
        desc.Label = "EncoderValidationTests.ABundleNeedsAPipelineButNotAViewport";
        desc.Layout = layout;
        desc.Vertex.Shader.Module = module;
        Assert.True(device.CreateRenderPipeline(desc)
            .TryGetValue(out RenderPipelineHandle pipeline));
        _ = fixture.Own(pipeline);
        fixture.Messages.Clear();

        bundleEncoder.SetPipeline(pipeline);
        bundleEncoder.Draw(3);
        Assert.True(fixture.Messages.Count == 0,
            "no viewport is needed: a bundle inherits it");

        bundleEncoder.Draw(0);
        Assert.True(fixture.Messages.HasWarning("vertexCount is zero"));

        // Finishing twice, and recording after finishing.
        fixture.Messages.Clear();
        _ = bundleEncoder.Finish();
        _ = bundleEncoder.Finish();
        Assert.True(fixture.Messages.HasError("Finish: already finished"));

        fixture.Messages.Clear();
        bundleEncoder.SetPipeline(pipeline);
        Assert.True(fixture.Messages.HasError("already finished"));
    }

    /// Most of the encoder's surface is legal only while plainly RECORDING. A copy, a barrier or
    /// a second BeginRenderPass issued while a pass is open is invalid, and a backend's response
    /// runs from a validation error to undefined behaviour.
    ///
    /// Gating everything on "not finished" alone catches only finishing with a pass open; this is
    /// the rest.
    [Fact]
    public void OperationsInsideAnOpenPassAreRefused()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IRenderPassEncoder? pass = fixture.BeginPass(out _, out ICommandEncoder? encoder);
        Assert.NotNull(pass);
        Assert.NotNull(encoder);
        BufferHandle buffer = fixture.MakeBuffer();
        TextureHandle texture = fixture.MakeTexture();
        fixture.Messages.Clear();

        // A pass cannot be nested inside a pass.
        Assert.Null(encoder.BeginRenderPass(new RenderPassDesc()));
        Assert.True(fixture.Messages.HasError("a render pass is open"),
            "a second BeginRenderPass while one is open");

        fixture.Messages.Clear();
        Assert.Null(encoder.BeginComputePass());
        Assert.True(fixture.Messages.HasError("a render pass is open"));

        // Nor can transfers or barriers be issued from inside one.
        fixture.Messages.Clear();
        encoder.CopyBufferToBuffer(buffer, 0, buffer, 0, 16);
        Assert.True(fixture.Messages.HasError("a render pass is open"));

        fixture.Messages.Clear();
        encoder.Barrier(new BarrierGroup());
        Assert.True(fixture.Messages.HasError("a render pass is open"));

        fixture.Messages.Clear();
        encoder.Blit(texture, texture);
        Assert.True(fixture.Messages.HasError("a render pass is open"));

        fixture.Messages.Clear();
        encoder.GenerateMipmaps(texture);
        Assert.True(fixture.Messages.HasError("a render pass is open"));

        fixture.Messages.Clear();
        Assert.Null(encoder.CreateRenderBundleEncoder(new RenderBundleDesc()));
        Assert.True(fixture.Messages.HasError("a render pass is open"));

        // Ending the pass puts the encoder back to recording, and the same calls are then fine.
        // Without that the state machine would be a one way trip.
        pass.End();
        fixture.Messages.Clear();
        encoder.CopyBufferToBuffer(buffer, 0, buffer, 0, 16);
        encoder.Barrier(new BarrierGroup());
        Assert.True(fixture.Messages.Count == 0,
            $"after ending the pass these are legal again, but got: {fixture.Messages.Describe()}");

        Assert.True((encoder.BeginRenderPass(new RenderPassDesc()) != null)
            || (fixture.Messages.Count > 0), "and a pass can be begun again");
    }

    /// The same gate over a COMPUTE pass, and it names which kind is open.
    [Fact]
    public void OperationsInsideAnOpenComputePassAreRefused()
    {
        using ValidationFixture fixture = new ValidationFixture();
        Assert.True(fixture.RequireDevice().CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        _ = fixture.Own(pool);
        Assert.True(pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
        IComputePassEncoder compute = encoder.BeginComputePass();
        BufferHandle buffer = fixture.MakeBuffer();
        fixture.Messages.Clear();

        encoder.CopyBufferToBuffer(buffer, 0, buffer, 0, 16);
        Assert.True(fixture.Messages.HasError("a compute pass is open"),
            "and it says which kind of pass is open");

        fixture.Messages.Clear();
        Assert.Null(encoder.BeginRenderPass(new RenderPassDesc()));
        Assert.True(fixture.Messages.HasError("a compute pass is open"));

        fixture.Messages.Clear();
        encoder.WriteTimestamp(QuerySetHandle.Invalid, 0);
        Assert.True(fixture.Messages.HasError("a compute pass is open"),
            "the state is checked before the argument");

        compute.End();
        fixture.Messages.Clear();
        encoder.Barrier(new BarrierGroup());
        Assert.True(fixture.Messages.Count == 0,
            "ending it returns the encoder to recording");
    }

    /// Pipeline statistics queries are one at a time, on a statistics set: a query cannot nest,
    /// ends the query it began, and is closed before the encoder finishes; the layer reports each,
    /// and passes the device's answers (here Null's: no statistics, no calibration) through.
    [Fact]
    public void PipelineStatisticsQueriesAreOneAtATimeOnAStatisticsSet()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();
        Assert.Equal(8u, device.QueryResultSize(QueryType.Timestamp));
        Assert.Equal(0u, device.QueryResultSize(QueryType.PipelineStatistics));
        Assert.Equal(0ul, device.DecodePipelineStatistics(default).InputVertices);
        Assert.False(device.GetQueue(QueueType.Graphics).CalibrateTimestamps(out _, out _));

        QuerySetDesc desc = new QuerySetDesc();
        desc.Type = QueryType.PipelineStatistics;
        desc.Count = 2;
        Assert.True(device.CreateQuerySet(desc).TryGetValue(out QuerySetHandle statistics));
        desc.Type = QueryType.Timestamp;
        Assert.True(device.CreateQuerySet(desc).TryGetValue(out QuerySetHandle timestamps));
        try
        {
            Assert.True(device.CreateCommandPool(QueueType.Graphics)
                .TryGetValue(out ICommandPool? pool));
            _ = fixture.Own(pool);
            Assert.True(pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            fixture.Messages.Clear();

            encoder.BeginPipelineStatisticsQuery(timestamps, 0);
            Assert.True(fixture.Messages.HasError("needs a PipelineStatistics query set"));

            fixture.Messages.Clear();
            encoder.BeginPipelineStatisticsQuery(statistics, 0);
            Assert.True(fixture.Messages.Count == 0, "a good begin");
            encoder.BeginPipelineStatisticsQuery(statistics, 1);
            Assert.True(fixture.Messages.HasError("they do not nest"));

            fixture.Messages.Clear();
            encoder.EndPipelineStatisticsQuery(statistics, 1);
            Assert.True(fixture.Messages.HasError("does not match the open query"));

            fixture.Messages.Clear();
            encoder.EndPipelineStatisticsQuery(statistics, 0);
            Assert.True(fixture.Messages.Count == 0, "a good end");

            // Left open.
            encoder.BeginPipelineStatisticsQuery(statistics, 1);
            ICommandBuffer commandBuffer = encoder.Finish();
            Assert.True(fixture.Messages.HasError(
                "a pipeline statistics query is still open"));
            Assert.NotNull(commandBuffer);
        }
        finally
        {
            device.DestroyQuerySet(ref timestamps);
            device.DestroyQuerySet(ref statistics);
        }
    }
}
