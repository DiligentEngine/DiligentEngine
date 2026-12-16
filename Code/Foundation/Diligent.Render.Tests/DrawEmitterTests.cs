using Diligent.RHI;
using Xunit;

namespace Diligent.Render.Tests;

/// What emission sets between draws: only what differs from the last one on the same encoder.
public sealed class DrawEmitterTests
{
    /// A draw like the last sets nothing again, and is still drawn.
    [Fact]
    public void ADrawLikeTheLastSetsNothingAgain()
    {
        RecordingRenderEncoder recorder = new RecordingRenderEncoder();
        DrawEmitState state = default;
        ResolvedDraw draw = CompleteDraw();

        DrawEmitter.EmitDraw(recorder, draw, ref state);
        DrawEmitter.EmitDraw(recorder, draw, ref state);

        Assert.Equal(2, recorder.DrawCount);
        Assert.Equal(1, recorder.PipelineCount);
        Assert.Equal(4, recorder.BindGroupCount);
        Assert.Equal(1, recorder.PushConstantCount);
        Assert.Equal(2, recorder.VertexBufferCount);
        Assert.Equal(1, recorder.IndexBufferCount);
    }

    /// Another material binds its own group and no other.
    [Fact]
    public void AnotherMaterialBindsOnlyItsGroup()
    {
        ResolvedDraw next = CompleteDraw();
        next.MaterialSet = new BindGroupHandle(30, 1);

        RecordingRenderEncoder recorder = EmitAfterFirst(next);

        Assert.Equal(1, recorder.PipelineCount);
        Assert.Equal(5, recorder.BindGroupCount);
    }

    /// The same group at another dynamic offset is ANOTHER binding.
    [Fact]
    public void AnotherDynamicOffsetBindsTheGroupAgain()
    {
        ResolvedDraw next = CompleteDraw();
        next.DrawOffset += 256;

        Assert.Equal(5, EmitAfterFirst(next).BindGroupCount);
    }

    /// A group bound with an offset and one bound without are different bindings, even at the same
    /// handle.
    [Fact]
    public void AGroupLosingItsDynamicOffsetIsBoundAgain()
    {
        ResolvedDraw next = CompleteDraw();
        next.DrawDynamic = false;

        Assert.Equal(5, EmitAfterFirst(next).BindGroupCount);
    }

    /// A handle's slot is reused under a new generation, which is another resource.
    [Fact]
    public void AReusedSlotIsAnotherGroup()
    {
        ResolvedDraw next = CompleteDraw();
        next.MaterialSet = new BindGroupHandle(next.MaterialSet.Index, 2);

        Assert.Equal(5, EmitAfterFirst(next).BindGroupCount);
    }

    /// Another pipeline may have another layout, so everything is set again under it.
    [Fact]
    public void AnotherPipelineSetsEverythingAgain()
    {
        ResolvedDraw next = CompleteDraw();
        next.Pso = new RenderPipelineHandle(20, 1);

        RecordingRenderEncoder recorder = EmitAfterFirst(next);

        Assert.Equal(2, recorder.PipelineCount);
        Assert.Equal(8, recorder.BindGroupCount);
        Assert.Equal(2, recorder.PushConstantCount);
        Assert.Equal(4, recorder.VertexBufferCount);
        Assert.Equal(2, recorder.IndexBufferCount);
    }

    /// Buffers are told apart by their offsets and the index format too.
    [Fact]
    public void AnotherOffsetOrFormatSetsTheBufferAgain()
    {
        ResolvedDraw vertex = CompleteDraw();
        vertex.VertexOffset1 += 64;
        Assert.Equal(3, EmitAfterFirst(vertex).VertexBufferCount);

        ResolvedDraw index = CompleteDraw();
        index.IndexOffset += 64;
        Assert.Equal(2, EmitAfterFirst(index).IndexBufferCount);

        ResolvedDraw format = CompleteDraw();
        format.IndexFormat = IndexFormat.UInt16;
        Assert.Equal(2, EmitAfterFirst(format).IndexBufferCount);
    }

    [Fact]
    public void AnotherThresholdIsPushed()
    {
        ResolvedDraw next = CompleteDraw();
        next.AlphaThreshold = 0.25f;

        Assert.Equal(2, EmitAfterFirst(next).PushConstantCount);
    }

    /// A skipped draw sets nothing, so it does not count as the last one.
    [Fact]
    public void ASkippedDrawLeavesTheStateAlone()
    {
        RecordingRenderEncoder recorder = new RecordingRenderEncoder();
        DrawEmitState state = default;
        ResolvedDraw skipped = CompleteDraw();
        skipped.Pso = new RenderPipelineHandle(20, 1);
        skipped.IndexBuffer = BufferHandle.Invalid;

        DrawEmitter.EmitDraw(recorder, CompleteDraw(), ref state);
        DrawEmitter.EmitDraw(recorder, skipped, ref state);
        DrawEmitter.EmitDraw(recorder, CompleteDraw(), ref state);

        Assert.Equal(2, recorder.DrawCount);
        Assert.Equal(1, recorder.PipelineCount);
        Assert.Equal(4, recorder.BindGroupCount);
    }

    private static RecordingRenderEncoder EmitAfterFirst(in ResolvedDraw next)
    {
        RecordingRenderEncoder recorder = new RecordingRenderEncoder();
        DrawEmitState state = default;
        DrawEmitter.EmitDraw(recorder, CompleteDraw(), ref state);
        DrawEmitter.EmitDraw(recorder, next, ref state);
        Assert.Equal(2, recorder.DrawCount);
        return recorder;
    }

    /// A draw with every binding set.
    private static ResolvedDraw CompleteDraw() => new ResolvedDraw
    {
        Pso = new RenderPipelineHandle(1, 1),
        ViewSet = new BindGroupHandle(2, 1),
        ViewDynamic = true,
        ViewOffset = 256,
        DrawSet = new BindGroupHandle(3, 1),
        DrawDynamic = true,
        DrawOffset = 512,
        MaterialSet = new BindGroupHandle(4, 1),
        ClusterSet = new BindGroupHandle(5, 1),
        AlphaThreshold = 0.5f,
        VertexBuffer0 = new BufferHandle(6, 1),
        VertexBuffer1 = new BufferHandle(7, 1),
        IndexBuffer = new BufferHandle(8, 1),
        IndexCount = 3,
    };
}
