using System;
using Diligent.RHI;
using Diligent.RHI.Vulkan;
using Xunit;

namespace Diligent.RHI.Vulkan.Tests;

/// Descriptor layouts, pipeline layouts and bind groups, on the real device.
///
/// The fixture asks for every optional feature the adapter reported, so the bindless and
/// ray tracing paths are exercised where the hardware has them.
[Collection("Vulkan")]
public class VulkanBindingTests : IClassFixture<VulkanFullFeatureFixture>
{
    private readonly VulkanFullFeatureFixture m_fixture;

    public VulkanBindingTests(VulkanFullFeatureFixture fixture) => m_fixture = fixture;

    [Fact]
    public void ALayoutIsBuiltFromItsEntries()
    {
        IDevice device = m_fixture.Require();

        BindGroupLayoutEntry[] entries =
        [
            BindGroupLayoutEntry.UniformBuffer(0, ShaderStage.Vertex),
            BindGroupLayoutEntry.SampledTexture(0, ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(0, ShaderStage.Fragment),
        ];

        BindGroupLayoutDesc desc = new BindGroupLayoutDesc();
        desc.Label = "VulkanBindingTests.ALayoutIsBuiltFromItsEntries";
        desc.Entries = entries;

        Assert.True(device.CreateBindGroupLayout(desc)
            .TryGetValue(out BindGroupLayoutHandle layout));
        Assert.Equal(3, device.LayoutEntries(layout).Length);
        Assert.Equal(BindingType.UniformBuffer, device.LayoutEntries(layout)[0].Type);

        VulkanBindGroupLayout? asVulkan =
            VulkanTables.LookUp(((VulkanDevice)device).Tables, layout);
        Assert.NotNull(asVulkan);
        Assert.False(asVulkan.HasBindless, "nothing here asked for an unbounded array");

        device.DestroyBindGroupLayout(ref layout);
        Assert.False(layout.IsValid);
    }

    [Fact]
    public void APipelineLayoutTakesSetLayoutsAndPushConstants()
    {
        IDevice device = m_fixture.Require();

        BindGroupLayoutEntry[] entries =
            [BindGroupLayoutEntry.UniformBuffer(0, ShaderStage.Vertex)];
        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc();
        layoutDesc.Label =
            "VulkanBindingTests.APipelineLayoutTakesSetLayoutsAndPushConstants";
        layoutDesc.Entries = entries;
        Assert.True(device.CreateBindGroupLayout(layoutDesc)
            .TryGetValue(out BindGroupLayoutHandle setLayout));

        BindGroupLayoutHandle[] setLayouts = [setLayout];
        PushConstantRange pushRange = new PushConstantRange();
        pushRange.Stages = ShaderStage.Vertex | ShaderStage.Fragment;
        pushRange.Size = 64;
        PushConstantRange[] ranges = [pushRange];

        PipelineLayoutDesc desc = new PipelineLayoutDesc();
        desc.Label = "VulkanBindingTests.APipelineLayoutTakesSetLayoutsAndPushConstants";
        desc.BindGroupLayouts = setLayouts;
        desc.PushConstantRanges = ranges;

        Assert.True(device.CreatePipelineLayout(desc)
            .TryGetValue(out PipelineLayoutHandle pipelineLayout));
        device.DestroyPipelineLayout(ref pipelineLayout);

        // An empty layout is legitimate: a shader that binds nothing still needs one.
        PipelineLayoutDesc emptyDesc = new PipelineLayoutDesc();
        emptyDesc.Label =
            "VulkanBindingTests.APipelineLayoutTakesSetLayoutsAndPushConstants";
        Assert.True(device.CreatePipelineLayout(emptyDesc)
            .TryGetValue(out PipelineLayoutHandle empty));
        device.DestroyPipelineLayout(ref empty);

        device.DestroyBindGroupLayout(ref setLayout);
    }

    /// A null entry in the layout array would leave a null handle for the driver to
    /// dereference, so it is refused here.
    [Fact]
    public void APipelineLayoutRefusesANullSetLayout()
    {
        IDevice device = m_fixture.Require();

        BindGroupLayoutHandle[] setLayouts = [BindGroupLayoutHandle.Invalid];
        PipelineLayoutDesc desc = new PipelineLayoutDesc();
        desc.Label = "VulkanBindingTests.APipelineLayoutRefusesANullSetLayout";
        desc.BindGroupLayouts = setLayouts;
        Assert.True(device.CreatePipelineLayout(desc).IsError);
    }

    /// A bind group allocates a descriptor set and writes the resources into it.
    [Fact]
    public void ABindGroupIsFilledFromRealResources()
    {
        IDevice device = m_fixture.Require();

        BindGroupLayoutEntry[] entries =
        [
            BindGroupLayoutEntry.UniformBuffer(0, ShaderStage.Vertex),
            BindGroupLayoutEntry.SampledTexture(0, ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(0, ShaderStage.Fragment),
        ];
        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc();
        layoutDesc.Label = "VulkanBindingTests.ABindGroupIsFilledFromRealResources";
        layoutDesc.Entries = entries;
        Assert.True(device.CreateBindGroupLayout(layoutDesc)
            .TryGetValue(out BindGroupLayoutHandle layout));

        BufferDesc bufferDesc = new BufferDesc();
        bufferDesc.Label = "VulkanBindingTests.ABindGroupIsFilledFromRealResources";
        bufferDesc.Size = 256;
        bufferDesc.Usage = BufferUsage.Uniform;
        bufferDesc.Memory = MemoryLocation.CpuToGpu;
        Assert.True(device.CreateBuffer(bufferDesc).TryGetValue(out BufferHandle buffer));

        TextureDesc textureDesc = TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 32, 32);
        textureDesc.Label = "VulkanBindingTests.ABindGroupIsFilledFromRealResources";
        Assert.True(device.CreateTexture(textureDesc)
            .TryGetValue(out TextureHandle texture));

        TextureViewDesc viewDesc = new TextureViewDesc();
        viewDesc.Label = "VulkanBindingTests.ABindGroupIsFilledFromRealResources";
        Assert.True(device.CreateTextureView(texture, viewDesc)
            .TryGetValue(out TextureViewHandle view));

        SamplerDesc samplerDesc = new SamplerDesc();
        samplerDesc.Label = "VulkanBindingTests.ABindGroupIsFilledFromRealResources";
        Assert.True(device.CreateSampler(samplerDesc)
            .TryGetValue(out SamplerHandle sampler));

        BindGroupEntry[] groupEntries =
        [
            BindGroupEntry.BufferEntry(buffer, 0, 256),
            BindGroupEntry.TextureEntry(view),
            BindGroupEntry.SamplerEntry(sampler),
        ];

        BindGroupDesc groupDesc = new BindGroupDesc();
        groupDesc.Label = "VulkanBindingTests.ABindGroupIsFilledFromRealResources";
        groupDesc.Layout = layout;
        groupDesc.Entries = groupEntries;

        Assert.True(device.CreateBindGroup(groupDesc)
            .TryGetValue(out BindGroupHandle group),
            "the set allocates and the descriptors are written");
        Assert.Equal(layout, device.LayoutOf(group));

        device.DestroyBindGroup(ref group);
        device.DestroySampler(ref sampler);
        device.DestroyTextureView(ref view);
        device.DestroyTexture(ref texture);
        device.DestroyBuffer(ref buffer);
        device.DestroyBindGroupLayout(ref layout);
    }

    /// A group whose layout is null cannot allocate against anything.
    [Fact]
    public void ABindGroupRefusesANullLayout()
    {
        IDevice device = m_fixture.Require();

        BindGroupDesc desc = new BindGroupDesc();
        desc.Label = "VulkanBindingTests.ABindGroupRefusesANullLayout";
        Assert.True(device.CreateBindGroup(desc).IsError);
    }

    /// A count of all ones asks for an UNBOUNDED array, which becomes a large partially
    /// bound one that is written after binding. This is the bindless path.
    [Fact]
    public void AnUnboundedEntryBecomesABindlessArray()
    {
        IDevice device = m_fixture.Require();
        if (!device.Features.BindlessDescriptors)
        {
            Assert.Skip("this device has no descriptor indexing");
        }

        BindGroupLayoutEntry bindless = new BindGroupLayoutEntry();
        bindless.Binding = 0;
        bindless.Visibility = ShaderStage.Fragment;
        bindless.Type = BindingType.BindlessTextures;
        bindless.Count = uint.MaxValue;

        BindGroupLayoutEntry[] entries = [bindless];
        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc();
        layoutDesc.Label = "VulkanBindingTests.AnUnboundedEntryBecomesABindlessArray";
        layoutDesc.Entries = entries;

        Assert.True(device.CreateBindGroupLayout(layoutDesc)
            .TryGetValue(out BindGroupLayoutHandle layout));
        VulkanBindGroupLayout? asVulkan =
            VulkanTables.LookUp(((VulkanDevice)device).Tables, layout);
        Assert.NotNull(asVulkan);
        Assert.True(asVulkan.HasBindless, "the unbounded count was recognised");
        Assert.Equal(VulkanBindGroupLayout.BindlessCapacity, asVulkan.BindlessCount);

        // The group takes no positional entries: a bindless slot is filled afterwards.
        BindGroupDesc groupDesc = new BindGroupDesc();
        groupDesc.Label = "VulkanBindingTests.AnUnboundedEntryBecomesABindlessArray";
        groupDesc.Layout = layout;
        Assert.True(device.CreateBindGroup(groupDesc)
            .TryGetValue(out BindGroupHandle group));

        // Writing one slot of the array in place, which is the point of bindless.
        TextureDesc textureDesc = TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 16, 16);
        textureDesc.Label = "VulkanBindingTests.AnUnboundedEntryBecomesABindlessArray";
        Assert.True(device.CreateTexture(textureDesc)
            .TryGetValue(out TextureHandle texture));

        TextureViewDesc viewDesc = new TextureViewDesc();
        viewDesc.Label = "VulkanBindingTests.AnUnboundedEntryBecomesABindlessArray";
        Assert.True(device.CreateTextureView(texture, viewDesc)
            .TryGetValue(out TextureViewHandle view));

        BindlessUpdateEntry update = new BindlessUpdateEntry();
        update.LayoutIndex = 0;
        update.ArrayIndex = 7;
        update.TextureView = view;
        BindlessUpdateEntry[] updates = [update];
        device.UpdateBindless(group, updates);

        // And an out of range layout index is skipped rather than writing past the array.
        BindlessUpdateEntry bad = new BindlessUpdateEntry();
        bad.LayoutIndex = 99;
        bad.TextureView = view;
        BindlessUpdateEntry[] badUpdates = [bad];
        device.UpdateBindless(group, badUpdates);

        device.DestroyTextureView(ref view);
        device.DestroyTexture(ref texture);
        device.DestroyBindGroup(ref group);
        device.DestroyBindGroupLayout(ref layout);
    }

