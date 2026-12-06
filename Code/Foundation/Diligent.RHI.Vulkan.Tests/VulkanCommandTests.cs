using System;
using System.Runtime.InteropServices;
using Diligent.RHI;
using Diligent.RHI.Vulkan;
using Evergine.Bindings.Vulkan;
using Xunit;

namespace Diligent.RHI.Vulkan.Tests;

/// The command tier end to end on the real GPU: staged upload, recorded work, submission,
/// timeline wait, readback.
///
/// These are the only tests that prove the pieces AGREE. Each tier passes on its own with a
/// pool that hands out handles nothing submits and a pipeline nothing dispatches; a number
/// that comes back doubled could only have come from every one of them working.
[Collection("Vulkan")]
public unsafe class VulkanCommandTests : IClassFixture<VulkanFullFeatureFixture>
{
    /// The compute shader's local size, so one dispatch covers the whole buffer.
    private const int ElementCount = 64;

    private readonly VulkanFullFeatureFixture m_fixture;

    public VulkanCommandTests(VulkanFullFeatureFixture fixture) => m_fixture = fixture;

    /// A transfer batch stages a buffer's contents and a copy brings them back unchanged.
    ///
    /// Separate from the compute round trip so a failure says WHICH half broke: the upload
    /// path, or the dispatch on top of it.
    [Fact]
    public void AStagedUploadArrivesInTheBuffer()
    {
        IDevice device = m_fixture.Require();

        IQueue queue = device.GetQueue(QueueType.Graphics);
        Assert.NotNull(queue);

        uint[] source = new uint[ElementCount];
        for (int i = 0; i < ElementCount; i++)
        {
            source[i] = (uint)(i + 1);
        }

        BufferDesc storageDesc = new BufferDesc();
        storageDesc.Label = "VulkanCommandTests.AStagedUploadArrivesInTheBuffer";
        storageDesc.Size = ElementCount * sizeof(uint);
        storageDesc.Usage = BufferUsage.CopyDst | BufferUsage.CopySrc;
        storageDesc.Memory = MemoryLocation.GpuOnly;
        Assert.True(device.CreateBuffer(storageDesc).TryGetValue(out BufferHandle storage));

        BufferDesc readbackDesc = new BufferDesc();
        readbackDesc.Label = "VulkanCommandTests.AStagedUploadArrivesInTheBuffer";
        readbackDesc.Size = storageDesc.Size;
        readbackDesc.Usage = BufferUsage.CopyDst;
        readbackDesc.Memory = MemoryLocation.GpuToCpu;
        Assert.True(device.CreateBuffer(readbackDesc).TryGetValue(out BufferHandle readback));

        Assert.True(queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch));
        batch!.WriteBuffer(storage, 0, MemoryMarshal.AsBytes<uint>(source));
        Assert.True(batch.Submit().IsOk, "the staged write submitted and completed");

        CopyBack(device, queue, storage, readback, storageDesc.Size);

        uint* mapped = (uint*)device.Map(readback);
        Assert.True(mapped != null, "a GpuToCpu buffer is mapped");
        for (int i = 0; i < ElementCount; i++)
        {
            Assert.Equal((uint)(i + 1), mapped[i]);
        }

        device.Unmap(readback);

