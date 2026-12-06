using System;

namespace Diligent.RHI.Vulkan;

/// A device's buffers, textures, views and samplers by handle, each table freeing its objects
/// through the device. Encoders, bind groups and transfer batches look a handle up here as they
/// record; a stale handle answers null.
public sealed class VulkanTables : IDisposable
{
    public ResourceTable<BufferTag, VulkanBuffer> Buffers { get; }

    public ResourceTable<TextureTag, VulkanTexture> Textures { get; }

    public ResourceTable<TextureViewTag, VulkanTextureView> Views { get; }

    public ResourceTable<SamplerTag, VulkanSampler> Samplers { get; }

    public ResourceTable<ShaderModuleTag, VulkanShaderModule> ShaderModules { get; }

    public ResourceTable<BindGroupLayoutTag, VulkanBindGroupLayout> BindGroupLayouts { get; }

    public ResourceTable<BindGroupTag, VulkanBindGroup> BindGroups { get; }

    public ResourceTable<PipelineLayoutTag, VulkanPipelineLayout> PipelineLayouts { get; }

    public ResourceTable<PipelineCacheTag, VulkanPipelineCache> PipelineCaches { get; }

    public ResourceTable<RenderPipelineTag, VulkanRenderPipeline> RenderPipelines { get; }

    public ResourceTable<ComputePipelineTag, VulkanComputePipeline> ComputePipelines { get; }

    public ResourceTable<MeshPipelineTag, VulkanMeshPipeline> MeshPipelines { get; }

    public ResourceTable<QuerySetTag, VulkanQuerySet> QuerySets { get; }

    public ResourceTable<AccelStructTag, VulkanAccelStruct> AccelStructs { get; }

    public ResourceTable<RayTracingPipelineTag, VulkanRayTracingPipeline> RayTracingPipelines
    {
        get;
    }

    /// `other` frees every kind past the first four (it knows each by its type).
    ///
    /// The Beef passed a static free function and a `void*` context beside it, its function
    /// pointers being unable to capture. A C# delegate closes over the device, so there is no
    /// context parameter: see the free functions row in PORT_STATUS.
    public VulkanTables(SubmissionTracker tracker, Action<object> buffer,
        Action<object> texture, Action<object> view, Action<object> sampler,
        Action<object> other)
    {
        Buffers = new ResourceTable<BufferTag, VulkanBuffer>(tracker, buffer, "Buffer");
        Textures = new ResourceTable<TextureTag, VulkanTexture>(tracker, texture, "Texture");
        Views = new ResourceTable<TextureViewTag, VulkanTextureView>(tracker, view,
            "TextureView");
        Samplers = new ResourceTable<SamplerTag, VulkanSampler>(tracker, sampler, "Sampler");
        ShaderModules = new ResourceTable<ShaderModuleTag, VulkanShaderModule>(tracker, other,
            "ShaderModule");
        BindGroupLayouts = new ResourceTable<BindGroupLayoutTag, VulkanBindGroupLayout>(
            tracker, other, "BindGroupLayout");
        BindGroups = new ResourceTable<BindGroupTag, VulkanBindGroup>(tracker, other,
            "BindGroup");
        PipelineLayouts = new ResourceTable<PipelineLayoutTag, VulkanPipelineLayout>(tracker,
            other, "PipelineLayout");
        PipelineCaches = new ResourceTable<PipelineCacheTag, VulkanPipelineCache>(tracker,
            other, "PipelineCache");
        RenderPipelines = new ResourceTable<RenderPipelineTag, VulkanRenderPipeline>(tracker,
            other, "RenderPipeline");
        ComputePipelines = new ResourceTable<ComputePipelineTag, VulkanComputePipeline>(
            tracker, other, "ComputePipeline");
        MeshPipelines = new ResourceTable<MeshPipelineTag, VulkanMeshPipeline>(tracker, other,
            "MeshPipeline");
        QuerySets = new ResourceTable<QuerySetTag, VulkanQuerySet>(tracker, other, "QuerySet");
        AccelStructs = new ResourceTable<AccelStructTag, VulkanAccelStruct>(tracker, other,
            "AccelStruct");
        RayTracingPipelines =
            new ResourceTable<RayTracingPipelineTag, VulkanRayTracingPipeline>(tracker, other,
                "RayTracingPipeline");
    }

