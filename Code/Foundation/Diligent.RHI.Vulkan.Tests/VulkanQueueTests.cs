using System;
using Diligent.RHI;
using Diligent.RHI.Vulkan;
using Evergine.Bindings.Vulkan;
using Xunit;

namespace Diligent.RHI.Vulkan.Tests;

/// Queue family rules: a barrier may only name stages the recording family can execute.
///
/// Found by running the MultiQueue sample on a real dedicated compute queue, where the
/// shared state mapping's ALL_GRAPHICS made every barrier invalid. The mask itself is pure
/// and is pinned exactly; the device cases need an adapter and skip without one.
[Collection("Vulkan")]
public class VulkanQueueTests
{
    /// A graphics family executes everything, so nothing is taken away.
    [Fact]
    public void AGraphicsQueueKeepsEveryStage()
    {
        VkPipelineStageFlags2 shaderAccess =
            VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_GRAPHICS_BIT
            | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_COMPUTE_SHADER_BIT;
        Assert.Equal(shaderAccess,
            VulkanBarrierHelper.MaskStagesForQueue(shaderAccess, QueueType.Graphics));
    }

    /// The whole point: on a compute only family the graphics half goes and the compute
    /// half stays.
    [Fact]
    public void AComputeQueueLosesTheGraphicsStages()
    {
        VkPipelineStageFlags2 shaderAccess =
            VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_GRAPHICS_BIT
            | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_COMPUTE_SHADER_BIT;
        Assert.Equal(VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_COMPUTE_SHADER_BIT,
            VulkanBarrierHelper.MaskStagesForQueue(shaderAccess, QueueType.Compute));
    }

    /// A transfer family executes no shader stage at all, but the transfer stage survives.
    [Fact]
    public void ATransferQueueKeepsOnlyTheTransferStages()
    {
        VkPipelineStageFlags2 mixed =
            VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_GRAPHICS_BIT
            | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_COMPUTE_SHADER_BIT
            | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_TRANSFER_BIT;
        Assert.Equal(VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_TRANSFER_BIT,
            VulkanBarrierHelper.MaskStagesForQueue(mixed, QueueType.Transfer));
    }

    /// A mask the cut would EMPTY, a render target state on a compute queue, becomes
    /// ALL_COMMANDS. Valid on every family and merely stronger; a zero mask is invalid.
    [Fact]
    public void AMaskTheCutWouldEmptyBecomesAllCommands()
    {
        Assert.Equal(VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_COMMANDS_BIT,
            VulkanBarrierHelper.MaskStagesForQueue(
                VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_COLOR_ATTACHMENT_OUTPUT_BIT,
                QueueType.Compute));
    }

    /// Zero in, zero out: what an empty mask means is the caller's decision, not this one's.
    [Fact]
    public void AnEmptyMaskIsLeftEmpty() =>
        Assert.Equal((VkPipelineStageFlags2)0,
            VulkanBarrierHelper.MaskStagesForQueue(0, QueueType.Compute));

    /// Ray tracing and indirect stages are legal on a compute family and survive the cut.
    [Fact]
    public void RayTracingStagesSurviveOnAComputeQueue()
    {
        VkPipelineStageFlags2 rayTracing = VkPipelineStageFlags2
            .VK_PIPELINE_STAGE_2_ACCELERATION_STRUCTURE_BUILD_BIT_KHR
            | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_RAY_TRACING_SHADER_BIT_KHR
            | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_DRAW_INDIRECT_BIT;
        Assert.Equal(rayTracing,
            VulkanBarrierHelper.MaskStagesForQueue(rayTracing, QueueType.Compute));
    }

    /// The ACCESS mask is cut the same way, which cutting the stages alone does not cover.
    ///
    /// This is the second half of the same defect: with only the stage cut, a
    /// VertexBuffer to ShaderWrite transition on a compute queue kept
    /// VERTEX_ATTRIBUTE_READ while its stages collapsed to ALL_COMMANDS, and ALL_COMMANDS
    /// expands PER FAMILY, so the compute expansion supports no such access.
    [Fact]
    public void AComputeQueueLosesTheGraphicsOnlyAccesses()
    {
        VkAccessFlags2 vertexRead = VkAccessFlags2.VK_ACCESS_2_VERTEX_ATTRIBUTE_READ_BIT
            | VkAccessFlags2.VK_ACCESS_2_SHADER_WRITE_BIT;
        Assert.Equal(VkAccessFlags2.VK_ACCESS_2_SHADER_WRITE_BIT,
            VulkanBarrierHelper.MaskAccessForQueue(vertexRead, QueueType.Compute));
        Assert.Equal(vertexRead,
            VulkanBarrierHelper.MaskAccessForQueue(vertexRead, QueueType.Graphics));
    }