    /// A pool has a fixed capacity, so the manager makes another when one fills. Allocating
    /// well past a single pool's worth proves it grows rather than failing.
    [Fact]
    public void TheDescriptorPoolGrowsBeyondOnePool()
    {
        IDevice device = m_fixture.Require();

        BindGroupLayoutEntry[] entries =
            [BindGroupLayoutEntry.UniformBuffer(0, ShaderStage.Vertex)];
        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc();
        layoutDesc.Label = "VulkanBindingTests.TheDescriptorPoolGrowsBeyondOnePool";
        layoutDesc.Entries = entries;
        Assert.True(device.CreateBindGroupLayout(layoutDesc)
            .TryGetValue(out BindGroupLayoutHandle layout));

        BufferDesc bufferDesc = new BufferDesc();
        bufferDesc.Label = "VulkanBindingTests.TheDescriptorPoolGrowsBeyondOnePool";
        bufferDesc.Size = 64;
        bufferDesc.Usage = BufferUsage.Uniform;
        bufferDesc.Memory = MemoryLocation.CpuToGpu;
        Assert.True(device.CreateBuffer(bufferDesc).TryGetValue(out BufferHandle buffer));

        BindGroupEntry[] groupEntries = [BindGroupEntry.BufferEntry(buffer, 0, 64)];
        BindGroupDesc groupDesc = new BindGroupDesc();
        groupDesc.Label = "VulkanBindingTests.TheDescriptorPoolGrowsBeyondOnePool";
        groupDesc.Layout = layout;
        groupDesc.Entries = groupEntries;

        // A pool holds 256 sets, so 300 forces a second one.
        BindGroupHandle[] groups = new BindGroupHandle[300];
        for (int i = 0; i < 300; i++)
        {
            Assert.True(device.CreateBindGroup(groupDesc)
                .TryGetValue(out BindGroupHandle group), $"set {i} allocated");
            groups[i] = group;
        }

        for (int i = 0; i < 300; i++)
        {
            device.DestroyBindGroup(ref groups[i]);
        }

        device.DestroyBuffer(ref buffer);
        device.DestroyBindGroupLayout(ref layout);
    }