    /// Frees what is still in them: pipelines and groups before the layouts and modules they
    /// were made from, views before the textures they are of.
    public void FreeAll()
    {
        RayTracingPipelines.FreeAll();
        AccelStructs.FreeAll();
        QuerySets.FreeAll();
        MeshPipelines.FreeAll();
        ComputePipelines.FreeAll();
        RenderPipelines.FreeAll();
        PipelineCaches.FreeAll();
        BindGroups.FreeAll();
        PipelineLayouts.FreeAll();
        BindGroupLayouts.FreeAll();
        ShaderModules.FreeAll();

        Samplers.FreeAll();
        Views.FreeAll();
        Textures.FreeAll();
        Buffers.FreeAll();
    }

    /// Gives each table's debugger registration back and drops its pool.
    ///
    /// The Beef's destructor did this through `~ delete _` on each field. Disposing in the
    /// same order FreeAll uses, since Dispose frees what is left as it goes.
    public void Dispose()
    {
        RayTracingPipelines.Dispose();
        AccelStructs.Dispose();
        QuerySets.Dispose();
        MeshPipelines.Dispose();
        ComputePipelines.Dispose();
        RenderPipelines.Dispose();
        PipelineCaches.Dispose();
        BindGroups.Dispose();
        PipelineLayouts.Dispose();
        BindGroupLayouts.Dispose();
        ShaderModules.Dispose();

        Samplers.Dispose();
        Views.Dispose();
        Textures.Dispose();
        Buffers.Dispose();
    }

    /// The object a handle names in `tables`, or null for a stale handle or no tables.
    public static VulkanBuffer? LookUp(VulkanTables? tables, BufferHandle handle) =>
        tables?.Buffers.Get(handle);

    public static VulkanTexture? LookUp(VulkanTables? tables, TextureHandle handle) =>
        tables?.Textures.Get(handle);

    public static VulkanTextureView? LookUp(VulkanTables? tables, TextureViewHandle handle) =>
        tables?.Views.Get(handle);

    public static VulkanSampler? LookUp(VulkanTables? tables, SamplerHandle handle) =>
        tables?.Samplers.Get(handle);

    public static VulkanShaderModule? LookUp(VulkanTables? tables,
        ShaderModuleHandle handle) => tables?.ShaderModules.Get(handle);

    public static VulkanBindGroupLayout? LookUp(VulkanTables? tables,
        BindGroupLayoutHandle handle) => tables?.BindGroupLayouts.Get(handle);

    public static VulkanBindGroup? LookUp(VulkanTables? tables, BindGroupHandle handle) =>
        tables?.BindGroups.Get(handle);

    public static VulkanPipelineLayout? LookUp(VulkanTables? tables,
        PipelineLayoutHandle handle) => tables?.PipelineLayouts.Get(handle);

    public static VulkanPipelineCache? LookUp(VulkanTables? tables,
        PipelineCacheHandle handle) => tables?.PipelineCaches.Get(handle);

    public static VulkanRenderPipeline? LookUp(VulkanTables? tables,
        RenderPipelineHandle handle) => tables?.RenderPipelines.Get(handle);

    public static VulkanComputePipeline? LookUp(VulkanTables? tables,
        ComputePipelineHandle handle) => tables?.ComputePipelines.Get(handle);

    public static VulkanMeshPipeline? LookUp(VulkanTables? tables,
        MeshPipelineHandle handle) => tables?.MeshPipelines.Get(handle);

    public static VulkanQuerySet? LookUp(VulkanTables? tables, QuerySetHandle handle) =>
        tables?.QuerySets.Get(handle);

    public static VulkanAccelStruct? LookUp(VulkanTables? tables, AccelStructHandle handle) =>
        tables?.AccelStructs.Get(handle);

    public static VulkanRayTracingPipeline? LookUp(VulkanTables? tables,
        RayTracingPipelineHandle handle) => tables?.RayTracingPipelines.Get(handle);
}
