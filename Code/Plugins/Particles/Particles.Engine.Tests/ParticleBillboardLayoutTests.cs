using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Xunit;

namespace Particles.Tests;

/// The billboard instance's layout is particle_common.hlsli's contract: the vertex layout reads it
/// as seven float4s, and the shader unpacks each into the fields named here, so every offset is
/// fixed. The view block is checked against the compiled shader in Integration.ShaderBlocks.
public class ParticleBillboardLayoutTests
{
    [Fact]
    public void TheBillboardInstanceKeepsTheShadersOffsets()
    {
        Assert.Equal(112, Unsafe.SizeOf<ParticleBillboardInstance>());
        Assert.Equal(0, OffsetOf("Position"));
        Assert.Equal(12, OffsetOf("Width"));
        Assert.Equal(16, OffsetOf("Height"));
        Assert.Equal(20, OffsetOf("Rotation"));
        Assert.Equal(24, OffsetOf("Mode"));
        Assert.Equal(28, OffsetOf("SoftDistance"));
        Assert.Equal(32, OffsetOf("Color"));
        Assert.Equal(48, OffsetOf("UvRect"));
        Assert.Equal(64, OffsetOf("Velocity"));
        Assert.Equal(76, OffsetOf("Stretch"));
        Assert.Equal(80, OffsetOf("DepthBias"));
        Assert.Equal(84, OffsetOf("DistortionShape"));
        Assert.Equal(88, OffsetOf("DistortionScroll"));
        Assert.Equal(96, OffsetOf("DistortionStrength"));
        Assert.Equal(100, OffsetOf("DistortionRadius"));
        Assert.Equal(104, OffsetOf("DistortionWidth"));
    }

    private static int OffsetOf(string field) =>
        Marshal.OffsetOf<ParticleBillboardInstance>(field).ToInt32();
}