        queue.DestroyTransferBatch(ref batch);
        device.DestroyBuffer(ref readback);
        device.DestroyBuffer(ref storage);
    }

    /// Upload, dispatch, read back: the value comes back DOUBLED, which the shader can only
    /// produce by having read what the transfer batch wrote.
    [Fact]
    public void ADispatchDoublesTheUploadedData()
    {
        IDevice device = m_fixture.Require();

        // A dedicated compute queue where the device has one, the graphics queue otherwise:
        // either can run the dispatch and the copy that follows it.
        IQueue queue = device.GetQueue(QueueType.Compute)
            ?? device.GetQueue(QueueType.Graphics);
        Assert.NotNull(queue);

        uint[] source = new uint[ElementCount];
        for (int i = 0; i < ElementCount; i++)
        {
            source[i] = (uint)(i + 1);
        }

        ulong byteSize = (ulong)(ElementCount * sizeof(uint));

        BufferDesc storageDesc = new BufferDesc();
        storageDesc.Label = "VulkanCommandTests.ADispatchDoublesTheUploadedData";
        storageDesc.Size = byteSize;
        storageDesc.Usage =
            BufferUsage.Storage | BufferUsage.CopyDst | BufferUsage.CopySrc;
        storageDesc.Memory = MemoryLocation.GpuOnly;
        Assert.True(device.CreateBuffer(storageDesc).TryGetValue(out BufferHandle storage));

        BufferDesc readbackDesc = new BufferDesc();
        readbackDesc.Label = "VulkanCommandTests.ADispatchDoublesTheUploadedData";
        readbackDesc.Size = byteSize;
        readbackDesc.Usage = BufferUsage.CopyDst;
        readbackDesc.Memory = MemoryLocation.GpuToCpu;
        Assert.True(device.CreateBuffer(readbackDesc).TryGetValue(out BufferHandle readback));

        // Upload first, so the dispatch has something to double.
        Assert.True(queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch));
        batch!.WriteBuffer(storage, 0, MemoryMarshal.AsBytes<uint>(source));
        Assert.True(batch.Submit().IsOk);

        ShaderModuleDesc moduleDesc = new ShaderModuleDesc();
        moduleDesc.Label = "VulkanCommandTests.ADispatchDoublesTheUploadedData";
        moduleDesc.Code = TestShaders.ComputeDouble;
        Assert.True(device.CreateShaderModule(moduleDesc)
            .TryGetValue(out ShaderModuleHandle module));

        // Register u0: the backend applies the UAV shift, landing it on binding 200, which
        // is what the shader was compiled against.
        BindGroupLayoutEntry[] entries =
            [BindGroupLayoutEntry.StorageBuffer(0, ShaderStage.Compute)];
        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc();
        layoutDesc.Label = "VulkanCommandTests.ADispatchDoublesTheUploadedData";
        layoutDesc.Entries = entries;
        Assert.True(device.CreateBindGroupLayout(layoutDesc)
            .TryGetValue(out BindGroupLayoutHandle bindLayout));

        BindGroupEntry[] bindEntries =
            [BindGroupEntry.BufferEntry(storage, 0, byteSize)];
        BindGroupDesc groupDesc = new BindGroupDesc();
        groupDesc.Label = "VulkanCommandTests.ADispatchDoublesTheUploadedData";
        groupDesc.Layout = bindLayout;
        groupDesc.Entries = bindEntries;
        Assert.True(device.CreateBindGroup(groupDesc)
            .TryGetValue(out BindGroupHandle bindGroup));

        BindGroupLayoutHandle[] setLayouts = [bindLayout];
        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc();
        pipelineLayoutDesc.Label = "VulkanCommandTests.ADispatchDoublesTheUploadedData";
        pipelineLayoutDesc.BindGroupLayouts = setLayouts;
        Assert.True(device.CreatePipelineLayout(pipelineLayoutDesc)
            .TryGetValue(out PipelineLayoutHandle pipelineLayout));

        ComputePipelineDesc pipelineDesc = new ComputePipelineDesc();
        pipelineDesc.Label = "VulkanCommandTests.ADispatchDoublesTheUploadedData";
        pipelineDesc.Layout = pipelineLayout;
        pipelineDesc.Compute = new ProgrammableStage(module, "main", ShaderStage.Compute);
        Assert.True(device.CreateComputePipeline(pipelineDesc)
            .TryGetValue(out ComputePipelineHandle pipeline));

        Assert.True(device.CreateCommandPool(queue.QueueType)
            .TryGetValue(out ICommandPool? pool));
        Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

        encoder!.TransitionBuffer(storage, ResourceState.CopyDst, ResourceState.ShaderWrite);
        IComputePassEncoder pass = encoder.BeginComputePass("double");
        Assert.NotNull(pass);
        pass.SetPipeline(pipeline);
        pass.SetBindGroup(0, bindGroup);
        pass.Dispatch(1);
        pass.End();

        // The copy reads what the dispatch wrote, so it has to wait for it.
        encoder.TransitionBuffer(storage, ResourceState.ShaderWrite, ResourceState.CopySrc);
        encoder.CopyBufferToBuffer(storage, 0, readback, 0, byteSize);

        ICommandBuffer commandBuffer = encoder.Finish();
        Assert.NotNull(commandBuffer);

        Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
        ICommandBuffer[] buffers = [commandBuffer];
        queue.Submit(buffers, fence!, 1);
        Assert.True(fence!.Wait(1), "the timeline reached the submitted value");
        Assert.Equal(1ul, fence.CompletedValue());

        uint* mapped = (uint*)device.Map(readback);
        Assert.True(mapped != null);
        for (int i = 0; i < ElementCount; i++)
        {
            Assert.Equal((uint)((i + 1) * 2), mapped[i]);
        }

        device.Unmap(readback);

        device.DestroyFence(ref fence);
        pool.DestroyEncoder(ref encoder);
        device.DestroyCommandPool(ref pool);
        device.DestroyComputePipeline(ref pipeline);
        device.DestroyPipelineLayout(ref pipelineLayout);
        device.DestroyBindGroup(ref bindGroup);
        device.DestroyBindGroupLayout(ref bindLayout);
        device.DestroyShaderModule(ref module);
        queue.DestroyTransferBatch(ref batch);
        device.DestroyBuffer(ref readback);
        device.DestroyBuffer(ref storage);
    }

    /// A batch that is reset and refilled writes the NEW contents, not the old ones, which
    /// is what makes a batch reusable across frames.
    [Fact]
    public void AResetBatchStagesTheNewContents()
    {
        IDevice device = m_fixture.Require();

        IQueue queue = device.GetQueue(QueueType.Graphics);
        ulong byteSize = (ulong)(ElementCount * sizeof(uint));

        BufferDesc storageDesc = new BufferDesc();
        storageDesc.Label = "VulkanCommandTests.AResetBatchStagesTheNewContents";
        storageDesc.Size = byteSize;
        storageDesc.Usage = BufferUsage.CopyDst | BufferUsage.CopySrc;
        storageDesc.Memory = MemoryLocation.GpuOnly;
        Assert.True(device.CreateBuffer(storageDesc).TryGetValue(out BufferHandle storage));

        BufferDesc readbackDesc = new BufferDesc();
        readbackDesc.Label = "VulkanCommandTests.AResetBatchStagesTheNewContents";
        readbackDesc.Size = byteSize;
        readbackDesc.Usage = BufferUsage.CopyDst;
        readbackDesc.Memory = MemoryLocation.GpuToCpu;
        Assert.True(device.CreateBuffer(readbackDesc).TryGetValue(out BufferHandle readback));

        Assert.True(queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch));

        uint[] first = new uint[ElementCount];
        Array.Fill(first, 111u);
        batch!.WriteBuffer(storage, 0, MemoryMarshal.AsBytes<uint>(first));
        Assert.True(batch.Submit().IsOk);

        batch.Reset();

        uint[] second = new uint[ElementCount];
        Array.Fill(second, 222u);
        batch.WriteBuffer(storage, 0, MemoryMarshal.AsBytes<uint>(second));
        Assert.True(batch.Submit().IsOk);

        CopyBack(device, queue, storage, readback, byteSize);

        uint* mapped = (uint*)device.Map(readback);
        Assert.True(mapped != null);

        // A batch that failed to reset would replay the first write after the second and
        // leave 111 here.
        Assert.Equal(222u, mapped[0]);
        Assert.Equal(222u, mapped[ElementCount - 1]);
        device.Unmap(readback);

        queue.DestroyTransferBatch(ref batch);
        device.DestroyBuffer(ref readback);
        device.DestroyBuffer(ref storage);
    }

    /// A batch bigger than the initial staging buffer grows it and keeps everything already
    /// staged, which is the case that silently corrupts if the grow forgets to carry it.
    [Fact]
    public void AGrownStagingBufferKeepsWhatWasAlreadyStaged()
    {
        IDevice device = m_fixture.Require();

        IQueue queue = device.GetQueue(QueueType.Graphics);

        // Two writes of three megabytes each: the first fits the four megabyte initial
        // staging buffer, the second forces it to grow.
        const int ChunkBytes = 3 * 1024 * 1024;
        const int ChunkElements = ChunkBytes / sizeof(uint);

        uint[] chunk = new uint[ChunkElements];

        BufferDesc descriptor = new BufferDesc();
        descriptor.Label = "VulkanCommandTests.AGrownStagingBufferKeepsWhatWasAlreadyStaged";
        descriptor.Size = ChunkBytes;
        descriptor.Usage = BufferUsage.CopyDst | BufferUsage.CopySrc;
        descriptor.Memory = MemoryLocation.GpuOnly;
        Assert.True(device.CreateBuffer(descriptor)
            .TryGetValue(out BufferHandle firstBuffer));
        Assert.True(device.CreateBuffer(descriptor)
            .TryGetValue(out BufferHandle secondBuffer));

        BufferDesc readbackDesc = new BufferDesc();
        readbackDesc.Label =
            "VulkanCommandTests.AGrownStagingBufferKeepsWhatWasAlreadyStaged";
        readbackDesc.Size = ChunkBytes;
        readbackDesc.Usage = BufferUsage.CopyDst;
        readbackDesc.Memory = MemoryLocation.GpuToCpu;
        Assert.True(device.CreateBuffer(readbackDesc).TryGetValue(out BufferHandle readback));

        Assert.True(queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch));

        Array.Fill(chunk, 0xAAAAAAAAu);
        batch!.WriteBuffer(firstBuffer, 0, MemoryMarshal.AsBytes<uint>(chunk));

        Array.Fill(chunk, 0xBBBBBBBBu);
        batch.WriteBuffer(secondBuffer, 0, MemoryMarshal.AsBytes<uint>(chunk));

        Assert.True(batch.Submit().IsOk);

        // The FIRST write is the one at risk: it was staged before the grow, so it only
        // survives if the grow copied it across.
        CopyBack(device, queue, firstBuffer, readback, ChunkBytes);
        uint* mapped = (uint*)device.Map(readback);
        Assert.True(mapped != null);
        Assert.Equal(0xAAAAAAAAu, mapped[0]);
        Assert.Equal(0xAAAAAAAAu, mapped[ChunkElements - 1]);
        device.Unmap(readback);

        CopyBack(device, queue, secondBuffer, readback, ChunkBytes);
        mapped = (uint*)device.Map(readback);
        Assert.Equal(0xBBBBBBBBu, mapped[0]);
        device.Unmap(readback);

        queue.DestroyTransferBatch(ref batch);
        device.DestroyBuffer(ref readback);
        device.DestroyBuffer(ref secondBuffer);
        device.DestroyBuffer(ref firstBuffer);
    }

    /// An encoder can be destroyed AFTER the pool it came from was reset.
    ///
    /// That order is ordinary: a caller resets the pool for the next frame and then
    /// releases the encoder it still holds. A reset that freed encoders itself would turn
    /// the following destroy into a read of freed memory, which is a crash rather than a
    /// wrong picture.
    [Fact]
    public void AnEncoderSurvivesUntilItIsDestroyed()
    {
        IDevice device = m_fixture.Require();

        IQueue queue = device.GetQueue(QueueType.Graphics);
        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));

        BufferDesc descriptor = new BufferDesc();
        descriptor.Label = "VulkanCommandTests.AnEncoderSurvivesUntilItIsDestroyed";
        descriptor.Size = 256;
        descriptor.Usage = BufferUsage.CopyDst | BufferUsage.CopySrc;
        descriptor.Memory = MemoryLocation.GpuOnly;
        Assert.True(device.CreateBuffer(descriptor).TryGetValue(out BufferHandle source));
        Assert.True(device.CreateBuffer(descriptor)
            .TryGetValue(out BufferHandle destination));

        Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
        encoder!.CopyBufferToBuffer(source, 0, destination, 0, 256);
        ICommandBuffer[] buffers = [encoder.Finish()];
        queue.Submit(buffers, fence!, 1);
        Assert.True(fence!.Wait(1));

        // Reset FIRST, destroy after: the sequence the samples use.
        pool.Reset();
        pool.DestroyEncoder(ref encoder);
        Assert.Null(encoder);

        // The pool is still usable, so the reset did what it was for.
        Assert.True(pool.CreateEncoder().TryGetValue(out ICommandEncoder? next));
        next!.CopyBufferToBuffer(source, 0, destination, 0, 256);
        ICommandBuffer[] moreBuffers = [next.Finish()];
        queue.Submit(moreBuffers, fence, 2);
        Assert.True(fence.Wait(2), "the pool still works afterwards");
        pool.DestroyEncoder(ref next);

        device.DestroyFence(ref fence);
        device.DestroyCommandPool(ref pool);
        device.DestroyBuffer(ref destination);
        device.DestroyBuffer(ref source);
    }

    /// A pool hands out a fresh encoder after a reset, and the second one records and
    /// submits just as the first did.
    [Fact]
    public void APoolIsReusableAfterReset()
    {
        IDevice device = m_fixture.Require();

        IQueue queue = device.GetQueue(QueueType.Graphics);
        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));

        BufferDesc descriptor = new BufferDesc();
        descriptor.Label = "VulkanCommandTests.APoolIsReusableAfterReset";
        descriptor.Size = 256;
        descriptor.Usage = BufferUsage.CopyDst | BufferUsage.CopySrc;
        descriptor.Memory = MemoryLocation.GpuOnly;
        Assert.True(device.CreateBuffer(descriptor).TryGetValue(out BufferHandle source));
        Assert.True(device.CreateBuffer(descriptor)
            .TryGetValue(out BufferHandle destination));

        Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));

        for (ulong pass = 1; pass <= 2; pass++)
        {
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            encoder!.CopyBufferToBuffer(source, 0, destination, 0, 256);
            ICommandBuffer commandBuffer = encoder.Finish();
            Assert.NotNull(commandBuffer);

            ICommandBuffer[] buffers = [commandBuffer];
            queue.Submit(buffers, fence!, pass);
            Assert.True(fence!.Wait(pass),
                "the submission from the reused pool completed");

            pool.DestroyEncoder(ref encoder);
            pool.Reset();
        }

        Assert.Equal(2ul, fence!.CompletedValue());

        device.DestroyFence(ref fence);
        device.DestroyCommandPool(ref pool);
        device.DestroyBuffer(ref destination);
        device.DestroyBuffer(ref source);
    }

    /// A texture upload whose rows are PADDED lands with the padding stripped.
    ///
    /// The stride is the case that separates a correct upload from one that ignores the
    /// layout: with a tight stride both behave the same, so only a padded one shows whether
    /// the row length reached Vulkan.
    [Fact]
    public void APaddedTextureUploadStripsTheRowPadding()
    {
        IDevice device = m_fixture.Require();

        IQueue queue = device.GetQueue(QueueType.Graphics);

        const uint Width = 4;
        const uint Height = 4;
        const uint BytesPerPixel = 4;

        // A stride wider than the four pixels the rows actually hold, which is what an
        // aligned upload looks like.
        const uint PaddedStride = 32;

        TextureDesc textureDesc = new TextureDesc();
        textureDesc.Label = "VulkanCommandTests.APaddedTextureUploadStripsTheRowPadding";
        textureDesc.Format = TextureFormat.RGBA8Unorm;
        textureDesc.Width = Width;
        textureDesc.Height = Height;
        textureDesc.Usage =
            TextureUsage.Sampled | TextureUsage.CopyDst | TextureUsage.CopySrc;
        Assert.True(device.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture));

        // Every pixel gets its row and column, so a row picked up at the wrong stride shows
        // up as the wrong value rather than as plausible noise.
        byte[] staging = new byte[PaddedStride * Height];
        for (uint y = 0; y < Height; y++)
        {
            for (uint x = 0; x < Width; x++)
            {
                uint at = (y * PaddedStride) + (x * BytesPerPixel);
                staging[(int)at + 0] = (byte)(x + 1);
                staging[(int)at + 1] = (byte)(y + 1);
                staging[(int)at + 2] = 0xCC;
                staging[(int)at + 3] = 0xFF;
            }
        }

        TextureDataLayout layout = new TextureDataLayout();
        layout.BytesPerRow = PaddedStride;
        layout.RowsPerImage = Height;

        Assert.True(queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch));
        batch!.WriteTexture(texture, staging, layout, new Extent3D(Width, Height, 1));
        Assert.True(batch.Submit().IsOk, "the texture upload submitted");

        // Read back TIGHTLY packed, so what comes out is the image itself rather than the
        // stride it was uploaded at.
        ulong tightSize = (ulong)(Width * Height * BytesPerPixel);
        BufferDesc readbackDesc = new BufferDesc();
        readbackDesc.Label = "VulkanCommandTests.APaddedTextureUploadStripsTheRowPadding";
        readbackDesc.Size = tightSize;
        readbackDesc.Usage = BufferUsage.CopyDst;
        readbackDesc.Memory = MemoryLocation.GpuToCpu;
        Assert.True(device.CreateBuffer(readbackDesc).TryGetValue(out BufferHandle readback));

        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

        // The batch left it shader readable, which is where the copy has to transition from.
        encoder!.TransitionTexture(texture, ResourceState.ShaderRead,
            ResourceState.CopySrc);

        BufferTextureCopyRegion region = new BufferTextureCopyRegion();
        region.BytesPerRow = Width * BytesPerPixel;
        region.RowsPerImage = Height;
        region.TextureExtent = new Extent3D(Width, Height, 1);
        encoder.CopyTextureToBuffer(texture, readback, region);

        ICommandBuffer[] buffers = [encoder.Finish()];
        queue.Submit(buffers);
        queue.WaitIdle();

        byte* mapped = (byte*)device.Map(readback);
        Assert.True(mapped != null);
        for (uint y = 0; y < Height; y++)
        {
            for (uint x = 0; x < Width; x++)
            {
                uint at = ((y * Width) + x) * BytesPerPixel;
                Assert.Equal((byte)(x + 1), mapped[at + 0]);
                Assert.Equal((byte)(y + 1), mapped[at + 1]);
            }
        }

        device.Unmap(readback);

        pool.DestroyEncoder(ref encoder);
        device.DestroyCommandPool(ref pool);
        queue.DestroyTransferBatch(ref batch);
        device.DestroyBuffer(ref readback);
        device.DestroyTexture(ref texture);
    }

    /// A readback into a PADDED buffer lands one image row per buffer row.
    ///
    /// A copy destination's rows are usually aligned, to 256 bytes for DX12 compatibility,
    /// so the buffer stride is larger than the image row. A copy that ignored the stride
    /// would pack the rows tightly and every row after the first would be read from the
    /// wrong place, which looks like a partly written image rather than like an error.
    [Fact]
    public void APaddedReadbackLandsOneRowPerBufferRow()
    {
        IDevice device = m_fixture.Require();

        const uint Width = 4;
        const uint Height = 4;
        const uint BytesPerPixel = 4;

        // Far wider than the four pixels a row holds, so a tightly packed copy is
        // unmistakable.
        const uint PaddedStride = 256;

        TextureDesc textureDesc = new TextureDesc();
        textureDesc.Label = "VulkanCommandTests.APaddedReadbackLandsOneRowPerBufferRow";
        textureDesc.Format = TextureFormat.RGBA8Unorm;
        textureDesc.Width = Width;
        textureDesc.Height = Height;
        textureDesc.Usage =
            TextureUsage.Sampled | TextureUsage.CopyDst | TextureUsage.CopySrc;
        Assert.True(device.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture));

        // Each pixel carries its own row, so a row read from the wrong offset shows up as
        // the wrong number rather than as plausible noise.
        byte[] source = new byte[Width * Height * BytesPerPixel];
        for (uint y = 0; y < Height; y++)
        {
            for (uint x = 0; x < Width; x++)
            {
                uint at = ((y * Width) + x) * BytesPerPixel;
                source[(int)at + 0] = (byte)(x + 1);
                source[(int)at + 1] = (byte)(y + 1);
                source[(int)at + 2] = 0x77;
                source[(int)at + 3] = 0xFF;
            }
        }

        IQueue queue = device.GetQueue(QueueType.Graphics);
        Assert.True(queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch));
        TextureDataLayout uploadLayout = new TextureDataLayout();
        uploadLayout.BytesPerRow = Width * BytesPerPixel;
        uploadLayout.RowsPerImage = Height;
        batch!.WriteTexture(texture, source, uploadLayout, new Extent3D(Width, Height, 1));
        Assert.True(batch.Submit().IsOk);
        queue.DestroyTransferBatch(ref batch);

        BufferDesc readbackDesc = new BufferDesc();
        readbackDesc.Label = "VulkanCommandTests.APaddedReadbackLandsOneRowPerBufferRow";
        readbackDesc.Size = (ulong)PaddedStride * Height;
        readbackDesc.Usage = BufferUsage.CopyDst;
        readbackDesc.Memory = MemoryLocation.GpuToCpu;
        Assert.True(device.CreateBuffer(readbackDesc).TryGetValue(out BufferHandle readback));

        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

        encoder!.TransitionTexture(texture, ResourceState.ShaderRead,
            ResourceState.CopySrc);
        BufferTextureCopyRegion region = new BufferTextureCopyRegion();
        region.BytesPerRow = PaddedStride;
        region.RowsPerImage = Height;
        region.TextureExtent = new Extent3D(Width, Height, 1);
        encoder.CopyTextureToBuffer(texture, readback, region);

        ICommandBuffer[] buffers = [encoder.Finish()];
        queue.Submit(buffers);
        queue.WaitIdle();

        byte* mapped = (byte*)device.Map(readback);
        Assert.True(mapped != null);
        for (uint y = 0; y < Height; y++)
        {
            for (uint x = 0; x < Width; x++)
            {
                // Indexed by the PADDED stride, which is where each row must have landed.
                uint at = (y * PaddedStride) + (x * BytesPerPixel);
                Assert.Equal((byte)(x + 1), mapped[at + 0]);
                Assert.Equal((byte)(y + 1), mapped[at + 1]);
            }
        }

        device.Unmap(readback);

        pool.DestroyEncoder(ref encoder);
        device.DestroyCommandPool(ref pool);
        device.DestroyBuffer(ref readback);
        device.DestroyTexture(ref texture);
    }

    /// Plain and update-after-bind sets come from pools of their own kind: one list held
    /// both, so an update-after-bind set could land in a plain pool (invalid), and plain sets
    /// filled the update-after-bind pools.
    [Fact]
    public void PlainAndUpdateAfterBindSetsComeFromPoolsOfTheirOwnKind()
    {
        VkDevice device = ((VulkanDevice)m_fixture.Require()).Handle;
        VkDescriptorSetLayoutCreateInfo layoutInfo = new VkDescriptorSetLayoutCreateInfo();
        VkDescriptorSetLayout empty;
        Assert.Equal(VkResult.VK_SUCCESS,
            VulkanNative.vkCreateDescriptorSetLayout(device, &layoutInfo, null, &empty));

        VulkanDescriptorPoolManager pools = new VulkanDescriptorPoolManager(device, 4);
        try
        {
            Assert.True(pools.Allocate(empty).TryGetValue(out VkDescriptorPool plain));
            Assert.Equal(1, pools.PoolCount(false));
            Assert.Equal(0, pools.PoolCount(true));
            Assert.True(pools.Allocate(empty, true)
                .TryGetValue(out VkDescriptorPool afterBind));
            Assert.Equal(1, pools.PoolCount(true));
            Assert.NotEqual(plain, afterBind);
        }
        finally
        {
            pools.Destroy();
            VulkanNative.vkDestroyDescriptorSetLayout(device, empty, null);
        }
    }

    /// A fenced submit given no fence still runs its command buffers: it returned early on a
    /// null fence, so the commands never ran, and in a frame submit the acquire semaphore was
    /// never waited on.
    [Fact]
    public void AFencedSubmitGivenNoFenceStillRunsItsCommandBuffers()
    {
        IDevice device = m_fixture.Require();

        BufferDesc desc = new BufferDesc();
        desc.Size = 16;
        desc.Memory = MemoryLocation.CpuToGpu;
        desc.Usage = BufferUsage.CopySrc;
        desc.Label = "VulkanCommandTests.NoFence.src";
        Assert.True(device.CreateBuffer(desc).TryGetValue(out BufferHandle source));
        desc.Memory = MemoryLocation.GpuToCpu;
        desc.Usage = BufferUsage.CopyDst;
        desc.Label = "VulkanCommandTests.NoFence.dst";
        Assert.True(device.CreateBuffer(desc).TryGetValue(out BufferHandle destination));

        byte* sourceBytes = (byte*)device.Map(source);
        Assert.True(sourceBytes != null);
        for (int i = 0; i < 16; i++)
        {
            sourceBytes[i] = (byte)(i + 1);
        }

        device.Unmap(source);

        byte* cleared = (byte*)device.Map(destination);
        Assert.True(cleared != null);
        new Span<byte>(cleared, 16).Clear();
        device.Unmap(destination);

        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
        encoder!.CopyBufferToBuffer(source, 0, destination, 0, 16);
        ICommandBuffer[] buffers = [encoder.Finish()];

        // The null the case is about. The RHI declares the fence non-nullable, so the
        // suppression says what the contract does not: the backend's own comment is that a
        // null fence submits WITHOUT the timeline signal rather than dropping the submit.
        device.GetQueue(QueueType.Graphics).Submit(buffers, null!, 0);
        device.WaitIdle();

        byte* bytes = (byte*)device.Map(destination);
        Assert.True(bytes != null);
        Assert.Equal(1, bytes[0]);
        Assert.Equal(16, bytes[15]);
        device.Unmap(destination);

        pool.DestroyEncoder(ref encoder);
        device.DestroyCommandPool(ref pool);
        device.DestroyBuffer(ref source);
        device.DestroyBuffer(ref destination);
    }

    /// A texture written through a transfer batch is tracked as shader-read, and writing it
    /// again starts from that tracked layout: a barrier from UNDEFINED there discards what
    /// the subresource held, and the encoder's next barrier on it would start from the wrong
    /// layout.
    [Fact]
    public void ATransferBatchUploadIsTrackedAsShaderReadAndAgainStartsFromIt()
    {
        IDevice device = m_fixture.Require();

        TextureDesc textureDesc = new TextureDesc();
        textureDesc.Label = "VulkanCommandTests.ATransferBatchUploadIsTrackedAsShaderRead";
        textureDesc.Format = TextureFormat.RGBA8Unorm;
        textureDesc.Width = 2;
        textureDesc.Height = 2;
        textureDesc.ArrayLayerCount = 2;
        textureDesc.Usage = TextureUsage.Sampled | TextureUsage.CopyDst;
        Assert.True(device.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture));
        VulkanTexture? vulkanTexture =
            VulkanTables.LookUp(((VulkanDevice)device).Tables, texture);
        Assert.NotNull(vulkanTexture);
        Assert.Equal(VkImageLayout.VK_IMAGE_LAYOUT_UNDEFINED,
            vulkanTexture.GetSubresourceLayout(0, 0));

        IQueue queue = device.GetQueue(QueueType.Graphics);
        Assert.True(queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch));
        byte[] pixels = new byte[16];
        TextureDataLayout layout = new TextureDataLayout();
        layout.BytesPerRow = 8;
        layout.RowsPerImage = 2;
        batch!.WriteTexture(texture, pixels, layout, new Extent3D(2, 2, 1), 0, 1);
        Assert.True(batch.Submit().IsOk);
        Assert.Equal(VkImageLayout.VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL,
            vulkanTexture.GetSubresourceLayout(0, 1));
        Assert.Equal(VkImageLayout.VK_IMAGE_LAYOUT_UNDEFINED,
            vulkanTexture.GetSubresourceLayout(0, 0));

        // Writing it again starts from the tracked layout and leaves it shader-read.
        batch.Reset();
        batch.WriteTexture(texture, pixels, layout, new Extent3D(2, 2, 1), 0, 0);
        Assert.True(batch.Submit().IsOk);
        Assert.Equal(VkImageLayout.VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL,
            vulkanTexture.GetSubresourceLayout(0, 0));
        Assert.Equal(VkImageLayout.VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL,
            vulkanTexture.CurrentLayout);
        Assert.False(device.IsLost());

        queue.DestroyTransferBatch(ref batch);
        device.DestroyTexture(ref texture);
    }

    /// Generating a mip chain leaves EVERY level in the same layout.
    ///
    /// The chain is built by blitting each level from the one above, so mid-generation the
    /// levels are deliberately split between source and destination. What must be true
    /// afterwards is that they agree again: a caller's next barrier covers the whole chain
    /// at once, and one level in a different layout makes that barrier name the wrong old
    /// layout for exactly that level.
    ///
    /// The base level's incoming layout is also unknown to the generator, since an upload
    /// leaves it shader readable, so this uploads through a batch first to put it in that
    /// state rather than a convenient one.
    [Fact]
    public void GeneratingMipmapsLeavesEveryLevelInOneLayout()
    {
        IDevice device = m_fixture.Require();

        const uint Width = 64;
        const uint Height = 64;

        // 64 halves down to 1 in seven levels.
        const uint MipCount = 7;

        TextureDesc textureDesc = new TextureDesc();
        textureDesc.Label =
            "VulkanCommandTests.GeneratingMipmapsLeavesEveryLevelInOneLayout";
        textureDesc.Format = TextureFormat.RGBA8Unorm;
        textureDesc.Width = Width;
        textureDesc.Height = Height;
        textureDesc.MipLevelCount = MipCount;
        textureDesc.Usage =
            TextureUsage.Sampled | TextureUsage.CopySrc | TextureUsage.CopyDst;
        Assert.True(device.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture));

        // Uploaded first, so the base level arrives shader readable rather than in
        // whatever layout would make the generator's job easy.
        byte[] pixels = new byte[Width * Height * 4];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)i;
        }

        IQueue queue = device.GetQueue(QueueType.Graphics);
        Assert.True(queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch));
        TextureDataLayout layout = new TextureDataLayout();
        layout.BytesPerRow = Width * 4;
        layout.RowsPerImage = Height;
        batch!.WriteTexture(texture, pixels, layout, new Extent3D(Width, Height, 1));
        Assert.True(batch.Submit().IsOk);
        queue.DestroyTransferBatch(ref batch);

        VulkanTexture? vulkanTexture =
            VulkanTables.LookUp(((VulkanDevice)device).Tables, texture);
        Assert.NotNull(vulkanTexture);
        Assert.Equal(VkImageLayout.VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL,
            vulkanTexture.GetSubresourceLayout(0, 0));

        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
        encoder!.GenerateMipmaps(texture);

        Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
        ICommandBuffer[] buffers = [encoder.Finish()];
        queue.Submit(buffers, fence!, 1);
        Assert.True(fence!.Wait(1), "the generation completed");
        Assert.False(device.IsLost());

        // Every level, including the LAST, which is the one that is only ever written and
        // so the one a generator forgets to bring back.
        for (uint level = 0; level < MipCount; level++)
        {
            Assert.Equal(VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL,
                vulkanTexture.GetSubresourceLayout(level, 0));
        }

        device.DestroyFence(ref fence);
        pool.DestroyEncoder(ref encoder);
        device.DestroyCommandPool(ref pool);
        device.DestroyTexture(ref texture);
    }

    /// Copies a GPU buffer into a mappable one and waits, so a test can look at what the GPU
    /// actually holds.
    private static void CopyBack(IDevice device, IQueue queue, BufferHandle source,
        BufferHandle destination, ulong size)
    {
        if (!device.CreateCommandPool(queue.QueueType).TryGetValue(out ICommandPool? pool))
        {
            return;
        }

        if (!pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
        {
            device.DestroyCommandPool(ref pool);
            return;
        }

        encoder!.CopyBufferToBuffer(source, 0, destination, 0, size);
        ICommandBuffer[] buffers = [encoder.Finish()];
        queue.Submit(buffers);
        queue.WaitIdle();

        pool.DestroyEncoder(ref encoder);
        device.DestroyCommandPool(ref pool);
    }
}
