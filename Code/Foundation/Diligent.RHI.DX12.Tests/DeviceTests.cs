using System;
using Diligent.Core;
using Xunit;

namespace Diligent.RHI.DX12.Tests;

/// The device: its queues, what it reports, and what it refuses.
///
/// The WebGPU backend's DeviceTests is the template; every case here is new. See PORT_STATUS
/// decision 24.
public sealed unsafe class DeviceTests
{
    [Fact]
    public void TheDeviceComesUpWithItsQueues()
    {
        DxBackend backend = new DxBackend();
        IDevice? device = DxTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable Direct3D 12 adapter on this machine");
            return;
        }

        try
        {
            Assert.Equal(DeviceType.DX12, device.Type);

            // DXIL, always: there is no other cook D3D12 accepts.
            Assert.Equal(ShaderFormat.DXIL, device.PreferredShaderFormat);

            // D3D12 and the RHI agree on clip space.
            Assert.False(device.NeedsClipSpaceYFlip);
            Assert.False(device.IsLost());

            // At least one graphics queue, whatever the description asked for.
            Assert.True(device.GetQueueCount(QueueType.Graphics) >= 1);
            Assert.NotNull(device.GetQueue(QueueType.Graphics, 0));

            device.WaitIdle();
            Assert.False(device.IsLost(), "and it survived an idle");
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// A queue index past the end falls back to GRAPHICS rather than answering nothing: IDevice
    /// declares the result non nullable, and the Beef could hand back null here.
    [Fact]
    public void AQueueIndexPastTheEndFallsBackToGraphics()
    {
        DxBackend backend = new DxBackend();
        IDevice? device = DxTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable Direct3D 12 adapter on this machine");
            return;
        }

        try
        {
            IQueue graphics = device.GetQueue(QueueType.Graphics, 0);
            Assert.NotNull(graphics);

            // Nothing asked for compute or transfer queues, so both fall back.
            Assert.Same(graphics, device.GetQueue(QueueType.Compute, 0));
            Assert.Same(graphics, device.GetQueue(QueueType.Transfer, 0));
            Assert.Same(graphics, device.GetQueue(QueueType.Graphics, 99));

            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// Format support is asked of the DRIVER per format rather than answered with one broad
    /// set, and the case that matters is the one with no DXGI spelling at all.
    [Fact]
    public void FormatSupportComesFromTheDriverAndAstcIsUnsupported()
    {
        DxBackend backend = new DxBackend();
        IDevice? device = DxTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable Direct3D 12 adapter on this machine");
            return;
        }

        try
        {
            // ASTC has no DXGI format, so the answer is Unsupported rather than a guess: a
            // caller told otherwise would upload and sample garbage.
            Assert.Equal(FormatSupport.Unsupported,
                device.GetFormatSupport(TextureFormat.ASTC4x4Unorm));
            Assert.Equal(FormatSupport.Unsupported,
                device.GetFormatSupport(TextureFormat.ASTC8x8UnormSrgb));
            Assert.Equal(FormatSupport.Unsupported,
                device.GetFormatSupport(TextureFormat.Undefined));

            // RGBA8 is renderable, samplable and blendable on anything that runs DX12.
            FormatSupport rgba8 = device.GetFormatSupport(TextureFormat.RGBA8Unorm);
            Assert.True(rgba8.HasFlag(FormatSupport.Texture));
            Assert.True(rgba8.HasFlag(FormatSupport.ColorAttachment));
            Assert.True(rgba8.HasFlag(FormatSupport.LinearFilter));
            Assert.True(rgba8.HasFlag(FormatSupport.BlendableColor));

            // And the depth format the engine defaults to is a depth attachment and NOT a
            // colour one.
            FormatSupport depth = device.GetFormatSupport(TextureFormat.Depth32Float);
            Assert.True(depth.HasFlag(FormatSupport.DepthStencil));
            Assert.False(depth.HasFlag(FormatSupport.ColorAttachment));

            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// Sample counts are asked per FORMAT on this backend, because D3D12 has no device wide
    /// mask, and a count counts only when every pass format supports it.
    [Fact]
    public void SampleCountsAgreeWithTheCeilingTheyReport()
    {
        DxBackend backend = new DxBackend();
        IDevice? device = DxTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable Direct3D 12 adapter on this machine");
            return;
        }

        try
        {
            // One is always supported, and the engine ceiling is four.
            Assert.True(device.SupportsSampleCount(1));
            uint max = device.MaxColorDepthSampleCount;
            Assert.True((max == 1) || (max == 2) || (max == 4), $"reported {max}");
            Assert.True(device.SupportsSampleCount(max));

            // Anything above the reported ceiling is refused, and so is a non power of two.
            if (max < 4)
            {
                Assert.False(device.SupportsSampleCount(4));
            }

            Assert.False(device.SupportsSampleCount(3));
            Assert.False(device.SupportsSampleCount(8), "8x is out of scope");

            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// The local memory budget, which comes from IDXGIAdapter3 rather than from D3D12.
    [Fact]
    public void TheMemoryBudgetIsReadFromDxgi()
    {
        DxBackend backend = new DxBackend();
        IDevice? device = DxTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable Direct3D 12 adapter on this machine");
            return;
        }

        try
        {
            // DXGI 1.4 is the floor this backend builds against, so the query is there.
            Assert.True(device.MemoryBudget(out ulong budget, out ulong used));
            Assert.True(budget > 0, "a device reports some budget");
            Assert.True(used <= budget + budget,
                "and this process uses a plausible share of it");

            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// A pipeline statistics query resolves to D3D12's own eleven counter record, and a SHORT
    /// buffer is refused rather than read as one.
    [Fact]
    public void PipelineStatisticsDecodeFromTheRecordAndRefuseAShortBuffer()
    {
        DxBackend backend = new DxBackend();
        IDevice? device = DxTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable Direct3D 12 adapter on this machine");
            return;
        }

        try
        {
            uint size = device.QueryResultSize(QueryType.PipelineStatistics);
            Assert.True(size > 8, "a statistics record is bigger than a timestamp");
            Assert.Equal(8u, device.QueryResultSize(QueryType.Timestamp));
            Assert.Equal(8u, device.QueryResultSize(QueryType.Occlusion));

            // A buffer too small for the record answers zeros rather than reading past it,
            // which the Beef's raw pointer could not check.
            PipelineStatistics shortRead =
                device.DecodePipelineStatistics(new byte[size - 1]);
            Assert.Equal(0UL, shortRead.InputVertices);
            Assert.Equal(0UL, shortRead.FragmentInvocations);

            // A full one, written as the eleven ulongs D3D12 answers, decodes in order: the
            // first three and the sixth, seventh and eighth are what the RHI names.
            byte[] record = new byte[size];
            Span<ulong> fields = System.Runtime.InteropServices.MemoryMarshal
                .Cast<byte, ulong>(record);
            for (int i = 0; i < fields.Length; i++)
            {
                fields[i] = (ulong)(i + 1);
            }

            PipelineStatistics decoded = device.DecodePipelineStatistics(record);
            Assert.Equal(1UL, decoded.InputVertices);
            Assert.Equal(2UL, decoded.InputPrimitives);
            Assert.Equal(3UL, decoded.VertexInvocations);

            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// What D3D12 cannot do is refused at creation rather than handed back as something that
    /// does not work, which is the same claim the WebGPU suite makes of its own gaps.
    [Fact]
    public void WhatTheDeviceCannotDoFailsHonestly()
    {
        DxBackend backend = new DxBackend();
        IDevice? device = DxTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable Direct3D 12 adapter on this machine");
            return;
        }

        try
        {
            // A format with no DXGI spelling cannot be a texture.
            Assert.True(device
                .CreateTexture(TextureDesc.RenderTarget(TextureFormat.ASTC4x4Unorm, 4, 4))
                .IsError, "a format DX12 does not have is refused");

            // A mesh or ray tracing pipeline on a device without the tier is refused by the
            // device rather than attempted and failed by the driver.
            if (!device.Features.MeshShaders)
            {
                Assert.True(device.CreateMeshPipeline(new MeshPipelineDesc()).IsError);
            }

            if (!device.Features.RayTracing)
            {
                Assert.True(device.CreateAccelStruct(new AccelStructDesc()).IsError);
                Assert.True(device
                    .CreateRayTracingPipeline(new RayTracingPipelineDesc()).IsError);
            }

            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }
}
