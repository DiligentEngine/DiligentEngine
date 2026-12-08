using Diligent.Materials;
using Diligent.Shaders;
using Xunit;

namespace Diligent.Render.Tests;

/// Motion vectors: the forward pipeline asks for its NO_MOTION variant when nothing in the view
/// reads them (no TAA, temporal SSR or SSGI), and always in the colour only transparent pass,
/// which writes none; the G-buffer pass of a view with a temporal effect keeps them.
public sealed class MotionTests
{
    private static bool NoMotion(Material? material, bool needsMotion)
    {
        RenderRecordContext context = new RenderRecordContext
        {
            NeedsMotion = needsMotion,
        };

        MeshRenderData item = new MeshRenderData
        {
            Material = material,
        };

        PipelineConfig config = MeshRenderer.ConfigFor(item, material, context);
        return config.ShaderFlags.HasFlag(ShaderFlags.NoMotion);
    }

    [Fact]
    public void TheForwardPipelineWritesMotionOnlyForAViewThatReadsIt()
    {
        Material opaque = MaterialPresets.CreatePbr("opaque");
        Material masked = MaterialPresets.CreatePbr("masked");
        masked.Pipeline.BlendMode = BlendMode.Masked;
        Material blended = MaterialPresets.CreatePbr("blended");
        blended.Pipeline.BlendMode = BlendMode.AlphaBlend;

        // A view with a temporal effect: the G-buffer pass writes motion; the transparent pass
        // has no motion target and never does.
        Assert.False(NoMotion(opaque, true));
        Assert.False(NoMotion(masked, true));

        // The built-in forward.
        Assert.False(NoMotion(null, true));
        Assert.True(NoMotion(blended, true));

        // A view nothing reads motion in: none, in every pass.
        Assert.True(NoMotion(opaque, false));
        Assert.True(NoMotion(masked, false));
        Assert.True(NoMotion(null, false));
        Assert.True(NoMotion(blended, false));

        // The flag names its #define, so a stage's variants line can declare it.
        Assert.Equal(ShaderFlags.NoMotion, ShaderFlagNames.FlagFromName("NO_MOTION"));
    }
}
