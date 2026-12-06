using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.RHI.Null;
using Xunit;

namespace Diligent.RHI.Validation.Tests;

/// A validated backend over the null one, plus a capture of what it reports.
///
/// The null backend is the right thing under it: the layer must be TRANSPARENT, so what is under
/// it should do nothing interesting, and every message then comes from the layer.
internal sealed class ValidationFixture : IDisposable
{
    // Everything handed out by the helpers below, plus whatever a test hands over with Own. The
    // null backend does not track what it creates, so an undestroyed resource is a leak; the
    // validation layer only REPORTS live ones, which is a diagnostic rather than a sweep.
    private readonly List<BufferHandle> m_buffers = [];
    private readonly List<TextureHandle> m_textures = [];
    private readonly List<TextureViewHandle> m_views = [];
    private readonly List<ICommandPool> m_pools = [];
    private readonly List<ShaderModuleHandle> m_modules = [];
    private readonly List<RenderPipelineHandle> m_renderPipelines = [];
    private readonly List<ComputePipelineHandle> m_computePipelines = [];
    private readonly List<IFence> m_fences = [];
    private readonly List<PipelineLayoutHandle> m_pipelineLayouts = [];
    private readonly List<SamplerHandle> m_samplers = [];
    private readonly List<BindGroupHandle> m_bindGroups = [];
    private readonly List<BindGroupLayoutHandle> m_bindGroupLayouts = [];

    private readonly IBackend m_inner;

