using System;
using System.Runtime.InteropServices;
using Diligent.RHI;
using Diligent.RHI.Vulkan;
using Xunit;

namespace Diligent.RHI.Vulkan.Tests;

/// Acceleration structures built by the real driver.
///
/// The geometry is described in a form the driver accepts, the device addresses resolve,
/// and both builds run clean under the validation layers.
///
/// KNOWN LIMIT: AccelStructDesc carries no geometry and no size, so
/// CreateAccelStruct cannot query a build size and allocates a flat 256 KB instead. That
/// covers the structures here and everything the engine builds today, but a structure whose
/// build needs more FAILS, and the build call is where it surfaces. Closing it needs a
/// sizing query on the RHI surface, which touches every backend rather than this one.
[Collection("Vulkan")]
public unsafe class VulkanRayTracingTests : IClassFixture<VulkanFullFeatureFixture>
{
    private readonly VulkanFullFeatureFixture m_fixture;

    public VulkanRayTracingTests(VulkanFullFeatureFixture fixture) => m_fixture = fixture;

    /// The device, or a skip where it cannot trace.
    private IDevice Require()
    {
        IDevice device = m_fixture.Require();
        if (!device.Features.RayTracing)
        {
            Assert.Skip("this device has no ray tracing");
        }

        return device;
    }

    /// A buffer holding `data`, created for the address-taking a build needs.
    private static BufferHandle MakeInputBuffer(IDevice device, ReadOnlySpan<byte> data)
    {
        BufferDesc desc = new BufferDesc();
        desc.Label = "VulkanRayTracingTests.MakeInputBuffer";
        desc.Size = (ulong)data.Length;
        desc.Usage = BufferUsage.AccelStructInput | BufferUsage.CopyDst;

        // Host visible, so the test can fill it without a transfer and the build reads
        // exactly what was written.
        desc.Memory = MemoryLocation.CpuToGpu;
        if (!device.CreateBuffer(desc).TryGetValue(out BufferHandle buffer))
        {
            return BufferHandle.Invalid;
        }

        void* mapped = device.Map(buffer);
        if (mapped != null)
        {
            data.CopyTo(new Span<byte>(mapped, data.Length));
        }

        return buffer;
    }

    private static BufferHandle MakeScratchBuffer(IDevice device, ulong size)
    {
        BufferDesc desc = new BufferDesc();
        desc.Label = "VulkanRayTracingTests.MakeScratchBuffer";
        desc.Size = size;
        desc.Usage = BufferUsage.AccelStructScratch;
        desc.Memory = MemoryLocation.GpuOnly;
        return device.CreateBuffer(desc).TryGetValue(out BufferHandle buffer)
            ? buffer
            : BufferHandle.Invalid;
    }

    /// One triangle into a bottom level structure, and that structure into a top level one
    /// through a single instance.
    ///
    /// Both levels in one test because a top level build is only meaningful over a bottom
    /// level that exists, and the instance record carries the bottom level's device address,
    /// which is the piece most likely to be wrong.
    [Fact]
    public void ABottomAndTopLevelStructureBuild()
    {
        IDevice device = Require();

        float[] vertices =
        [
            0.0f, 0.5f, 0.0f,
            -0.5f, -0.5f, 0.0f,
            0.5f, -0.5f, 0.0f,
        ];
        uint[] indices = [0, 1, 2];

        BufferHandle vertexBuffer =
            MakeInputBuffer(device, MemoryMarshal.AsBytes<float>(vertices));
        BufferHandle indexBuffer =
            MakeInputBuffer(device, MemoryMarshal.AsBytes<uint>(indices));
        Assert.True(vertexBuffer.IsValid && indexBuffer.IsValid,
            "the geometry buffers were made");

        AccelStructDesc bottomDesc = new AccelStructDesc();
        bottomDesc.Type = AccelStructType.BottomLevel;
        Assert.True(device.CreateAccelStruct(bottomDesc)
            .TryGetValue(out AccelStructHandle bottom));
        Assert.True(device.DeviceAddress(bottom) != 0,
            "a built structure is reachable by address");

        AccelStructDesc topDesc = new AccelStructDesc();
        topDesc.Type = AccelStructType.TopLevel;
        Assert.True(device.CreateAccelStruct(topDesc)
            .TryGetValue(out AccelStructHandle top));
        Assert.True(device.DeviceAddress(top) != 0);

        BufferHandle scratch = MakeScratchBuffer(device, 1 << 20);
        Assert.True(scratch.IsValid);

        // VkAccelerationStructureInstanceKHR laid out by hand: the RHI has no type for it,
        // since the record is a Vulkan and DXR ABI rather than an RHI concept.
        // A row-major 3x4 transform, then packed index/mask/offset/flags, then the bottom
        // level's device address.
        byte[] instance = new byte[64];
        float[] transform =
        [
            1, 0, 0, 0,
            0, 1, 0, 0,
            0, 0, 1, 0,
        ];
        MemoryMarshal.AsBytes<float>(transform).CopyTo(instance);

        // instanceCustomIndex in the low 24 bits, mask 0xFF in the high 8: a zero mask
        // would make the instance invisible to every ray.
        BitConverter.TryWriteBytes(instance.AsSpan(48), 0xFF000000u);

        // instanceShaderBindingTableRecordOffset in the low 24 bits and flags in the high 8,
        // both zero here.
        BitConverter.TryWriteBytes(instance.AsSpan(52), 0u);

        // The bottom level structure this instance refers to, by ADDRESS: the field the
        // build actually follows, and the one a wrong build gets wrong.
        BitConverter.TryWriteBytes(instance.AsSpan(56), device.DeviceAddress(bottom));

        BufferHandle instanceBuffer = MakeInputBuffer(device, instance);
        Assert.True(instanceBuffer.IsValid);

        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

        IRayTracingEncoderExt? rayTracing = encoder as IRayTracingEncoderExt;
        Assert.NotNull(rayTracing);

        AccelStructGeometryTriangles triangles = new AccelStructGeometryTriangles();
        triangles.VertexBuffer = vertexBuffer;
        triangles.VertexCount = 3;
        triangles.VertexStride = sizeof(float) * 3;
        triangles.VertexFormat = VertexFormat.Float32x3;
        triangles.IndexBuffer = indexBuffer;
        triangles.IndexCount = 3;
        triangles.IndexFormat = IndexFormat.UInt32;

        AccelStructGeometryTriangles[] geometry = [triangles];
        rayTracing.BuildBottomLevelAccelStruct(bottom, scratch, 0, geometry, default);

        // The top level build READS the bottom level, so it has to wait for it.
        encoder!.TransitionBuffer(scratch, ResourceState.ShaderWrite,
            ResourceState.ShaderRead);
        rayTracing.BuildTopLevelAccelStruct(top, scratch, 0, instanceBuffer, 0, 1);

        IQueue queue = device.GetQueue(QueueType.Graphics);
        Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
        ICommandBuffer[] buffers = [encoder.Finish()];
        queue.Submit(buffers, fence!, 1);
        Assert.True(fence!.Wait(1), "both builds completed on the GPU");
        Assert.False(device.IsLost(), "and the device survived them");

        device.DestroyFence(ref fence);
        pool.DestroyEncoder(ref encoder);
        device.DestroyCommandPool(ref pool);
        device.DestroyAccelStruct(ref top);
        device.DestroyAccelStruct(ref bottom);
        device.DestroyBuffer(ref instanceBuffer);
        device.DestroyBuffer(ref scratch);
        device.DestroyBuffer(ref indexBuffer);
        device.DestroyBuffer(ref vertexBuffer);
    }
}
