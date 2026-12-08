using System;
using Xunit;

namespace Diligent.RHI.WebGPU.Tests;

/// The resources a device makes, and the things it refuses.
///
/// A refusal here is the point of the case as much as a success is: where WebGPU has no shape
/// for something, the backend fails rather than quietly handing back a stand in.
///
/// It takes the shared collection: WebGpuDiagnostics counts uncaptured errors PROCESS
/// WIDE, so a suite that deliberately provokes a refusal must not run beside one that
/// reads the count. Beef's runner was single threaded and needed none of this.
[Collection(SharedGlobals.Name)]
public sealed unsafe class ResourceTests
{
    [Fact]
    public void ACpuToGpuBufferMapsThroughItsShadow()
    {
        WebGpuBackend backend = new WebGpuBackend();
        IDevice? device = WebGpuTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable WebGPU adapter on this machine");
            return;
        }

        try
        {
            BufferDesc desc = new BufferDesc
            {
                Size = 256,
                Usage = BufferUsage.Uniform | BufferUsage.CopyDst,
                Memory = MemoryLocation.CpuToGpu,
            };

            Assert.True(device.CreateBuffer(desc).TryGetValue(out BufferHandle buffer));

            void* mapped = device.Map(buffer);
            Assert.True(mapped != null, "Map hands out the CPU shadow");
            new Span<byte>(mapped, 256).Fill(0xAB);

            // A queue ordered upload; a bad one would log GPU validation.
            device.Unmap(buffer);

            device.WaitIdle();
            Assert.False(device.IsLost());

            // GpuOnly has no host view, by contract.
            BufferDesc gpuOnly = new BufferDesc
            {
                Size = 64,
                Usage = BufferUsage.Storage,
                Memory = MemoryLocation.GpuOnly,
            };

            Assert.True(device.CreateBuffer(gpuOnly).TryGetValue(
                out BufferHandle deviceLocal));
            Assert.True(device.Map(deviceLocal) == null,
                "a GpuOnly buffer has no host view");

            device.DestroyBuffer(ref deviceLocal);
            device.DestroyBuffer(ref buffer);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    [Fact]
    public void ATextureTakesAViewAndAnUnknownFormatIsRefused()
    {
        WebGpuBackend backend = new WebGpuBackend();
        IDevice? device = WebGpuTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable WebGPU adapter on this machine");
            return;
        }

        try
        {
            Assert.True(device
                .CreateTexture(TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 64, 64))
                .TryGetValue(out TextureHandle texture));

            TextureViewDesc viewDesc = new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
            };

            Assert.True(device.CreateTextureView(texture, viewDesc).TryGetValue(
                out TextureViewHandle view));
            Assert.Equal(texture, device.TextureOf(view));

            // 16 bit norms have no core WebGPU equivalent, so creation FAILS rather than
            // quietly substituting a format that would render wrong.
            Assert.True(device
                .CreateTexture(TextureDesc.RenderTarget(TextureFormat.RGBA16Unorm, 4, 4))
                .IsError, "a format WebGPU does not have is refused");

            device.DestroyTextureView(ref view);
            device.DestroyTexture(ref texture);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// Anisotropy is only legal with linear filtering in WebGPU, so a nearest sampler asking
    /// for 8x has to be CLAMPED rather than passed through to abort the device.
    [Fact]
    public void ANearestSamplerWithAnisotropyIsClamped()
    {
        WebGpuBackend backend = new WebGpuBackend();
        IDevice? device = WebGpuTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable WebGPU adapter on this machine");
            return;
        }

        try
        {
            SamplerDesc desc = new SamplerDesc
            {
                MinFilter = FilterMode.Nearest,
                MaxAnisotropy = 8,
            };

            Assert.True(device.CreateSampler(desc).TryGetValue(out SamplerHandle sampler),
                "the backend clamps rather than failing validation");

            device.WaitIdle();
            Assert.False(device.IsLost(), "and the device survived it");

            device.DestroySampler(ref sampler);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// The non SPIR-V ingestion branch: which path a module takes is decided by LOOKING at the
    /// code for the SPIR-V magic, so plain WGSL text has to land as WGSL.
    [Fact]
    public void AWgslModuleCompiles()
    {
        WebGpuBackend backend = new WebGpuBackend();
        IDevice? device = WebGpuTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable WebGPU adapter on this machine");
            return;
        }

        try
        {
            // A u8 literal, so the bytes are UTF-8 with no conversion: Beef took its
            // string's own pointer, which was already UTF-8.
            ReadOnlySpan<byte> wgsl =
                "@vertex fn main() -> @builtin(position) vec4f { return vec4f(0.0); }"u8;

            ShaderModuleDesc desc = new ShaderModuleDesc
            {
                Code = wgsl.ToArray(),
            };

            Assert.True(device.CreateShaderModule(desc).TryGetValue(
                out ShaderModuleHandle module));

            device.DestroyShaderModule(ref module);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// Where WebGPU has no shape for something, the answer is a failure rather than an object
    /// that does not work. These are the three the RHI can ask for and WebGPU cannot serve.
    [Fact]
    public void WhatWebGpuCannotDoFailsHonestly()
    {
        WebGpuBackend backend = new WebGpuBackend();
        IDevice? device = WebGpuTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable WebGPU adapter on this machine");
            return;
        }

        try
        {
            // An EMPTY desc is a zero sized buffer, which is a validation error rather than
            // wgpu's "invalid object" handed back as if it worked.
            Assert.True(device.CreateBuffer(new BufferDesc()).IsError,
                "a zero sized buffer is refused");

            // Pipeline statistics are not in core WebGPU.
            QuerySetDesc statistics = new QuerySetDesc
            {
                Type = QueryType.PipelineStatistics,
                Count = 1,
            };

            Assert.True(device.CreateQuerySet(statistics).IsError,
                "pipeline statistics have no WebGPU shape");

            // And neither are mesh shaders, which take IDevice's refusing default.
            Assert.True(device.CreateMeshPipeline(new MeshPipelineDesc()).IsError);

            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }
}