    /// A transfer family supports no shader access at all, and an access mask cut to
    /// nothing is LEGAL: it is an execution dependency with no memory dependency.
    [Fact]
    public void ATransferQueueCanBeLeftWithNoAccessAtAll()
    {
        Assert.Equal((VkAccessFlags2)0, VulkanBarrierHelper.MaskAccessForQueue(
            VkAccessFlags2.VK_ACCESS_2_SHADER_READ_BIT, QueueType.Transfer));
        Assert.Equal(VkAccessFlags2.VK_ACCESS_2_TRANSFER_WRITE_BIT,
            VulkanBarrierHelper.MaskAccessForQueue(
                VkAccessFlags2.VK_ACCESS_2_TRANSFER_WRITE_BIT, QueueType.Transfer));
    }

    /// The pair is cut TOGETHER, because masking one without the other produces exactly the
    /// mismatch the layers reject.
    [Fact]
    public void MaskingCutsBothHalvesOfTheStageAccessPair()
    {
        // What ResourceState.VertexBuffer maps to.
        StageAccess pair = default;
        pair.StageMask = VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_VERTEX_INPUT_BIT;
        pair.AccessMask = VkAccessFlags2.VK_ACCESS_2_VERTEX_ATTRIBUTE_READ_BIT;

        StageAccess cut = VulkanBarrierHelper.MaskForQueue(pair, QueueType.Compute);

        // The stage had nothing a compute family can run, so it widened to ALL_COMMANDS.
        Assert.Equal(VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_COMMANDS_BIT,
            cut.StageMask);

        // And the access went with it, rather than being left behind unsupported.
        Assert.Equal((VkAccessFlags2)0, cut.AccessMask);
    }

    /// A requested compute queue is granted exactly when the adapter HAS a compute only
    /// family, and a shader access barrier recorded on it finishes cleanly.
    ///
    /// The pure cases pin the mask; this drives the real path, so a driver rejection or a
    /// crash shows up here. The backend is created WITH the layers on, so a bad mask also
    /// prints its VUID alongside the run, though nothing here can fail the test on it.
    [Fact]
    public void AComputeQueueRecordsAShaderBarrierCleanly()
    {
        if (!VulkanRhi.CreateBackend(true).TryGetValue(out IBackend? backend))
        {
            Assert.Skip("no Vulkan");
        }

        try
        {
            ReadOnlySpan<IAdapter> adapters = backend!.EnumerateAdapters();
            if (adapters.IsEmpty)
            {
                Assert.Skip("no Vulkan adapter");
            }

            DeviceDesc desc = new DeviceDesc();
            desc.GraphicsQueueCount = 1;
            desc.ComputeQueueCount = 1;
            if (!adapters[0].CreateDevice(desc).TryGetValue(out IDevice? device))
            {
                Assert.Skip("no Vulkan device");
            }

            try
            {
                Assert.True(device!.GetQueueCount(QueueType.Graphics) >= 1);
                if (device.GetQueueCount(QueueType.Compute) == 0)
                {
                    Assert.Skip("the adapter has no compute only family");
                }

                Assert.True(device.CreateCommandPool(QueueType.Compute)
                    .TryGetValue(out ICommandPool? pool));
                Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

                // ShaderWrite to ShaderRead: the state whose mapping names ALL_GRAPHICS.
                MemoryBarrier memoryBarrier = new MemoryBarrier();
                memoryBarrier.OldState = ResourceState.ShaderWrite;
                memoryBarrier.NewState = ResourceState.ShaderRead;
                MemoryBarrier[] memoryBarriers = [memoryBarrier];

                // The sample's exact hand over: a vertex buffer given to compute as storage.
                // This is the barrier that carries VERTEX_ATTRIBUTE_READ onto a compute
                // family, which the stage cut alone does not remove.
                BufferDesc bufferDesc = new BufferDesc();
                bufferDesc.Size = 256;
                bufferDesc.Usage = BufferUsage.Vertex | BufferUsage.Storage;
                bufferDesc.Label = "queue_test_vertices";
                Assert.True(device.CreateBuffer(bufferDesc)
                    .TryGetValue(out BufferHandle buffer));

                BufferBarrier bufferBarrier = new BufferBarrier();
                bufferBarrier.Buffer = buffer;
                bufferBarrier.OldState = ResourceState.VertexBuffer;
                bufferBarrier.NewState = ResourceState.ShaderWrite;
                BufferBarrier[] bufferBarriers = [bufferBarrier];

                BarrierGroup group = new BarrierGroup();
                group.MemoryBarriers = memoryBarriers;
                group.BufferBarriers = bufferBarriers;
                encoder!.Barrier(group);

                Assert.NotNull(encoder.Finish());

                pool.DestroyEncoder(ref encoder);
                device.DestroyBuffer(ref buffer);
                device.DestroyCommandPool(ref pool);
            }
            finally
            {
                device!.Destroy();
            }
        }
        finally
        {
            backend!.Destroy();
        }
    }

