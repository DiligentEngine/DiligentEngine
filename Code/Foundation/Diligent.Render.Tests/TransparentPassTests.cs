using Diligent.Materials;
using Xunit;

namespace Diligent.Render.Tests;

/// The transparent pass reads depth and never writes it.
public sealed class TransparentPassTests
{
    /// A blended material authored as data (blend mode set, depth left at ReadWrite) drew in
    /// the transparent pass with a depth writing pipeline, which WebGPU refuses there: the
    /// pass's bundle is depth read only.
    [Fact]
    public void APipelineForTheTransparentPassNeverWritesDepth()
    {
        Assert.Equal(DepthMode.ReadOnly, MeshRenderer.TransparentPassDepth(DepthMode.ReadWrite));
        Assert.Equal(DepthMode.ReadOnly, MeshRenderer.TransparentPassDepth(DepthMode.WriteOnly));
        Assert.Equal(DepthMode.ReadOnly, MeshRenderer.TransparentPassDepth(DepthMode.ReadOnly));
        Assert.Equal(DepthMode.Disabled, MeshRenderer.TransparentPassDepth(DepthMode.Disabled));
    }
}
