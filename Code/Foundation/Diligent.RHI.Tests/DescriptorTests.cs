using Xunit;

namespace Diligent.RHI.Tests;

/// Descriptor DEFAULTS and factories.
///
/// The defaults are the contract: a caller fills in what it cares about and relies on the rest,
/// so a changed default silently changes every pipeline that did not name the field.
///
/// Every `new X()` here is doing real work. A Beef struct's field initialisers run for `X()` and
/// not for a defaulted one, and C# is the same, so `new ClearColor()` is opaque black while
/// `default(ClearColor)` is transparent. These cases pin the former, which is what callers write.
public class DescriptorTests
{
    [Fact]
    public void ExtentDefaultsToFlatNotEmpty()
    {
        Extent3D extent = new Extent3D();
        Assert.Equal(0u, extent.Width);

        // One, not zero: a 2D extent must be valid with only width and height set, and a zero
        // depth would make the region empty rather than flat.
        Assert.Equal(1u, extent.Height);
        Assert.Equal(1u, extent.Depth);

        Extent3D sized = new Extent3D(640, 480);
        Assert.True(sized.Width == 640 && sized.Height == 480 && sized.Depth == 1);
    }

    [Fact]
    public void ClearColorDefaultsToOpaqueBlack()
    {
        ClearColor c = new ClearColor();
        Assert.True(c.R == 0 && c.G == 0 && c.B == 0);
        Assert.Equal(1, c.A);

        Assert.Equal(1, ClearColor.White.R);
        Assert.Equal(1, ClearColor.Black.A);
        Assert.True(ClearColor.CornflowerBlue.B > ClearColor.CornflowerBlue.R);
    }

    [Fact]
    public void TextureDescFactoriesSetTheUsageTheirNameImplies()
    {
        TextureDesc target = TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 800, 600);
        Assert.Equal(TextureFormat.RGBA8Unorm, target.Format);
        Assert.Equal(800u, target.Width);
        Assert.Equal(600u, target.Height);
        Assert.Equal(1u, target.SampleCount);
        Assert.True(target.Usage.HasFlag(TextureUsage.RenderTarget));
        Assert.True(target.Usage.HasFlag(TextureUsage.Sampled),
            "an intermediate target is read again");
        Assert.Equal(TextureDimension.Texture2D, target.Dimension);