    /// An acceleration structure is sized by the DRIVER's estimate and carries a device
    /// address, which is how a top level build refers to it.
    [Fact]
    public void AnAccelerationStructureIsCreatedAndAddressable()
    {
        IDevice device = m_fixture.Require();
        if (!device.Features.RayTracing)
        {
            Assert.Skip("this device has no ray tracing");
        }

        AccelStructDesc desc = new AccelStructDesc();
        desc.Type = AccelStructType.BottomLevel;
        Assert.True(device.CreateAccelStruct(desc)
            .TryGetValue(out AccelStructHandle bottomLevel));
        Assert.True(device.DeviceAddress(bottomLevel) != 0,
            "a real structure has an address a build can name");

        AccelStructDesc topDesc = new AccelStructDesc();
        topDesc.Type = AccelStructType.TopLevel;
        Assert.True(device.CreateAccelStruct(topDesc)
            .TryGetValue(out AccelStructHandle topLevel));
        Assert.NotEqual(device.DeviceAddress(bottomLevel),
            device.DeviceAddress(topLevel));

        // The shader binding table alignments come from the device once ray tracing is on.
        Assert.True(device.ShaderGroupHandleSize > 0);

        device.DestroyAccelStruct(ref topLevel);
        device.DestroyAccelStruct(ref bottomLevel);
    }
}
