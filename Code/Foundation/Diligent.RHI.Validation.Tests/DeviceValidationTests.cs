using Diligent.Core;
using Xunit;

namespace Diligent.RHI.Validation.Tests;

/// The device's creation rules, and its resource tracking.
[Collection("Validation")]
public class DeviceValidationTests
{
    private static readonly byte[] SomeCode = [1, 2, 3, 4];

    [Fact]
    public void TheLayerIsTransparentWhenNothingIsWrong()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();

        // A correct sequence reports NOTHING. A layer that cried wolf on valid usage would be
        // turned off, which is the only way it can fail completely.
        BufferDesc desc = new BufferDesc();
        desc.Label = "DeviceValidationTests.TheLayerIsTransparentWhenNothingIsWrong";
        desc.Size = 64;
        Assert.True(device.CreateBuffer(desc).TryGetValue(out BufferHandle buffer));
        _ = fixture.Own(buffer);
        device.DestroyBuffer(ref buffer);

        Assert.True(fixture.Messages.Count == 0, $"reported: {fixture.Messages.Describe()}");

        // And it forwards: the device under it still answers for itself.
        Assert.Equal(DeviceType.Null, device.Type);
        Assert.Equal(ShaderFormat.SpirV, device.PreferredShaderFormat);
        Assert.Equal(1u, device.GetQueueCount(QueueType.Graphics));
    }

    [Fact]
    public void AZeroSizedBufferIsRefused()
    {
        using ValidationFixture fixture = new ValidationFixture();
        BufferDesc desc = new BufferDesc();
        desc.Label = "DeviceValidationTests.AZeroSizedBufferIsRefused";
        Assert.True(fixture.RequireDevice().CreateBuffer(desc).IsError);
        Assert.True(fixture.Messages.HasError("size is zero"));
    }

    /// A DX12 upload heap cannot allow unordered access, so this combination works on Vulkan and
    /// fails on DX12. Catching it here is the point: the bug would otherwise be found only on the
    /// other backend.
    [Fact]
    public void StorageOnCpuVisibleMemoryIsRefused()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();

        BufferDesc upload = new BufferDesc();
        upload.Label = "DeviceValidationTests.StorageOnCpuVisibleMemoryIsRefused";
        upload.Size = 64;
        upload.Usage = BufferUsage.Storage;
        upload.Memory = MemoryLocation.CpuToGpu;
        Assert.True(device.CreateBuffer(upload).IsError);
        Assert.True(fixture.Messages.HasError("not compatible with CpuToGpu"));

        fixture.Messages.Clear();
        BufferDesc readback = new BufferDesc();
        readback.Label = "DeviceValidationTests.StorageOnCpuVisibleMemoryIsRefused";
        readback.Size = 64;
        readback.Usage = BufferUsage.Storage;
        readback.Memory = MemoryLocation.GpuToCpu;
        Assert.True(device.CreateBuffer(readback).IsError);
        Assert.True(fixture.Messages.HasError("not compatible with GpuToCpu"));

        // StorageRead is the way to have a mappable buffer a shader reads, so it passes.
        fixture.Messages.Clear();
        BufferDesc readOnly = new BufferDesc();
        readOnly.Label = "DeviceValidationTests.StorageOnCpuVisibleMemoryIsRefused";
        readOnly.Size = 64;
        readOnly.Usage = BufferUsage.StorageRead;
        readOnly.Memory = MemoryLocation.CpuToGpu;
        Assert.True(device.CreateBuffer(readOnly).TryGetValue(out BufferHandle buffer));
        _ = fixture.Own(buffer);
        Assert.True(fixture.Messages.Count == 0, "the documented alternative is not flagged");
        device.DestroyBuffer(ref buffer);
    }

    [Fact]
    public void ZeroSizedTexturesAndEmptyShadersAreRefused()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();

        TextureDesc texture = new TextureDesc();
        texture.Label = "DeviceValidationTests.ZeroSizedTexturesAndEmptyShadersAreRefused";
        texture.Width = 0;
        texture.Height = 16;
        Assert.True(device.CreateTexture(texture).IsError);
        Assert.True(fixture.Messages.HasError("width or height is zero"));

        fixture.Messages.Clear();
        ShaderModuleDesc module = new ShaderModuleDesc();
        module.Label = "DeviceValidationTests.ZeroSizedTexturesAndEmptyShadersAreRefused";
        Assert.True(device.CreateShaderModule(module).IsError);
        Assert.True(fixture.Messages.HasError("code is empty"));

        fixture.Messages.Clear();
        QuerySetDesc querySet = new QuerySetDesc();
        querySet.Label = "DeviceValidationTests.ZeroSizedTexturesAndEmptyShadersAreRefused";
        Assert.True(device.CreateQuerySet(querySet).IsError);
        Assert.True(fixture.Messages.HasError("count is zero"));
    }

    [Fact]
    public void PipelinesNeedALayoutAndAShader()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();

        PipelineLayoutDesc layoutDesc = new PipelineLayoutDesc();
        layoutDesc.Label = "DeviceValidationTests.PipelinesNeedALayoutAndAShader";
        Assert.True(device.CreatePipelineLayout(layoutDesc)
            .TryGetValue(out PipelineLayoutHandle layout));
        _ = fixture.Own(layout);

        ShaderModuleDesc moduleDesc = new ShaderModuleDesc();
        moduleDesc.Code = SomeCode;
        moduleDesc.EntryPoint = "main";
        Assert.True(device.CreateShaderModule(moduleDesc)
            .TryGetValue(out ShaderModuleHandle module));
        _ = fixture.Own(module);
        fixture.Messages.Clear();

        // Render: layout, then vertex shader.
        RenderPipelineDesc bare = new RenderPipelineDesc();
        bare.Label = "DeviceValidationTests.PipelinesNeedALayoutAndAShader";
        Assert.True(device.CreateRenderPipeline(bare).IsError);
        Assert.True(fixture.Messages.HasError("CreateRenderPipeline: layout is null"));

        fixture.Messages.Clear();
        RenderPipelineDesc render = new RenderPipelineDesc();
        render.Label = "DeviceValidationTests.PipelinesNeedALayoutAndAShader";
        render.Layout = layout;
        Assert.True(device.CreateRenderPipeline(render).IsError);
        Assert.True(fixture.Messages.HasError("vertex shader module is null"));

        fixture.Messages.Clear();
        render.Vertex.Shader.Module = module;
        Assert.True(device.CreateRenderPipeline(render)
            .TryGetValue(out RenderPipelineHandle renderPipeline));
        _ = fixture.Own(renderPipeline);
        Assert.True(fixture.Messages.Count == 0, "a complete descriptor passes");
        device.DestroyRenderPipeline(ref renderPipeline);

        // Compute: the same two.
        fixture.Messages.Clear();
        ComputePipelineDesc bareCompute = new ComputePipelineDesc();
        bareCompute.Label = "DeviceValidationTests.PipelinesNeedALayoutAndAShader";
        Assert.True(device.CreateComputePipeline(bareCompute).IsError);
        Assert.True(fixture.Messages.HasError("CreateComputePipeline: layout is null"));

        fixture.Messages.Clear();
        ComputePipelineDesc compute = new ComputePipelineDesc();
        compute.Label = "DeviceValidationTests.PipelinesNeedALayoutAndAShader";
        compute.Layout = layout;
        Assert.True(device.CreateComputePipeline(compute).IsError);
        Assert.True(fixture.Messages.HasError("compute shader module is null"));

        device.DestroyShaderModule(ref module);
        device.DestroyPipelineLayout(ref layout);
    }

    /// A stage runs the entry it names or its module's; with neither, nothing says which function
    /// to run, and the pipeline is refused rather than guessing `main`.
    [Fact]
    public void AStageWithNoEntryPointAnywhereIsRefused()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();

        PipelineLayoutDesc layoutDesc = new PipelineLayoutDesc();
        layoutDesc.Label = "DeviceValidationTests.AStageWithNoEntryPointAnywhereIsRefused";
        Assert.True(device.CreatePipelineLayout(layoutDesc)
            .TryGetValue(out PipelineLayoutHandle layout));
        _ = fixture.Own(layout);

        ShaderModuleDesc moduleDesc = new ShaderModuleDesc();
        moduleDesc.Code = SomeCode;
        Assert.True(device.CreateShaderModule(moduleDesc)
            .TryGetValue(out ShaderModuleHandle module));
        _ = fixture.Own(module);
        fixture.Messages.Clear();

        RenderPipelineDesc render = new RenderPipelineDesc();
        render.Label = "DeviceValidationTests.AStageWithNoEntryPointAnywhereIsRefused";
        render.Layout = layout;
        render.Vertex.Shader = new ProgrammableStage(module, ShaderStage.Vertex);
        Assert.True(device.CreateRenderPipeline(render).IsError);
        Assert.True(fixture.Messages.HasError("names no entry point"));

        // The stage naming one is enough.
        fixture.Messages.Clear();
        render.Vertex.Shader = new ProgrammableStage(module, "VSMain", ShaderStage.Vertex);
        Assert.True(device.CreateRenderPipeline(render)
            .TryGetValue(out RenderPipelineHandle renderPipeline));
        _ = fixture.Own(renderPipeline);
        device.DestroyRenderPipeline(ref renderPipeline);

        fixture.Messages.Clear();
        ComputePipelineDesc compute = new ComputePipelineDesc();
        compute.Label = "DeviceValidationTests.AStageWithNoEntryPointAnywhereIsRefused";
        compute.Layout = layout;
        compute.Compute = new ProgrammableStage(module, ShaderStage.Compute);
        Assert.True(device.CreateComputePipeline(compute).IsError);
        Assert.True(fixture.Messages.HasError("names no entry point"));

        device.DestroyShaderModule(ref module);
        device.DestroyPipelineLayout(ref layout);
    }

    /// Viewing a texture the device does not know about reads freed memory. Tracking is what
    /// makes that detectable at all.
    [Fact]
    public void ViewingADestroyedTextureIsReported()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();

        TextureHandle texture = fixture.MakeTexture();
        fixture.Messages.Clear();

        // While it is alive, no complaint.
        TextureViewDesc viewDesc = new TextureViewDesc();
        viewDesc.Label = "DeviceValidationTests.ViewingADestroyedTextureIsReported";
        Assert.True(device.CreateTextureView(texture, viewDesc)
            .TryGetValue(out TextureViewHandle view));
        _ = fixture.Own(view);
        Assert.Equal(0, fixture.Messages.Count);

        device.DestroyTextureView(ref view);
        TextureHandle stale = texture;
        device.DestroyTexture(ref texture);
        fixture.Messages.Clear();

        // Through the stale handle, it is caught and refused, named by the texture's label.
        Assert.True(device.CreateTextureView(stale, viewDesc).IsError);
        Assert.True(fixture.Messages.HasError(
            "was destroyed, or was not created by this device"));

        fixture.Messages.Clear();
        Assert.True(device.CreateTextureView(TextureHandle.Invalid, viewDesc).IsError);
        Assert.True(fixture.Messages.HasError("texture is null"));
    }

    [Fact]
    public void DestroyingTwiceIsReported()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();

        BufferHandle buffer = fixture.MakeBuffer();
        BufferHandle stale = buffer;
        device.DestroyBuffer(ref buffer);
        Assert.False(buffer.IsValid);
        fixture.Messages.Clear();

        // The same handle again: the device no longer knows it.
        BufferHandle again = stale;
        device.DestroyBuffer(ref again);
        Assert.True(fixture.Messages.HasError("stale or foreign buffer handle"));
    }

    /// A destroyed texture's, view's or sampler's handle used again is reported by the label it
    /// was created with.
    [Fact]
    public void DestroyedTexturesViewsAndSamplersHandlesUsedAgainAreReportedWithTheirLabels()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();

        TextureDesc textureDesc = TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 16, 16);
        textureDesc.Label = "stale.probe.texture";
        Assert.True(device.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture));

        TextureViewDesc viewDesc = new TextureViewDesc();
        viewDesc.Label = "stale.probe.view";
        Assert.True(device.CreateTextureView(texture, viewDesc)
            .TryGetValue(out TextureViewHandle view));

        SamplerDesc samplerDesc = new SamplerDesc();
        samplerDesc.Label = "stale.probe.sampler";
        Assert.True(device.CreateSampler(samplerDesc).TryGetValue(out SamplerHandle sampler));

        TextureHandle keptTexture = texture;
        TextureViewHandle keptView = view;
        SamplerHandle keptSampler = sampler;
        device.DestroySampler(ref sampler);
        device.DestroyTextureView(ref view);
        device.DestroyTexture(ref texture);
        Assert.True(!texture.IsValid && !view.IsValid && !sampler.IsValid);

        fixture.Messages.Clear();
        Assert.Null(device.Describe(keptTexture));
        Assert.True(fixture.Messages.HasError("'stale.probe.texture'"));
        Assert.Null(device.Describe(keptView));
        Assert.True(fixture.Messages.HasError("'stale.probe.texture/view'"));
        Assert.False(device.TextureOf(keptView).IsValid);
        Assert.Null(device.Describe(keptSampler));
        Assert.True(fixture.Messages.HasError("'stale.probe.sampler'"));

        // Each call, named.
        Assert.Equal(4, fixture.Messages.CountOf(ValidationSeverity.Error));

        // Destroying one again is a stale or foreign handle.
        fixture.Messages.Clear();
        TextureHandle again = keptTexture;
        device.DestroyTexture(ref again);
        Assert.True(fixture.Messages.HasError("stale or foreign texture handle"));
    }

    /// A destroyed shader, bind group or pipeline asked about, or destroyed again, is reported
    /// with its kind.
    [Fact]
    public void DestroyedShadersGroupsAndPipelinesUsedAgainAreReported()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();

        ShaderModuleDesc moduleDesc = new ShaderModuleDesc();
        moduleDesc.Code = SomeCode;
        moduleDesc.EntryPoint = "main";
        moduleDesc.Label = "stale.probe.module";
        Assert.True(device.CreateShaderModule(moduleDesc)
            .TryGetValue(out ShaderModuleHandle module));

        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc();
        layoutDesc.Label = "stale.probe.layout";
        Assert.True(device.CreateBindGroupLayout(layoutDesc)
            .TryGetValue(out BindGroupLayoutHandle layout));

        BindGroupDesc groupDesc = new BindGroupDesc();
        groupDesc.Layout = layout;
        groupDesc.Label = "stale.probe.group";
        Assert.True(device.CreateBindGroup(groupDesc).TryGetValue(out BindGroupHandle group));

        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc();
        pipelineLayoutDesc.Label = "stale.probe.pipelineLayout";
        Assert.True(device.CreatePipelineLayout(pipelineLayoutDesc)
            .TryGetValue(out PipelineLayoutHandle pipelineLayout));

        RenderPipelineDesc render = new RenderPipelineDesc();
        render.Label = "stale.probe.pipeline";
        render.Layout = pipelineLayout;
        render.Vertex.Shader = new ProgrammableStage(module, ShaderStage.Vertex);
        Assert.True(device.CreateRenderPipeline(render)
            .TryGetValue(out RenderPipelineHandle pipeline));

        ShaderModuleHandle keptModule = module;
        BindGroupHandle keptGroup = group;
        RenderPipelineHandle keptPipeline = pipeline;
        device.DestroyRenderPipeline(ref pipeline);
        device.DestroyPipelineLayout(ref pipelineLayout);
        device.DestroyBindGroup(ref group);
        device.DestroyBindGroupLayout(ref layout);
        device.DestroyShaderModule(ref module);
        Assert.True(!pipeline.IsValid && !group.IsValid && !module.IsValid);

        fixture.Messages.Clear();
        Assert.True(string.IsNullOrEmpty(device.EntryPointOf(keptModule)));
        Assert.True(fixture.Messages.HasError("'stale.probe.module'"));
        Assert.False(device.LayoutOf(keptGroup).IsValid);
        Assert.True(fixture.Messages.HasError("'stale.probe.group'"));

        fixture.Messages.Clear();
        RenderPipelineHandle again = keptPipeline;
        device.DestroyRenderPipeline(ref again);
        Assert.True(fixture.Messages.HasError("stale or foreign render pipeline handle"));
        BindGroupHandle groupAgain = keptGroup;
        device.DestroyBindGroup(ref groupAgain);
        Assert.True(fixture.Messages.HasError("stale or foreign bind group handle"));
    }

    [Fact]
    public void ADestroyedBuffersHandleUsedAgainIsReportedWithItsCreationLabel()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();

        BufferDesc desc = new BufferDesc();
        desc.Size = 64;
        desc.Usage = BufferUsage.Uniform;
        desc.Memory = MemoryLocation.CpuToGpu;
        desc.Label = "stale.probe.buffer";
        Assert.True(device.CreateBuffer(desc).TryGetValue(out BufferHandle buffer));
        BufferHandle kept = buffer;
        device.DestroyBuffer(ref buffer);

        fixture.Messages.Clear();
        unsafe
        {
            Assert.True(device.Map(kept) == null);
        }

        device.Unmap(kept);
        Assert.Null(device.Describe(kept));
        Assert.True(fixture.Messages.HasError("'stale.probe.buffer'"));

        // Each call, named.
        Assert.Equal(3, fixture.Messages.CountOf(ValidationSeverity.Error));
    }

    /// A resource outliving its device is a leak everywhere and a crash on some backends.
    [Fact]
    public void DestroyingADeviceWithLiveResourcesIsReported()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();

        _ = fixture.MakeBuffer();
        _ = fixture.MakeBuffer();
        _ = fixture.MakeTexture();
        fixture.Messages.Clear();

        device.Destroy();

        Assert.True(fixture.Messages.HasWarning("2 live Buffer(s)"), "the count and the kind");
        Assert.True(fixture.Messages.HasWarning("1 live Texture(s)"));

        // And WHICH ones, by their creation label: a count alone cannot be chased.
        Assert.True(fixture.Messages.HasWarning("live Texture: ValidationFixture.MakeTexture"));
        Assert.True(fixture.Messages.HasWarning("live Buffer: ValidationFixture.MakeBuffer"));

        // And destroying it again is itself an error.
        fixture.Messages.Clear();
        device.Destroy();
        Assert.True(fixture.Messages.HasError("already destroyed"));
    }

    [Fact]
    public void UsingADestroyedDeviceIsRefused()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();
        device.Destroy();
        fixture.Messages.Clear();

        BufferDesc desc = new BufferDesc();
        desc.Label = "DeviceValidationTests.UsingADestroyedDeviceIsRefused";
        desc.Size = 64;
        Assert.True(device.CreateBuffer(desc).IsError);
        Assert.True(fixture.Messages.HasError("the device is destroyed"));

        fixture.Messages.Clear();
        Assert.True(device.CreateCommandPool(QueueType.Graphics).IsError);
        Assert.True(fixture.Messages.HasError("the device is destroyed"));

        fixture.Messages.Clear();
        Assert.True(device.CreateFence(0).IsError);
        Assert.True(fixture.Messages.HasError("the device is destroyed"));
    }

    [Fact]
    public void ASwapChainNeedsASurfaceAndASize()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();

        SwapChainDesc desc = new SwapChainDesc();
        desc.Width = 64;
        desc.Height = 64;
        Assert.True(device.CreateSwapChain(null!, desc).IsError);
        Assert.True(fixture.Messages.HasError("surface is null"));

        fixture.Messages.Clear();
        Assert.True(fixture.Backend.CreateSurface(1).TryGetValue(out ISurface? surface));
        fixture.Messages.Clear();

        SwapChainDesc zeroSize = new SwapChainDesc();
        Assert.True(device.CreateSwapChain(surface, zeroSize).IsError);
        Assert.True(fixture.Messages.HasError("width or height is zero"));
    }

    /// The bind group entries are POSITIONAL against the layout's non bindless slots, so a count
    /// mismatch binds every resource one slot out and nothing looks wrong.
    [Fact]
    public void ABindGroupMustMatchItsLayout()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();

        BindGroupDesc bare = new BindGroupDesc();
        bare.Label = "DeviceValidationTests.ABindGroupMustMatchItsLayout";
        Assert.True(device.CreateBindGroup(bare).IsError);
        Assert.True(fixture.Messages.HasError("layout is null"));

        fixture.Messages.Clear();
        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc();
        layoutDesc.Label = "DeviceValidationTests.ABindGroupMustMatchItsLayout";
        Assert.True(device.CreateBindGroupLayout(layoutDesc)
            .TryGetValue(out BindGroupLayoutHandle layout));
        _ = fixture.Own(layout);
        fixture.Messages.Clear();

        // The null backend's layout reports no entries, so ONE entry is one too many.
        BindGroupDesc desc = new BindGroupDesc();
        desc.Label = "DeviceValidationTests.ABindGroupMustMatchItsLayout";
        desc.Layout = layout;
        desc.Entries = new BindGroupEntry[1];
        Assert.True(device.CreateBindGroup(desc).IsError);
        Assert.True(fixture.Messages.HasError("does not match"));

        fixture.Messages.Clear();
        BindGroupDesc matching = new BindGroupDesc();
        matching.Label = "DeviceValidationTests.ABindGroupMustMatchItsLayout";
        matching.Layout = layout;
        Assert.True(device.CreateBindGroup(matching).TryGetValue(out BindGroupHandle group));
        _ = fixture.Own(group);
        Assert.Equal(0, fixture.Messages.Count);
        device.DestroyBindGroup(ref group);
        device.DestroyBindGroupLayout(ref layout);
    }

    /// A leak report NAMES what leaked: a texture and its view by their creation labels, and a
    /// destroyed one is not named at all.
    [Fact]
    public void ALeakReportNamesTheSurvivorsByLabel()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();

        TextureDesc leakedDesc = TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 4, 4);
        leakedDesc.Label = "leak.probe.texture";
        Assert.True(device.CreateTexture(leakedDesc).TryGetValue(out TextureHandle leaked));
        _ = fixture.Own(leaked);
        Assert.True(device.CreateTextureView(leaked, new TextureViewDesc())
            .TryGetValue(out TextureViewHandle view));
        _ = fixture.Own(view);

        TextureDesc freedDesc = TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 4, 4);
        freedDesc.Label = "freed.texture";
        Assert.True(device.CreateTexture(freedDesc).TryGetValue(out TextureHandle freed));

        // Destroyed: forgotten, never reported.
        device.DestroyTexture(ref freed);

        fixture.Messages.Clear();
        device.Destroy();

        Assert.True(fixture.Messages.HasWarning("live Texture: leak.probe.texture"));

        // A view is named after its texture, so a leaked view says whose it is.
        Assert.True(fixture.Messages.HasWarning("live TextureView: leak.probe.texture/view"));
        Assert.False(fixture.Messages.HasWarning("freed.texture"));
    }

    /// A view in a texture's sRGB or UNORM twin is the one reinterpretation every backend allows,
    /// and only when the texture declared it at creation: Vulkan has to make the image mutable,
    /// WebGPU has to list the view format, DX12 has to make the resource typeless.
    [Fact]
    public void ATwinViewNeedsTheTextureToDeclareIt()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();

        // Without the declaration, a UNORM view of an sRGB texture is refused.
        TextureDesc plain = TextureDesc.RenderTarget(TextureFormat.RGBA8UnormSrgb, 4, 4);
        plain.Label = "DeviceValidationTests.ATwinViewNeedsTheTextureToDeclareIt";
        Assert.True(device.CreateTexture(plain).TryGetValue(out TextureHandle undeclared));
        _ = fixture.Own(undeclared);

        TextureViewDesc unorm = new TextureViewDesc();
        unorm.Format = TextureFormat.RGBA8Unorm;
        Assert.True(device.CreateTextureView(undeclared, unorm).IsError);
        Assert.True(fixture.Messages.HasError("needs TextureDesc.AlternateViewFormat"));

        // Declared, it is made, and so is a view in the texture's own format.
        fixture.Messages.Clear();
        TextureDesc twin = plain;
        twin.AlternateViewFormat = TextureFormat.RGBA8Unorm;
        Assert.True(device.CreateTexture(twin).TryGetValue(out TextureHandle declared));
        _ = fixture.Own(declared);
        Assert.True(device.CreateTextureView(declared, unorm)
            .TryGetValue(out TextureViewHandle twinView));
        _ = fixture.Own(twinView);
        Assert.True(device.CreateTextureView(declared, new TextureViewDesc())
            .TryGetValue(out TextureViewHandle ownView));
        _ = fixture.Own(ownView);
        Assert.Equal(0, fixture.Messages.Count);

        // An alternate that is not the twin is refused at creation.
        TextureDesc wrong = plain;
        wrong.AlternateViewFormat = TextureFormat.RGBA16Float;
        Assert.True(device.CreateTexture(wrong).IsError);
        Assert.True(fixture.Messages.HasError("must be the format's sRGB or UNORM twin"));
    }

    /// A fixture without a device still frees its backends and lists.
    [Fact]
    public void AFixtureWithoutADeviceFreesWhatItHolds()
    {
        using ValidationFixture fixture = new ValidationFixture(false);
        Assert.Null(fixture.Device);
        Assert.NotNull(fixture.Backend);
    }
}
