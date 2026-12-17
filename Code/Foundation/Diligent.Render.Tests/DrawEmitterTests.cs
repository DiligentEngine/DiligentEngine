using Diligent.RHI;
using Xunit;

namespace Diligent.Render.Tests;

/// Emission with an encoder's DrawEmitState: a run of draws records only what differs from the
/// draw before (the pipeline, each bind group with its dynamic offset, the cut-out push, the
/// streams), a new pipeline sets everything again, and a fresh state starts empty.
public sealed class DrawEmitterTests
{
    private const uint Generation = (1 << 24) | 1;

    [Fact]
    public void ARunOfDrawsRecordsOnlyWhatDiffersFromTheDrawBefore()
    {
        RecordingRenderEncoder encoder = new RecordingRenderEncoder();
        DrawEmitState state = default;
        ResolvedDraw draw = Sphere();
        DrawEmitter.EmitDraw(encoder, draw, ref state);

        // The pipeline, four groups, two vertex streams, the index stream.
        Assert.Equal(8, encoder.BindCount);
        Assert.Equal(1, encoder.DrawCount);

        // The same draw again: nothing to bind.
        DrawEmitter.EmitDraw(encoder, draw, ref state);
        Assert.Equal(8, encoder.BindCount);
        Assert.Equal(2, encoder.DrawCount);

        // Another object of the same material: its draw group's dynamic offset moves, nothing else.
        draw.DrawOffset = 256;
        DrawEmitter.EmitDraw(encoder, draw, ref state);
        Assert.Equal(2, encoder.GroupCounts[1]);
        Assert.Equal(9, encoder.BindCount);

        // Another material on the same pipeline: its group, nothing else.
        draw.MaterialSet = new BindGroupHandle(30, Generation);
        DrawEmitter.EmitDraw(encoder, draw, ref state);
        Assert.Equal(2, encoder.GroupCounts[2]);
        Assert.Equal(10, encoder.BindCount);

        // A cut-out on the same pipeline is pushed once for its threshold.
        draw.AlphaThreshold = 0.5f;
        DrawEmitter.EmitDraw(encoder, draw, ref state);
        DrawEmitter.EmitDraw(encoder, draw, ref state);
        Assert.Equal(1, encoder.PushCount);
        draw.AlphaThreshold = 0.25f;
        DrawEmitter.EmitDraw(encoder, draw, ref state);
        Assert.Equal(2, encoder.PushCount);
        Assert.Equal(7, encoder.DrawCount);
    }

    [Fact]
    public void ANewPipelineSetsEverythingAgainAndANewEncoderStartsEmpty()
    {
        RecordingRenderEncoder encoder = new RecordingRenderEncoder();
        DrawEmitState state = default;
        ResolvedDraw draw = Sphere();
        DrawEmitter.EmitDraw(encoder, draw, ref state);
        Assert.Equal(8, encoder.BindCount);

        // Its layout may differ, so nothing bound under the last pipeline is trusted.
        draw.Pso = new RenderPipelineHandle(2, Generation);
        DrawEmitter.EmitDraw(encoder, draw, ref state);
        Assert.Equal(16, encoder.BindCount);

        // A bundle inherits no bindings: its own state sets them all.
        RecordingRenderEncoder bundle = new RecordingRenderEncoder();
        DrawEmitState bundleState = default;
        DrawEmitter.EmitDraw(bundle, draw, ref bundleState);
        Assert.Equal(8, bundle.BindCount);

        // A draw without a pipeline or an index buffer records nothing and leaves the state alone.
        DrawEmitter.EmitDraw(bundle, new ResolvedDraw(), ref bundleState);
        DrawEmitter.EmitDraw(bundle, draw, ref bundleState);
        Assert.Equal(8, bundle.BindCount);
        Assert.Equal(2, bundle.DrawCount);
    }

    private static ResolvedDraw Sphere() => new ResolvedDraw
    {
        Pso = new RenderPipelineHandle(1, Generation),
        ViewSet = new BindGroupHandle(10, Generation),
        ViewDynamic = true,
        ViewOffset = 256,
        DrawSet = new BindGroupHandle(11, Generation),
        DrawDynamic = true,
        MaterialSet = new BindGroupHandle(12, Generation),
        ClusterSet = new BindGroupHandle(13, Generation),
        VertexBuffer0 = new BufferHandle(20, Generation),
        VertexBuffer1 = new BufferHandle(21, Generation),
        IndexBuffer = new BufferHandle(22, Generation),
        IndexCount = 36,
    };
}