    public ValidationFixture(bool createDevice = true)
    {
        Messages = new CapturedMessages();
        m_inner = NullRhi.CreateBackend();
        Backend = ValidationRhi.Wrap(m_inner)!;

        if (createDevice)
        {
            if (Backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc())
                .TryGetValue(out IDevice? device))
            {
                Device = device;
            }

            // Whatever enumerating and creating reported is not what a test is asking about, so
            // the capture starts clean.
            Messages.Clear();
        }
    }

    public CapturedMessages Messages { get; }

    public IBackend Backend { get; }

    public IDevice? Device { get; private set; }

    /// The device every case but one has. Asserting here keeps the cases free of a null check
    /// that the Null backend never actually fails.
    public IDevice RequireDevice() => Device!;

    /// Frees what the tests left live, in dependency order, then the device.
    ///
    /// A test that wants to observe the layer's own "destroyed with N live" warning destroys
    /// nothing and still leaks nothing, which is the point of putting this here rather than in
    /// each test body.
    public void Dispose()
    {
        if (Device != null)
        {
            ReleaseDevice();
        }

        Backend.Destroy();
        m_inner.Destroy();
        Messages.Dispose();
    }

    // ---- Handing a resource over, for what a test creates itself ----

    public BufferHandle Own(BufferHandle x)
    {
        if (x.IsValid)
        {
            m_buffers.Add(x);
        }

        return x;
    }

    public TextureHandle Own(TextureHandle x)
    {
        if (x.IsValid)
        {
            m_textures.Add(x);
        }

        return x;
    }

    public TextureViewHandle Own(TextureViewHandle x)
    {
        if (x.IsValid)
        {
            m_views.Add(x);
        }

        return x;
    }

    public ICommandPool Own(ICommandPool? x)
    {
        if (x != null)
        {
            m_pools.Add(x);
        }

        return x!;
    }

    public ShaderModuleHandle Own(ShaderModuleHandle x)
    {
        if (x.IsValid)
        {
            m_modules.Add(x);
        }

        return x;
    }

    public RenderPipelineHandle Own(RenderPipelineHandle x)
    {
        if (x.IsValid)
        {
            m_renderPipelines.Add(x);
        }

        return x;
    }

    public ComputePipelineHandle Own(ComputePipelineHandle x)
    {
        if (x.IsValid)
        {
            m_computePipelines.Add(x);
        }

        return x;
    }

    public IFence Own(IFence? x)
    {
        if (x != null)
        {
            m_fences.Add(x);
        }

        return x!;
    }

    public PipelineLayoutHandle Own(PipelineLayoutHandle x)
    {
        if (x.IsValid)
        {
            m_pipelineLayouts.Add(x);
        }

        return x;
    }

    public SamplerHandle Own(SamplerHandle x)
    {
        if (x.IsValid)
        {
            m_samplers.Add(x);
        }

        return x;
    }

    public BindGroupHandle Own(BindGroupHandle x)
    {
        if (x.IsValid)
        {
            m_bindGroups.Add(x);
        }

        return x;
    }

    public BindGroupLayoutHandle Own(BindGroupLayoutHandle x)
    {
        if (x.IsValid)
        {
            m_bindGroupLayouts.Add(x);
        }

        return x;
    }

    /// A buffer that passes validation, for tests that need a valid argument.
    public BufferHandle MakeBuffer(ulong size = 256)
    {
        BufferDesc desc = new BufferDesc();
        desc.Label = "ValidationFixture.MakeBuffer";
        desc.Size = size;
        if (RequireDevice().CreateBuffer(desc).TryGetValue(out BufferHandle buffer))
        {
            return Own(buffer);
        }

        return BufferHandle.Invalid;
    }

    public TextureHandle MakeTexture()
    {
        TextureDesc textureDesc = TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 64, 64);
        textureDesc.Label = "ValidationFixture.MakeTexture";
        if (RequireDevice().CreateTexture(textureDesc).TryGetValue(out TextureHandle t))
        {
            return Own(t);
        }

        return TextureHandle.Invalid;
    }

    /// An open render pass with one valid colour attachment, which is what most of the encoder
    /// rules need before they can be reached.
    public IRenderPassEncoder? BeginPass(out ICommandPool? pool, out ICommandEncoder? encoder)
    {
        pool = null;
        encoder = null;
        if (!RequireDevice().CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? createdPool))
        {
            return null;
        }

        pool = Own(createdPool);
        if (!pool.CreateEncoder().TryGetValue(out ICommandEncoder? createdEncoder))
        {
            return null;
        }

        encoder = createdEncoder;

        TextureHandle texture = MakeTexture();
        TextureViewDesc viewDesc = new TextureViewDesc();
        viewDesc.Label = "ValidationFixture.BeginPass";
        if (!RequireDevice().CreateTextureView(texture, viewDesc)
            .TryGetValue(out TextureViewHandle view))
        {
            return null;
        }

        _ = Own(view);

        RenderPassDesc desc = new RenderPassDesc();
        ColorAttachment attachment = new ColorAttachment();
        attachment.View = view;
        desc.ColorAttachments.Add(attachment);

        IRenderPassEncoder pass = encoder.BeginRenderPass(desc);
        Messages.Clear();
        return pass;
    }

    private void ReleaseDevice()
    {
        // A test that destroyed the device on purpose leaves the wrapper refusing every
        // operation, so the tidy-up goes to the INNER device there. Freeing through the wrapper
        // otherwise is what keeps a resource the test already destroyed from being freed twice:
        // it untracks, sees nothing, and does not forward.
        IDevice target = Device!;
        if ((Device is ValidatedDevice validated) && validated.IsDestroyed)
        {
            target = validated.Inner;
        }

        // Views before their textures, and pipelines before the modules they were built from.
        for (int i = 0; i < m_views.Count; i++)
        {
            TextureViewHandle view = m_views[i];
            target.DestroyTextureView(ref view);
        }

        for (int i = 0; i < m_textures.Count; i++)
        {
            TextureHandle texture = m_textures[i];
            target.DestroyTexture(ref texture);
        }

        for (int i = 0; i < m_renderPipelines.Count; i++)
        {
            RenderPipelineHandle pipeline = m_renderPipelines[i];
            target.DestroyRenderPipeline(ref pipeline);
        }

        for (int i = 0; i < m_computePipelines.Count; i++)
        {
            ComputePipelineHandle pipeline = m_computePipelines[i];
            target.DestroyComputePipeline(ref pipeline);
        }

        for (int i = 0; i < m_modules.Count; i++)
        {
            ShaderModuleHandle module = m_modules[i];
            target.DestroyShaderModule(ref module);
        }

        for (int i = 0; i < m_bindGroups.Count; i++)
        {
            BindGroupHandle group = m_bindGroups[i];
            target.DestroyBindGroup(ref group);
        }

        for (int i = 0; i < m_bindGroupLayouts.Count; i++)
        {
            BindGroupLayoutHandle layout = m_bindGroupLayouts[i];
            target.DestroyBindGroupLayout(ref layout);
        }

        for (int i = 0; i < m_pipelineLayouts.Count; i++)
        {
            PipelineLayoutHandle layout = m_pipelineLayouts[i];
            target.DestroyPipelineLayout(ref layout);
        }

        for (int i = 0; i < m_samplers.Count; i++)
        {
            SamplerHandle sampler = m_samplers[i];
            target.DestroySampler(ref sampler);
        }

        for (int i = 0; i < m_fences.Count; i++)
        {
            IFence? fence = m_fences[i];
            target.DestroyFence(ref fence);
        }

        for (int i = 0; i < m_buffers.Count; i++)
        {
            BufferHandle buffer = m_buffers[i];
            target.DestroyBuffer(ref buffer);
        }

        for (int i = 0; i < m_pools.Count; i++)
        {
            ICommandPool? pool = m_pools[i];
            target.DestroyCommandPool(ref pool);
        }

        if (ReferenceEquals(target, Device))
        {
            Device!.Destroy();
        }

        Device = null;
    }
}

/// Every suite here installs the PROCESS GLOBAL validation callback, so none of them may run
/// beside another: two at once would each capture the other's messages. The Beef's runner was
/// single threaded and needed nothing said.
[CollectionDefinition("Validation", DisableParallelization = true)]
public sealed class ValidationCollection
{
}