        TextureDesc depth = TextureDesc.DepthBuffer(TextureFormat.Depth32Float, 800, 600, 4);
        Assert.True(depth.Usage.HasFlag(TextureUsage.DepthStencil));
        Assert.False(depth.Usage.HasFlag(TextureUsage.Sampled), "not sampled unless asked for");
        Assert.Equal(4u, depth.SampleCount);
    }

    [Fact]
    public void SamplerDefaultsAreTrilinearRepeatWithNoComparison()
    {
        SamplerDesc s = new SamplerDesc();
        Assert.Equal(FilterMode.Linear, s.MinFilter);
        Assert.Equal(FilterMode.Linear, s.MagFilter);
        Assert.Equal(MipmapFilterMode.Linear, s.MipmapFilter);
        Assert.Equal(AddressMode.Repeat, s.AddressU);
        Assert.Equal(1, s.MaxAnisotropy);
        Assert.Equal(1000.0f, s.MaxLod);
        Assert.Null(s.Compare);
        Assert.Equal(SamplerBorderColor.TransparentBlack, s.BorderColor);
    }

    [Fact]
    public void BindGroupLayoutFactoriesPickTheRightType()
    {
        BindGroupLayoutEntry uniform =
            BindGroupLayoutEntry.UniformBuffer(0, ShaderStage.Vertex);
        Assert.Equal(0u, uniform.Binding);
        Assert.Equal(ShaderStage.Vertex, uniform.Visibility);
        Assert.Equal(BindingType.UniformBuffer, uniform.Type);
        Assert.Equal(1u, uniform.Count);

        BindGroupLayoutEntry texture = BindGroupLayoutEntry.SampledTexture(
            1, ShaderStage.Fragment, TextureViewDimension.TextureCube);
        Assert.Equal(BindingType.SampledTexture, texture.Type);
        Assert.Equal(TextureViewDimension.TextureCube, texture.TextureDimension);

        BindGroupLayoutEntry sampler = BindGroupLayoutEntry.Sampler(2, ShaderStage.Fragment);
        Assert.Equal(BindingType.Sampler, sampler.Type);

        // Read only and read write are DIFFERENT binding types, not a flag.
        BindGroupLayoutEntry readWrite =
            BindGroupLayoutEntry.StorageBuffer(3, ShaderStage.Compute, false, 32);
        Assert.Equal(BindingType.StorageBufferReadWrite, readWrite.Type);
        Assert.Equal(32u, readWrite.StorageBufferStride);

        BindGroupLayoutEntry readOnly =
            BindGroupLayoutEntry.StorageBuffer(4, ShaderStage.Compute, true);
        Assert.Equal(BindingType.StorageBufferReadOnly, readOnly.Type);
        Assert.Equal(0u, readOnly.StorageBufferStride);
    }

    [Fact]
    public void BindGroupEntryFactoriesSetOnlyTheirOwnField()
    {
        BindGroupEntry buffer = BindGroupEntry.BufferEntry(BufferHandle.Invalid, 64, 256);
        Assert.Equal(64ul, buffer.BufferOffset);
        Assert.Equal(256ul, buffer.BufferSize);
        Assert.False(buffer.TextureView.IsValid);
        Assert.False(buffer.Sampler.IsValid);
        Assert.False(buffer.AccelStruct.IsValid);

        BindGroupEntry texture = BindGroupEntry.TextureEntry(TextureViewHandle.Invalid);
        Assert.Equal(0ul, texture.BufferSize);
        Assert.False(texture.Buffer.IsValid);
    }

    [Fact]
    public void BlendPresetsMatchTheirEquations()
    {
        BlendState alpha = BlendState.AlphaBlend;
        Assert.Equal(BlendFactor.SrcAlpha, alpha.Color.SrcFactor);
        Assert.Equal(BlendFactor.OneMinusSrcAlpha, alpha.Color.DstFactor);
        Assert.Equal(BlendOperation.Add, alpha.Color.Operation);

        // The alpha channel uses One, not SrcAlpha, so the result's alpha composites correctly
        // rather than being squared.
        Assert.Equal(BlendFactor.One, alpha.Alpha.SrcFactor);

        BlendState premultiplied = BlendState.PremultipliedAlpha;
        Assert.Equal(BlendFactor.One, premultiplied.Color.SrcFactor);
        Assert.Equal(BlendFactor.OneMinusSrcAlpha, premultiplied.Color.DstFactor);

        BlendState additive = BlendState.Additive;
        Assert.True(additive.Color.SrcFactor == BlendFactor.One
            && additive.Color.DstFactor == BlendFactor.One);

        BlendState alphaAdditive = BlendState.AlphaAdditive;
        Assert.Equal(BlendFactor.SrcAlpha, alphaAdditive.Color.SrcFactor);
        Assert.Equal(BlendFactor.One, alphaAdditive.Color.DstFactor);
        Assert.Equal(BlendFactor.One, alphaAdditive.Alpha.SrcFactor);

        BlendState multiply = BlendState.Multiply;
        Assert.Equal(BlendFactor.Dst, multiply.Color.SrcFactor);
        Assert.Equal(BlendFactor.Zero, multiply.Color.DstFactor);
    }

    [Fact]
    public void PipelineStateDefaults()
    {
        PrimitiveState primitive = new PrimitiveState();
        Assert.Equal(PrimitiveTopology.TriangleList, primitive.Topology);
        Assert.Equal(FrontFace.CCW, primitive.FrontFace);
        Assert.Equal(CullMode.None, primitive.CullMode);
        Assert.Equal(FillMode.Solid, primitive.FillMode);
        Assert.True(primitive.DepthClipEnabled);

        DepthStencilState depth = new DepthStencilState();
        Assert.True(depth.DepthTestEnabled && depth.DepthWriteEnabled);
        Assert.Equal(Depth.Nearer, depth.DepthCompare);
        Assert.False(depth.StencilEnabled);
        Assert.True(depth.StencilReadMask == 0xFF && depth.StencilWriteMask == 0xFF);
        Assert.Equal(CompareFunction.Always, depth.StencilFront.Compare);
        Assert.Equal(StencilOperation.Keep, depth.StencilFront.PassOp);

        MultisampleState multisample = new MultisampleState();
        Assert.Equal(1u, multisample.Count);
        Assert.Equal(0xFFFFFFFFu, multisample.Mask);
        Assert.False(multisample.AlphaToCoverageEnabled);

        ColorTargetState target = new ColorTargetState();
        Assert.Null(target.Blend);
        Assert.Equal(ColorWriteMask.All, target.WriteMask);

        ProgrammableStage stage = new ProgrammableStage();
        Assert.True(string.IsNullOrEmpty(stage.EntryPoint), "empty: the module's own entry point");
        Assert.True(string.IsNullOrEmpty(stage.ResolvedEntryPoint((string?)null)),
            "no module, so no entry at all");
        Assert.Equal(ShaderStage.None, stage.Stage);
    }

    [Fact]
    public void AttachmentAndSwapChainDefaults()
    {
        ColorAttachment color = new ColorAttachment();
        Assert.Equal(LoadOp.Clear, color.LoadOp);
        Assert.Equal(StoreOp.Store, color.StoreOp);
        Assert.Equal(1, color.ClearValue.A);
        Assert.False(color.ResolveTarget.IsValid);

        DepthStencilAttachment depth = new DepthStencilAttachment();
        Assert.Equal(Depth.ClearValue, depth.DepthClearValue);
        Assert.False(depth.DepthReadOnly);
        Assert.Equal(0u, depth.StencilClearValue);

        SwapChainDesc swapChain = new SwapChainDesc();
        Assert.Equal(TextureFormat.BGRA8UnormSrgb, swapChain.Format);
        Assert.Equal(PresentMode.Fifo, swapChain.PresentMode);
        Assert.Equal(2u, swapChain.BufferCount);
    }

    /// Barrier ranges default to "the whole thing", so a caller transitioning an entire resource
    /// names nothing.
    [Fact]
    public void BarrierRangesDefaultToEverything()
    {
        BufferBarrier buffer = new BufferBarrier();
        Assert.Equal(0ul, buffer.Offset);
        Assert.Equal(ulong.MaxValue, buffer.Size);
        Assert.Equal(ResourceState.Undefined, buffer.OldState);

        TextureBarrier texture = new TextureBarrier();
        Assert.Equal(0u, texture.BaseMipLevel);
        Assert.Equal(uint.MaxValue, texture.MipLevelCount);
        Assert.Equal(uint.MaxValue, texture.ArrayLayerCount);
    }

    [Fact]
    public void DeviceFeatureDefaultsAreTheFloorNotZero()
    {
        DeviceFeatures features = new DeviceFeatures();

        // Capabilities start off, so a caller must ask for what it needs.
        Assert.False(features.BindlessDescriptors);
        Assert.False(features.MeshShaders);
        Assert.False(features.RayTracing);

        // Limits start at the floor every backend clears, so a device that reports nothing still
        // describes something buildable.
        Assert.Equal(4u, features.MaxBindGroups);
        Assert.Equal(128u, features.MaxPushConstantSize);
        Assert.Equal(8192u, features.MaxTextureDimension2D);
        Assert.Equal(256u, features.MinUniformBufferOffsetAlignment);
        Assert.Equal(256ul * 1024 * 1024, features.MaxBufferSize);

        // Mesh limits stay at zero until a device reports support, so reading one without
        // checking MeshShaders gives a bound nothing satisfies rather than a plausible lie.
        Assert.Equal(0u, features.MaxMeshOutputVertices);

        DeviceDesc desc = new DeviceDesc();
        Assert.Equal(1u, desc.GraphicsQueueCount);
        Assert.Equal(0u, desc.ComputeQueueCount);
    }

    [Fact]
    public void PushConstantRangeDefaultsToGroupOne()
    {
        PushConstantRange range = new PushConstantRange();
        Assert.Equal(ShaderStage.None, range.Stages);
        Assert.Equal(1u, range.BindGroupIndex);
    }

    /// The colour attachment list is inline and bounded by the RHI's own limit.
    [Fact]
    public void ColorAttachmentListIsInlineAndBounded()
    {
        RenderPassDesc pass = new RenderPassDesc();
        Assert.True(pass.ColorAttachments.IsEmpty);
        Assert.Equal(RenderPassContents.Inline, pass.Contents);
        Assert.Null(pass.DepthStencilAttachment);

        ColorAttachment attachment = new ColorAttachment();
        attachment.LoadOp = LoadOp.Load;
        pass.ColorAttachments.Add(attachment);
        Assert.Equal(1, pass.ColorAttachments.Count);
        Assert.Equal(LoadOp.Load, pass.ColorAttachments[0].LoadOp);

        Assert.Equal(RhiLimits.MaxColorAttachments, ColorAttachmentList.Capacity);
        Assert.Equal(8, RhiLimits.MaxColorAttachments);
    }

    [Fact]
    public void RayTracingGroupIndicesStartUnused()
    {
        RayTracingShaderGroup group = new RayTracingShaderGroup();
        Assert.Equal(RayTracingShaderGroupType.General, group.Type);

        // Not zero: zero is a legitimate index into the stage list.
        Assert.Equal(RayTracingShaderGroup.UnusedShader, group.GeneralShaderIndex);
        Assert.Equal(RayTracingShaderGroup.UnusedShader, group.ClosestHitShaderIndex);
        Assert.Equal(uint.MaxValue, RayTracingShaderGroup.UnusedShader);

        AccelStructGeometryAABBs aabbs = new AccelStructGeometryAABBs();
        Assert.Equal(24u, aabbs.Stride);

        AccelStructDesc accel = new AccelStructDesc();
        Assert.Equal(AccelStructType.BottomLevel, accel.Type);
        Assert.Equal(AccelStructBuildFlags.PreferFastTrace, accel.Flags);
    }

    [Fact]
    public void AdapterPreferenceRanksDiscreteFirst()
    {
        Assert.Equal(0, AdapterSelection.PreferenceRank(AdapterType.DiscreteGpu));
        Assert.Equal(1, AdapterSelection.PreferenceRank(AdapterType.IntegratedGpu));
        Assert.Equal(2, AdapterSelection.PreferenceRank(AdapterType.Unknown));
        Assert.Equal(3, AdapterSelection.PreferenceRank(AdapterType.Cpu));

        // Strictly ordered, which is what makes element zero mean "the best available".
        Assert.True(AdapterSelection.PreferenceRank(AdapterType.DiscreteGpu)
            < AdapterSelection.PreferenceRank(AdapterType.IntegratedGpu));
        Assert.True(AdapterSelection.PreferenceRank(AdapterType.Unknown)
            < AdapterSelection.PreferenceRank(AdapterType.Cpu),
            "an unknown GPU beats a software one");
    }
}
