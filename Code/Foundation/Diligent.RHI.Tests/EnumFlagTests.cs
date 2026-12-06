using Xunit;

namespace Diligent.RHI.Tests;

/// The flag enums, which rely on the language's own operators and HasFlag rather than hand
/// written ones. Beef declared the operators on some of its enums; [Flags] is what gives C# the
/// same.
public class EnumFlagTests
{
    /// HasFlag is ALL BITS, which is what "may this be used as a vertex buffer" means. It is
    /// worth pinning: the any-bit reading would quietly answer true for a group.
    [Fact]
    public void HasFlagRequiresEveryBit()
    {
        BufferUsage usage = BufferUsage.Vertex | BufferUsage.CopyDst;

        Assert.True(usage.HasFlag(BufferUsage.Vertex));
        Assert.True(usage.HasFlag(BufferUsage.CopyDst));
        Assert.True(usage.HasFlag(BufferUsage.Vertex | BufferUsage.CopyDst));

        Assert.False(usage.HasFlag(BufferUsage.Index));
        Assert.False(usage.HasFlag(BufferUsage.Vertex | BufferUsage.Index));

        // None is a subset of everything, which falls out of the all-bits reading.
        Assert.True(usage.HasFlag(BufferUsage.None));
    }

    [Fact]
    public void FlagsCombineAndMask()
    {
        TextureUsage usage = TextureUsage.Sampled;
        usage |= TextureUsage.RenderTarget;

        Assert.True(usage.HasFlag(TextureUsage.Sampled));
        Assert.True(usage.HasFlag(TextureUsage.RenderTarget));
        Assert.Equal(TextureUsage.Sampled, usage & TextureUsage.Sampled);
        Assert.Equal(TextureUsage.None, usage & TextureUsage.Storage);

        Assert.Equal(default, TextureUsage.None);
    }

    /// The composite members are the exact union of their parts, which the shader stage
    /// visibility of a binding depends on.
    [Fact]
    public void CompositeShaderStagesAreTheirParts()
    {
        Assert.Equal(ShaderStage.Vertex | ShaderStage.Fragment, ShaderStage.AllGraphics);
        Assert.True(ShaderStage.AllGraphics.HasFlag(ShaderStage.Vertex));
        Assert.True(ShaderStage.AllGraphics.HasFlag(ShaderStage.Fragment));
        Assert.False(ShaderStage.AllGraphics.HasFlag(ShaderStage.Compute));

        // All is the eleven named stages, so every one of them is a subset of it.
        foreach (ShaderStage stage in (ShaderStage[])[
            ShaderStage.Vertex, ShaderStage.Fragment, ShaderStage.Compute, ShaderStage.Mesh,
            ShaderStage.Task, ShaderStage.RayGen, ShaderStage.ClosestHit, ShaderStage.Miss,
            ShaderStage.AnyHit, ShaderStage.Intersection, ShaderStage.Callable])
        {
            Assert.True(ShaderStage.All.HasFlag(stage), $"All covers {stage}");
        }

        Assert.Equal(0x7FFu, (uint)ShaderStage.All);
    }

    [Fact]
    public void ColorWriteMaskAllIsEveryChannel()
    {
        Assert.True(ColorWriteMask.All.HasFlag(ColorWriteMask.Red));
        Assert.True(ColorWriteMask.All.HasFlag(ColorWriteMask.Green));
        Assert.True(ColorWriteMask.All.HasFlag(ColorWriteMask.Blue));
        Assert.True(ColorWriteMask.All.HasFlag(ColorWriteMask.Alpha));
        Assert.Equal(
            ColorWriteMask.Red | ColorWriteMask.Green | ColorWriteMask.Blue
                | ColorWriteMask.Alpha,
            ColorWriteMask.All);

        ColorWriteMask colorOnly = ColorWriteMask.Red | ColorWriteMask.Green | ColorWriteMask.Blue;
        Assert.False(colorOnly.HasFlag(ColorWriteMask.Alpha), "writing colour without alpha");
    }

    /// ResourceState is a flag set so several READ uses can be combined into one barrier.
    [Fact]
    public void ResourceStatesCombineForReads()
    {
        ResourceState readable = ResourceState.ShaderRead | ResourceState.CopySrc;
        Assert.True(readable.HasFlag(ResourceState.ShaderRead));
        Assert.True(readable.HasFlag(ResourceState.CopySrc));
        Assert.False(readable.HasFlag(ResourceState.ShaderWrite));

        Assert.Equal(default, ResourceState.Undefined);
    }

    [Fact]
    public void FormatSupportSeparatesAttachmentFromBlendable()
    {
        FormatSupport integerTarget = FormatSupport.Texture | FormatSupport.ColorAttachment;
        Assert.True(integerTarget.HasFlag(FormatSupport.ColorAttachment));

        // An integer format can be an attachment without being blendable, which is exactly why
        // the two are separate bits.
        Assert.False(integerTarget.HasFlag(FormatSupport.BlendableColor));

        Assert.Equal(default, FormatSupport.Unsupported);
    }

    [Fact]
    public void AccelStructAndGeometryFlagsCombine()
    {
        AccelStructBuildFlags flags =
            AccelStructBuildFlags.AllowUpdate | AccelStructBuildFlags.PreferFastBuild;
        Assert.True(flags.HasFlag(AccelStructBuildFlags.AllowUpdate));
        Assert.False(flags.HasFlag(AccelStructBuildFlags.PreferFastTrace));

        GeometryFlags geometry = GeometryFlags.Opaque;
        Assert.True(geometry.HasFlag(GeometryFlags.Opaque));
        Assert.False(geometry.HasFlag(GeometryFlags.NoDuplicateAnyHitInvocation));
    }
}