    /// ShaderRead | ShaderWrite (the render graph's ReadWriteStorage) was tested for its
    /// read first and took SHADER_READ_ONLY_OPTIMAL, a layout a storage write may not use.
    [Fact]
    public void AStorageImageReadAndWrittenTakesTheGeneralLayout()
    {
        Assert.Equal(VkImageLayout.VK_IMAGE_LAYOUT_GENERAL,
            VulkanBarrierHelper.GetImageLayout(
                ResourceState.ShaderRead | ResourceState.ShaderWrite,
                TextureFormat.RGBA16Float));
        Assert.Equal(VkImageLayout.VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL,
            VulkanBarrierHelper.GetImageLayout(ResourceState.ShaderRead,
                TextureFormat.RGBA16Float));
    }

    /// A buffer destroyed after commands naming it were recorded lives until those commands
    /// ran: the commands copy into it and it is destroyed before they are submitted, so its
    /// memory stays until the queue's timeline passes their submission, and goes after.
    [Fact]
    public void ABufferDestroyedAfterCommandsNamingItWereRecordedLivesUntilTheyRan()
    {
        if (!VulkanRhi.CreateBackend(false).TryGetValue(out IBackend? backend))
        {
            Assert.Skip("no Vulkan");
        }

        try
        {
            ReadOnlySpan<IAdapter> adapters = backend!.EnumerateAdapters();
            if (adapters.IsEmpty)
            {
                Assert.Skip("no Vulkan adapter");
            }

            if (!adapters[0].CreateDevice(new DeviceDesc())
                .TryGetValue(out IDevice? device))
            {
                Assert.Skip("no Vulkan device");
            }

            try
            {
                BufferDesc desc = new BufferDesc();
                desc.Size = 4096;
                desc.Memory = MemoryLocation.CpuToGpu;
                desc.Usage = BufferUsage.CopySrc;
                desc.Label = "VulkanQueueTests.lifetime.src";
                Assert.True(device!.CreateBuffer(desc)
                    .TryGetValue(out BufferHandle source));
                desc.Memory = MemoryLocation.GpuOnly;
                desc.Usage = BufferUsage.CopyDst;
                desc.Label = "VulkanQueueTests.lifetime.dst";
                Assert.True(device.CreateBuffer(desc)
                    .TryGetValue(out BufferHandle destination));
                ulong held = device.Counters().BufferBytes;

                Assert.True(device.CreateCommandPool(QueueType.Graphics)
                    .TryGetValue(out ICommandPool? pool));
                Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
                encoder!.CopyBufferToBuffer(source, 0, destination, 0, 4096);
                BufferHandle kept = destination;
                device.DestroyBuffer(ref destination);
                Assert.Null(device.Describe(kept)); // stale at once

                // Its memory stays: the recording names it.
                Assert.Equal(held, device.Counters().BufferBytes);
                ICommandBuffer commandBuffer = encoder.Finish();
                pool.DestroyEncoder(ref encoder);

                // Finished, not submitted.
                Assert.Equal(held, device.Counters().BufferBytes);
                ICommandBuffer[] commandBuffers = [commandBuffer];
                device.GetQueue(QueueType.Graphics, 0).Submit(commandBuffers);

                // The timeline passes the submission.
                device.WaitIdle();
                Assert.True(device.Counters().BufferBytes < held, "freed");

                device.DestroyCommandPool(ref pool);
                device.DestroyBuffer(ref source);
            }
            finally
            {
                device!.Destroy();
            }
        }
        finally
        {
            backend!.Destroy();
        }
    }
}
