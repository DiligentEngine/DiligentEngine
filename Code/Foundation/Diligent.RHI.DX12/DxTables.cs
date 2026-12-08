using System;

namespace Diligent.RHI.DX12;

/// A device's buffers, textures, views and samplers by handle, each table freeing its objects
/// through the device. Encoders, bind groups and transfer batches look a handle up here as they
/// record; a stale handle answers null.
internal sealed class DxTables : IDisposable
{
    public ResourceTable<BufferTag, DxBuffer> Buffers { get; }

    public ResourceTable<TextureTag, DxTexture> Textures { get; }

    public ResourceTable<TextureViewTag, DxTextureView> Views { get; }

    public ResourceTable<SamplerTag, DxSampler> Samplers { get; }

    public ResourceTable<ShaderModuleTag, DxShaderModule> ShaderModules { get; }

    public ResourceTable<BindGroupLayoutTag, DxBindGroupLayout> BindGroupLayouts { get; }

    public ResourceTable<BindGroupTag, DxBindGroup> BindGroups { get; }

    public ResourceTable<PipelineLayoutTag, DxPipelineLayout> PipelineLayouts { get; }

    public ResourceTable<PipelineCacheTag, DxPipelineCache> PipelineCaches { get; }

    public ResourceTable<RenderPipelineTag, DxRenderPipeline> RenderPipelines { get; }

    public ResourceTable<ComputePipelineTag, DxComputePipeline> ComputePipelines { get; }

    public ResourceTable<MeshPipelineTag, DxMeshPipeline> MeshPipelines { get; }

    public ResourceTable<QuerySetTag, DxQuerySet> QuerySets { get; }

    public ResourceTable<AccelStructTag, DxAccelStruct> AccelStructs { get; }

    public ResourceTable<RayTracingPipelineTag, DxRayTracingPipeline> RayTracingPipelines { get; }

    /// `other` frees every kind past the first four (it knows each by its type).
    ///
    /// The Beef passed a static free function and a `void*` context beside it, its function
    /// pointers being unable to capture. A C# delegate closes over the device, so there is no
    /// context parameter: see the free functions row in PORT_STATUS.
    public DxTables(SubmissionTracker tracker, Action<object> buffer, Action<object> texture,
        Action<object> view, Action<object> sampler, Action<object> other)
    {
        Buffers = new ResourceTable<BufferTag, DxBuffer>(tracker,
            buffer, "Buffer");
        Textures = new ResourceTable<TextureTag, DxTexture>(tracker,
            texture, "Texture");
        Views = new ResourceTable<TextureViewTag, DxTextureView>(tracker,
            view, "TextureView");
        Samplers = new ResourceTable<SamplerTag, DxSampler>(tracker,
            sampler, "Sampler");
        ShaderModules = new ResourceTable<ShaderModuleTag, DxShaderModule>(tracker,
            other, "ShaderModule");
        BindGroupLayouts = new ResourceTable<BindGroupLayoutTag, DxBindGroupLayout>(tracker,
            other, "BindGroupLayout");
        BindGroups = new ResourceTable<BindGroupTag, DxBindGroup>(tracker,
            other, "BindGroup");
        PipelineLayouts = new ResourceTable<PipelineLayoutTag, DxPipelineLayout>(tracker,
            other, "PipelineLayout");
        PipelineCaches = new ResourceTable<PipelineCacheTag, DxPipelineCache>(tracker,
            other, "PipelineCache");
        RenderPipelines = new ResourceTable<RenderPipelineTag, DxRenderPipeline>(tracker,
            other, "RenderPipeline");
        ComputePipelines = new ResourceTable<ComputePipelineTag, DxComputePipeline>(tracker,
            other, "ComputePipeline");
        MeshPipelines = new ResourceTable<MeshPipelineTag, DxMeshPipeline>(tracker,
            other, "MeshPipeline");
        QuerySets = new ResourceTable<QuerySetTag, DxQuerySet>(tracker,
            other, "QuerySet");
        AccelStructs = new ResourceTable<AccelStructTag, DxAccelStruct>(tracker,
            other, "AccelStruct");
        RayTracingPipelines = new ResourceTable<RayTracingPipelineTag, DxRayTracingPipeline>(tracker,
            other, "RayTracingPipeline");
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
        PipelineLayouts.FreeAll();
        BindGroups.FreeAll();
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
        PipelineLayouts.Dispose();
        BindGroups.Dispose();
        BindGroupLayouts.Dispose();
        ShaderModules.Dispose();

        Samplers.Dispose();
        Views.Dispose();
        Textures.Dispose();
        Buffers.Dispose();
    }

    /// The object a handle names in `tables`, or null for a stale handle or no tables.
    public static DxBuffer? LookUp(DxTables? tables, BufferHandle handle) =>
        tables?.Buffers.Get(handle);

    public static DxTexture? LookUp(DxTables? tables, TextureHandle handle) =>
        tables?.Textures.Get(handle);

    public static DxTextureView? LookUp(DxTables? tables, TextureViewHandle handle) =>
        tables?.Views.Get(handle);

    public static DxSampler? LookUp(DxTables? tables, SamplerHandle handle) =>
        tables?.Samplers.Get(handle);

    public static DxShaderModule? LookUp(DxTables? tables, ShaderModuleHandle handle) =>
        tables?.ShaderModules.Get(handle);

    public static DxBindGroupLayout? LookUp(DxTables? tables, BindGroupLayoutHandle handle) =>
        tables?.BindGroupLayouts.Get(handle);

    public static DxBindGroup? LookUp(DxTables? tables, BindGroupHandle handle) =>
        tables?.BindGroups.Get(handle);

    public static DxPipelineLayout? LookUp(DxTables? tables, PipelineLayoutHandle handle) =>
        tables?.PipelineLayouts.Get(handle);

    public static DxPipelineCache? LookUp(DxTables? tables, PipelineCacheHandle handle) =>
        tables?.PipelineCaches.Get(handle);

    public static DxRenderPipeline? LookUp(DxTables? tables, RenderPipelineHandle handle) =>
        tables?.RenderPipelines.Get(handle);

    public static DxComputePipeline? LookUp(DxTables? tables, ComputePipelineHandle handle) =>
        tables?.ComputePipelines.Get(handle);

    public static DxMeshPipeline? LookUp(DxTables? tables, MeshPipelineHandle handle) =>
        tables?.MeshPipelines.Get(handle);

    public static DxQuerySet? LookUp(DxTables? tables, QuerySetHandle handle) =>
        tables?.QuerySets.Get(handle);

    public static DxAccelStruct? LookUp(DxTables? tables, AccelStructHandle handle) =>
        tables?.AccelStructs.Get(handle);

    public static DxRayTracingPipeline? LookUp(DxTables? tables, RayTracingPipelineHandle handle) =>
        tables?.RayTracingPipelines.Get(handle);
}
