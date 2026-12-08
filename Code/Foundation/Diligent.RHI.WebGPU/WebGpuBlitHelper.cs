using System;
using System.Collections.Generic;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// The internal fullscreen blit pass.
///
/// WebGPU has no image blit, so a scaling blit and every mip generation are a RENDER PASS that
/// samples the source into the destination, which is what a DX12 backend does for the same
/// reason.
///
/// The shader is WGSL and this is an INTERNAL pipeline with its own compact layout: no DXC, and
/// none of the register shifts the engine's own layouts carry. Pipelines are cached per
/// destination format, the format being the only thing that varies.
///
/// Colour only. A depth blit would need a depth output variant, which nothing asks for yet, and
/// a 3D texture would need a pass per slice; both fail rather than pretend.
public sealed unsafe class WebGpuBlitHelper
{
    /// UTF-8 at compile time, which is what WebGPU reads. Beef's string literal was already
    /// UTF-8 bytes; a C# string would have to be converted, and a u8 literal is the same
    /// bytes with no conversion and no allocation.
    private static ReadOnlySpan<byte> BlitWgsl => """
        @group(0) @binding(0) var sourceTexture : texture_2d<f32>;
        @group(0) @binding(1) var sourceSampler : sampler;
        struct VertexOutput {
          @builtin(position) position : vec4f,
          @location(0) uv : vec2f,
        }
        @vertex fn vertexMain(@builtin(vertex_index) index : u32) -> VertexOutput {
          var output : VertexOutput;
          let uv = vec2f(f32((index << 1u) & 2u), f32(index & 2u));
          output.position = vec4f(uv * 2.0 - 1.0, 0.0, 1.0);
          output.uv = vec2f(uv.x, 1.0 - uv.y);
          return output;
        }
        @fragment fn fragmentMain(input : VertexOutput) -> @location(0) vec4f {
          return textureSampleLevel(sourceTexture, sourceSampler, input.uv, 0.0);
        }
        """u8;

    private WGPUDevice* m_device;
    private WGPUShaderModule* m_shaderModule;
    private WGPUSampler* m_sampler;
    private WGPUBindGroupLayout* m_bindGroupLayout;
    private WGPUPipelineLayout* m_pipelineLayout;

    /// One cached pipeline per destination format. A dictionary where Beef scanned a list:
    /// the lookup was already by format, and a managed collection cannot hold the pointer, so
    /// it travels as an nint.
    private readonly Dictionary<WGPUTextureFormat, nint> m_pipelines = [];

    public void Initialize(WGPUDevice* device) => m_device = device;

    /// Releases everything cached, where Beef had a destructor.
    public void Release()
    {
        foreach (nint pipeline in m_pipelines.Values)
        {
            WgpuNative.wgpuRenderPipelineRelease((WGPURenderPipeline*)pipeline);
        }

        m_pipelines.Clear();

        if (m_pipelineLayout != null)
        {
            WgpuNative.wgpuPipelineLayoutRelease(m_pipelineLayout);
            m_pipelineLayout = null;
        }

        if (m_bindGroupLayout != null)
        {
            WgpuNative.wgpuBindGroupLayoutRelease(m_bindGroupLayout);
            m_bindGroupLayout = null;
        }

        if (m_sampler != null)
        {
            WgpuNative.wgpuSamplerRelease(m_sampler);
            m_sampler = null;
        }

        if (m_shaderModule != null)
        {
            WgpuNative.wgpuShaderModuleRelease(m_shaderModule);
            m_shaderModule = null;
        }
    }

    /// Records a fullscreen sample of one view into another on the given encoder.
    ///
    /// The views are read only here; the CALLER releases them. False when the destination
    /// format has no blit pipeline.
    public bool Blit(WGPUCommandEncoder* encoder, WGPUTextureView* sourceView,
        WGPUTextureView* destinationView, WGPUTextureFormat destinationFormat)
    {
        WGPURenderPipeline* pipeline = PipelineForFormat(destinationFormat);
        if (pipeline == null)
        {
            return false;
        }

        // `new` PER ELEMENT, not a zeroed array: an array's elements are zero filled and do
        // NOT run the parameterless constructor, and WGPUBindGroupEntry defaults its size to
        // the whole buffer rather than to nothing. Beef needed the same care for the same
        // reason, its fixed arrays zero filling too.
        WGPUBindGroupEntry* entries = stackalloc WGPUBindGroupEntry[2];
        entries[0] = new WGPUBindGroupEntry
        {
            binding = 0,
            textureView = sourceView,
        };

        entries[1] = new WGPUBindGroupEntry
        {
            binding = 1,
            sampler = m_sampler,
        };

        WGPUBindGroupDescriptor groupDesc = new WGPUBindGroupDescriptor
        {
            layout = m_bindGroupLayout,
            entryCount = 2,
            entries = entries,
        };

        WGPUBindGroup* group = WgpuNative.wgpuDeviceCreateBindGroup(m_device, &groupDesc);

        // `new` again, and here it MATTERS: depthSlice defaults to UNDEFINED, and a zeroed 0
        // is a real slice that WebGPU rejects on a 2D view.
        WGPURenderPassColorAttachment color = new WGPURenderPassColorAttachment
        {
            view = destinationView,
            loadOp = WGPULoadOp.WGPULoadOp_Clear,
            storeOp = WGPUStoreOp.WGPUStoreOp_Store,
        };

        WGPURenderPassDescriptor passDesc = new WGPURenderPassDescriptor
        {
            colorAttachmentCount = 1,
            colorAttachments = &color,
        };

        WGPURenderPassEncoder* pass =
            WgpuNative.wgpuCommandEncoderBeginRenderPass(encoder, &passDesc);
        WgpuNative.wgpuRenderPassEncoderSetPipeline(pass, pipeline);
        WgpuNative.wgpuRenderPassEncoderSetBindGroup(pass, 0, group, 0, null);

        // Three vertices, no buffers: the vertex shader derives a fullscreen triangle from the
        // index alone.
        WgpuNative.wgpuRenderPassEncoderDraw(pass, 3, 1, 0, 0);
        WgpuNative.wgpuRenderPassEncoderEnd(pass);
        WgpuNative.wgpuRenderPassEncoderRelease(pass);
        WgpuNative.wgpuBindGroupRelease(group);
        return true;
    }

