using System;

namespace Diligent.RHI.WebGPU;

/// A device's buffers, textures, views and samplers by handle, each table freeing its objects
/// through the device. Encoders, bind groups and transfer batches look a handle up here as they
/// record; a stale handle answers null.
public sealed class WebGpuTables : IDisposable
{
    public ResourceTable<BufferTag, WebGpuBuffer> Buffers { get; }

    public ResourceTable<TextureTag, WebGpuTexture> Textures { get; }

    public ResourceTable<TextureViewTag, WebGpuTextureView> Views { get; }

    public ResourceTable<SamplerTag, WebGpuSampler> Samplers { get; }

    public ResourceTable<ShaderModuleTag, WebGpuShaderModule> ShaderModules { get; }

    public ResourceTable<BindGroupLayoutTag, WebGpuBindGroupLayout> BindGroupLayouts { get; }

    public ResourceTable<BindGroupTag, WebGpuBindGroup> BindGroups { get; }

    public ResourceTable<PipelineLayoutTag, WebGpuPipelineLayout> PipelineLayouts { get; }

    public ResourceTable<PipelineCacheTag, WebGpuPipelineCache> PipelineCaches { get; }

    public ResourceTable<RenderPipelineTag, WebGpuRenderPipeline> RenderPipelines { get; }

    public ResourceTable<ComputePipelineTag, WebGpuComputePipeline> ComputePipelines { get; }

    public ResourceTable<QuerySetTag, WebGpuQuerySet> QuerySets { get; }

    /// `other` frees every kind past the first three (it knows each by its type).
    ///
    /// The Beef passed a static free function and a `void*` context beside it, its function
    /// pointers being unable to capture. A C# delegate closes over the device, so there is no
    /// context parameter, which is what VulkanTables does too.
    public WebGpuTables(SubmissionTracker tracker, Action<object> buffer,
        Action<object> texture, Action<object> other)
    {
        Buffers = new ResourceTable<BufferTag, WebGpuBuffer>(tracker, buffer, "Buffer");
        Textures = new ResourceTable<TextureTag, WebGpuTexture>(tracker, texture, "Texture");
        Views = new ResourceTable<TextureViewTag, WebGpuTextureView>(tracker, other,
            "TextureView");
        Samplers = new ResourceTable<SamplerTag, WebGpuSampler>(tracker, other, "Sampler");
        ShaderModules = new ResourceTable<ShaderModuleTag, WebGpuShaderModule>(tracker, other,
            "ShaderModule");
        BindGroupLayouts = new ResourceTable<BindGroupLayoutTag, WebGpuBindGroupLayout>(
            tracker, other, "BindGroupLayout");
        BindGroups = new ResourceTable<BindGroupTag, WebGpuBindGroup>(tracker, other,
            "BindGroup");
        PipelineLayouts = new ResourceTable<PipelineLayoutTag, WebGpuPipelineLayout>(tracker,
            other, "PipelineLayout");
        PipelineCaches = new ResourceTable<PipelineCacheTag, WebGpuPipelineCache>(tracker,
            other, "PipelineCache");
        RenderPipelines = new ResourceTable<RenderPipelineTag, WebGpuRenderPipeline>(tracker,
            other, "RenderPipeline");
        ComputePipelines = new ResourceTable<ComputePipelineTag, WebGpuComputePipeline>(tracker,
            other, "ComputePipeline");
        QuerySets = new ResourceTable<QuerySetTag, WebGpuQuerySet>(tracker, other, "QuerySet");
    }

    /// Frees what is still in them; views before the textures they are of.
    public void FreeAll()
    {
        QuerySets.FreeAll();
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

    public void Dispose()
    {
        QuerySets.Dispose();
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
    public static WebGpuBuffer? LookUp(WebGpuTables? tables, BufferHandle handle) =>
        tables?.Buffers.Get(handle);

    public static WebGpuTexture? LookUp(WebGpuTables? tables, TextureHandle handle) =>
        tables?.Textures.Get(handle);

    public static WebGpuTextureView? LookUp(WebGpuTables? tables, TextureViewHandle handle) =>
        tables?.Views.Get(handle);

    public static WebGpuSampler? LookUp(WebGpuTables? tables, SamplerHandle handle) =>
        tables?.Samplers.Get(handle);

    public static WebGpuShaderModule? LookUp(WebGpuTables? tables, ShaderModuleHandle handle) =>
        tables?.ShaderModules.Get(handle);

    public static WebGpuBindGroupLayout? LookUp(WebGpuTables? tables,
        BindGroupLayoutHandle handle) => tables?.BindGroupLayouts.Get(handle);

    public static WebGpuBindGroup? LookUp(WebGpuTables? tables, BindGroupHandle handle) =>
        tables?.BindGroups.Get(handle);

    public static WebGpuPipelineLayout? LookUp(WebGpuTables? tables,
        PipelineLayoutHandle handle) => tables?.PipelineLayouts.Get(handle);

    public static WebGpuPipelineCache? LookUp(WebGpuTables? tables,
        PipelineCacheHandle handle) => tables?.PipelineCaches.Get(handle);

    public static WebGpuRenderPipeline? LookUp(WebGpuTables? tables,
        RenderPipelineHandle handle) => tables?.RenderPipelines.Get(handle);

    public static WebGpuComputePipeline? LookUp(WebGpuTables? tables,
        ComputePipelineHandle handle) => tables?.ComputePipelines.Get(handle);

    public static WebGpuQuerySet? LookUp(WebGpuTables? tables, QuerySetHandle handle) =>
        tables?.QuerySets.Get(handle);
}
