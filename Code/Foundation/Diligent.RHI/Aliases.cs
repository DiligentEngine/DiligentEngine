// The handle and list aliases, global so every file sees them, as the Beef's typealiases were
// visible across its namespace.

// Names a device's buffer.
global using BufferHandle = Diligent.Core.Handle<Diligent.RHI.BufferTag>;

// Names a device's texture.
global using TextureHandle = Diligent.Core.Handle<Diligent.RHI.TextureTag>;

// Names a device's texture view.
global using TextureViewHandle = Diligent.Core.Handle<Diligent.RHI.TextureViewTag>;

// Names a device's sampler.
global using SamplerHandle = Diligent.Core.Handle<Diligent.RHI.SamplerTag>;

// Names a device's shader module.
global using ShaderModuleHandle = Diligent.Core.Handle<Diligent.RHI.ShaderModuleTag>;

// Names a device's bind group layout.
global using BindGroupLayoutHandle = Diligent.Core.Handle<Diligent.RHI.BindGroupLayoutTag>;

// Names a device's bind group.
global using BindGroupHandle = Diligent.Core.Handle<Diligent.RHI.BindGroupTag>;

// Names a device's pipeline layout.
global using PipelineLayoutHandle = Diligent.Core.Handle<Diligent.RHI.PipelineLayoutTag>;

// Names a device's pipeline cache.
global using PipelineCacheHandle = Diligent.Core.Handle<Diligent.RHI.PipelineCacheTag>;

// Names a device's render pipeline.
global using RenderPipelineHandle = Diligent.Core.Handle<Diligent.RHI.RenderPipelineTag>;

// Names a device's compute pipeline.
global using ComputePipelineHandle = Diligent.Core.Handle<Diligent.RHI.ComputePipelineTag>;

// Names a device's mesh pipeline.
global using MeshPipelineHandle = Diligent.Core.Handle<Diligent.RHI.MeshPipelineTag>;

// Names a device's query set.
global using QuerySetHandle = Diligent.Core.Handle<Diligent.RHI.QuerySetTag>;

// Names a device's accel struct.
global using AccelStructHandle = Diligent.Core.Handle<Diligent.RHI.AccelStructTag>;

// Names a device's ray tracing pipeline.
global using RayTracingPipelineHandle = Diligent.Core.Handle<Diligent.RHI.RayTracingPipelineTag>;

// The colour attachments of one render pass, held INLINE.
//
// Inline rather than a heap list because a pass descriptor is built per pass, often per frame,
// and the bound is small and fixed. Beef sized its FixedList with a const generic argument; the
// C# FixedList takes the BUFFER type instead, and Buffer8 is the eight MaxColorAttachments asks
// for.
global using ColorAttachmentList = Diligent.Core.FixedList<
    Diligent.RHI.ColorAttachment, Diligent.Core.Buffer8<Diligent.RHI.ColorAttachment>>;