    /// The module, sampler and layouts, which every format's pipeline shares.
    private void EnsureCommon()
    {
        if (m_shaderModule != null)
        {
            return;
        }

        fixed (byte* source = BlitWgsl)
        {
            WGPUShaderSourceWGSL wgsl = new WGPUShaderSourceWGSL();
            wgsl.chain.sType = WGPUSType.WGPUSType_ShaderSourceWGSL;
            wgsl.code = WebGpuConversions.ToWgpuStringView(source, BlitWgsl.Length);

            WGPUShaderModuleDescriptor moduleDesc = new WGPUShaderModuleDescriptor
            {
                nextInChain = &wgsl.chain,
            };

            m_shaderModule = WgpuNative.wgpuDeviceCreateShaderModule(m_device, &moduleDesc);
        }

        WGPUSamplerDescriptor samplerDesc = new WGPUSamplerDescriptor
        {
            magFilter = WGPUFilterMode.WGPUFilterMode_Linear,
            minFilter = WGPUFilterMode.WGPUFilterMode_Linear,
        };

        m_sampler = WgpuNative.wgpuDeviceCreateSampler(m_device, &samplerDesc);

        // ZERO FILLED here, deliberately, and unlike the entries above: webgpu.h initialises a
        // layout entry's four binding kinds with its own ZERO_INIT macros, so each reads as
        // BindingNotUsed rather than the Undefined its own INIT would give. The generator saw
        // that and emitted no constructor for this type, so a zeroed array IS the header's
        // intent. Beef wrote `.(.(), .())` out of caution; for this type it changes nothing.
        WGPUBindGroupLayoutEntry* entries = stackalloc WGPUBindGroupLayoutEntry[2];
        entries[0] = default;
        entries[0].binding = 0;
        entries[0].visibility = WGPUShaderStage.WGPUShaderStage_Fragment;
        entries[0].texture.sampleType = WGPUTextureSampleType.WGPUTextureSampleType_Float;
        entries[0].texture.viewDimension =
            WGPUTextureViewDimension.WGPUTextureViewDimension_2D;

        entries[1] = default;
        entries[1].binding = 1;
        entries[1].visibility = WGPUShaderStage.WGPUShaderStage_Fragment;
        entries[1].sampler.type = WGPUSamplerBindingType.WGPUSamplerBindingType_Filtering;

        WGPUBindGroupLayoutDescriptor layoutDesc = new WGPUBindGroupLayoutDescriptor
        {
            entryCount = 2,
            entries = entries,
        };

        m_bindGroupLayout = WgpuNative.wgpuDeviceCreateBindGroupLayout(m_device, &layoutDesc);

        fixed (WGPUBindGroupLayout** only = &m_bindGroupLayout)
        {
            WGPUPipelineLayoutDescriptor pipelineLayoutDesc =
                new WGPUPipelineLayoutDescriptor
                {
                    bindGroupLayoutCount = 1,
                    bindGroupLayouts = only,
                };

            m_pipelineLayout =
                WgpuNative.wgpuDeviceCreatePipelineLayout(m_device, &pipelineLayoutDesc);
        }
    }

    private WGPURenderPipeline* PipelineForFormat(WGPUTextureFormat format)
    {
        if (format == WGPUTextureFormat.WGPUTextureFormat_Undefined)
        {
            return null;
        }

        if (m_pipelines.TryGetValue(format, out nint cached))
        {
            return (WGPURenderPipeline*)cached;
        }

        EnsureCommon();
        if (m_shaderModule == null)
        {
            return null;
        }

        using WebGpuStrings.Label vertexName = new WebGpuStrings.Label("vertexMain");
        using WebGpuStrings.Label fragmentName = new WebGpuStrings.Label("fragmentMain");

        WGPURenderPipelineDescriptor pipelineDesc = new WGPURenderPipelineDescriptor
        {
            layout = m_pipelineLayout,
        };

        pipelineDesc.vertex.module = m_shaderModule;
        pipelineDesc.vertex.entryPoint = vertexName.View;

        // `new`, because a colour target defaults its write mask to All: a zeroed one writes
        // NOTHING, and the blit would clear the destination and draw nothing into it.
        WGPUColorTargetState target = new WGPUColorTargetState
        {
            format = format,
        };

        WGPUFragmentState fragment = new WGPUFragmentState
        {
            module = m_shaderModule,
            entryPoint = fragmentName.View,
            targetCount = 1,
            targets = &target,
        };

        pipelineDesc.fragment = &fragment;

        WGPURenderPipeline* pipeline =
            WgpuNative.wgpuDeviceCreateRenderPipeline(m_device, &pipelineDesc);
        if (pipeline == null)
        {
            return null;
        }

        m_pipelines[format] = (nint)pipeline;
        return pipeline;
    }
}
