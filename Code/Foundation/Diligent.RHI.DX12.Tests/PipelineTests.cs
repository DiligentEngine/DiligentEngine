using System;
using Diligent.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D;
using Xunit;

namespace Diligent.RHI.DX12.Tests;

/// A real draw, through a real root signature, read back pixel for pixel.
///
/// This is the case the rest of the suite leads up to, and the only one that exercises the
/// whole descriptor path at once: DxBindGroupLayout turns the RHI's flat bindings into table
/// offsets, DxPipelineLayout flattens those into root parameters and SERIALISES the signature,
/// DxBindGroup writes a constant buffer view into the CPU heap, and the render pass encoder
/// STAGES that descriptor into the shader visible heap and binds the table. A mistake anywhere
/// in that chain shows here as the wrong colour, or as nothing drawn at all.
///
/// The shaders are compiled at RUN TIME with D3DCompile, the same way the backend's own blit
/// pipeline is: D3D12 accepts shader model 5.1 bytecode, and cooking a test shader would put it
/// in the asset pipeline.
public sealed unsafe class PipelineTests
{
    /// A fullscreen triangle whose colour comes from a constant buffer at b0, space0, which is
    /// where group zero binding zero lands under this backend's root signature scheme.
    private static ReadOnlySpan<byte> VertexSource => """
        float4 main(uint vertexId : SV_VertexID) : SV_Position {
            float2 uv = float2((vertexId << 1) & 2, vertexId & 2);
            return float4(uv * float2(2, -2) + float2(-1, 1), 0, 1);
        }
        """u8;

    private static ReadOnlySpan<byte> PixelSource => """
        cbuffer Tint : register(b0, space0) { float4 Colour; };
        float4 main(float4 pos : SV_Position) : SV_Target { return Colour; }
        """u8;

    [Fact]
    public void ADrawThroughARootSignatureReadsBackItsConstantBuffersColour()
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
            const uint Size = 4;

            if (!TryCompile(VertexSource, "vs_5_1", out byte[] vsCode, out string vsError))
            {
                Assert.Skip($"D3DCompile is unavailable or refused the shader: {vsError}");
                return;
            }

            Assert.True(TryCompile(PixelSource, "ps_5_1", out byte[] psCode,
                out string psError), psError);

            Assert.True(device.CreateShaderModule(new ShaderModuleDesc
            {
                Code = vsCode,
                EntryPoint = "main",
            }).TryGetValue(out ShaderModuleHandle vs));

            Assert.True(device.CreateShaderModule(new ShaderModuleDesc
            {
                Code = psCode,
                EntryPoint = "main",
            }).TryGetValue(out ShaderModuleHandle ps));

            // One uniform buffer at binding zero, which becomes a CBV descriptor range in a
            // table at register space zero.
            BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc
            {
                Entries = new BindGroupLayoutEntry[]
                {
                    BindGroupLayoutEntry.UniformBuffer(0, ShaderStage.Fragment),
                },
            };

            Assert.True(device.CreateBindGroupLayout(layoutDesc).TryGetValue(
                out BindGroupLayoutHandle layout));

            // The colour the shader will read: a value no clear would produce.
            BufferDesc tintDesc = new BufferDesc
            {
                Size = 16,
                Usage = BufferUsage.Uniform,
                Memory = MemoryLocation.CpuToGpu,
            };

            Assert.True(device.CreateBuffer(tintDesc).TryGetValue(out BufferHandle tint));

            float* tintBytes = (float*)device.Map(tint);
            Assert.True(tintBytes != null);
            tintBytes[0] = 0.0f;
            tintBytes[1] = 1.0f;
            tintBytes[2] = 1.0f;
            tintBytes[3] = 1.0f;
            device.Unmap(tint);

            BindGroupDesc groupDesc = new BindGroupDesc
            {
                Layout = layout,
                Entries = new BindGroupEntry[]
                {
                    BindGroupEntry.BufferEntry(tint, 0, 16),
                },
            };

            Assert.True(device.CreateBindGroup(groupDesc).TryGetValue(
                out BindGroupHandle group));

            PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
            {
                BindGroupLayouts = new BindGroupLayoutHandle[] { layout },
            };

            Assert.True(device.CreatePipelineLayout(pipelineLayoutDesc).TryGetValue(
                out PipelineLayoutHandle pipelineLayout),
                "the root signature serialises and creates");

            ColorTargetState targetState = new ColorTargetState
            {
                Format = TextureFormat.RGBA8Unorm,
            };

            RenderPipelineDesc pipelineDesc = new RenderPipelineDesc
            {
                Layout = pipelineLayout,
                Fragment = new FragmentState
                {
                    Shader = new ProgrammableStage
                    {
                        Module = ps,
                        EntryPoint = "main",
                        Stage = ShaderStage.Fragment,
                    },
                    Targets = new ColorTargetState[] { targetState },
                },
            };

            pipelineDesc.Vertex.Shader = new ProgrammableStage
            {
                Module = vs,
                EntryPoint = "main",
                Stage = ShaderStage.Vertex,
            };

            // No vertex buffers at all: the vertex shader builds the triangle from its id, so
            // the input layout is empty and the pipeline must accept that.
            Assert.True(device.CreateRenderPipeline(pipelineDesc).TryGetValue(
                out RenderPipelineHandle pipeline));

            TextureDesc targetDesc =
                TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, Size, Size);
            targetDesc.Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc;
            Assert.True(device.CreateTexture(targetDesc).TryGetValue(
                out TextureHandle target));

            Assert.True(device.CreateTextureView(target, new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
            }).TryGetValue(out TextureViewHandle view));

            BufferDesc readbackDesc = new BufferDesc
            {
                Size = Size * 256,
                Usage = BufferUsage.CopyDst,
                Memory = MemoryLocation.GpuToCpu,
            };

            Assert.True(device.CreateBuffer(readbackDesc).TryGetValue(
                out BufferHandle readback));

            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

            RenderPassDesc pass = new RenderPassDesc();
            pass.ColorAttachments.Add(new ColorAttachment
            {
                View = view,
                LoadOp = LoadOp.Clear,

                // Cleared to opaque BLACK, so a pixel that stays black is a pixel the draw
                // never reached and the case fails rather than passing on the clear.
                ClearValue = ClearColor.Black,
            });

            IRenderPassEncoder renderPass = encoder!.BeginRenderPass(pass);
            renderPass.SetViewport(0, 0, Size, Size);
            renderPass.SetScissor(0, 0, Size, Size);
            renderPass.SetPipeline(pipeline);
            renderPass.SetBindGroup(0, group);
            renderPass.Draw(3);
            renderPass.End();

            BarrierGroup toCopy = new BarrierGroup
            {
                TextureBarriers = new TextureBarrier[]
                {
                    new TextureBarrier
                    {
                        Texture = target,
                        NewState = ResourceState.CopySrc,
                    },
                },
            };

            encoder.Barrier(toCopy);

            encoder.CopyTextureToBuffer(target, readback, new BufferTextureCopyRegion
            {
                BytesPerRow = 256,
                RowsPerImage = Size,
                TextureExtent = new Extent3D(Size, Size, 1),
            });

            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            ICommandBuffer[] submitted = [encoder.Finish()];
            device.GetQueue(QueueType.Graphics, 0).Submit(submitted, fence, 1);
            Assert.True(fence!.Wait(1, ulong.MaxValue));

            byte* pixels = (byte*)device.Map(readback);
            Assert.True(pixels != null);

            // CYAN, from the constant buffer, everywhere the fullscreen triangle covered. A
            // root signature that bound nothing would read zeros and come back black; a
            // descriptor staged to the wrong offset would read some other buffer.
            for (uint y = 0; y < Size; y++)
            {
                for (uint x = 0; x < Size; x++)
                {
                    byte* px = pixels + (y * 256) + (x * 4);
                    Assert.Equal(0, px[0]);
                    Assert.Equal(255, px[1]);
                    Assert.Equal(255, px[2]);
                    Assert.Equal(255, px[3]);
                }
            }

            device.Unmap(readback);

            device.WaitIdle();
            Assert.False(device.IsLost());

            device.DestroyFence(ref fence);
            pool.DestroyEncoder(ref encoder);
            device.DestroyCommandPool(ref pool);
            device.DestroyBuffer(ref readback);
            device.DestroyTextureView(ref view);
            device.DestroyTexture(ref target);
            device.DestroyRenderPipeline(ref pipeline);
            device.DestroyPipelineLayout(ref pipelineLayout);
            device.DestroyBindGroup(ref group);
            device.DestroyBuffer(ref tint);
            device.DestroyBindGroupLayout(ref layout);
            device.DestroyShaderModule(ref ps);
            device.DestroyShaderModule(ref vs);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// A WIREFRAME fill is a real D3D12 fill mode, unlike WebGPU where it has no shape at all,
    /// so the pipeline is made rather than refused. The sibling case in the WebGPU suite
    /// asserts the opposite, which is the point.
    [Fact]
    public void AWireframeFillIsAcceptedWhereWebGpuRefusesIt()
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
            Assert.True(device.Features.FillModeWireframe, "DX12 has a wireframe fill");

            if (!TryCompile(VertexSource, "vs_5_1", out byte[] vsCode, out string vsError))
            {
                Assert.Skip($"D3DCompile is unavailable or refused the shader: {vsError}");
                return;
            }

            Assert.True(device.CreateShaderModule(new ShaderModuleDesc
            {
                Code = vsCode,
                EntryPoint = "main",
            }).TryGetValue(out ShaderModuleHandle vs));

            Assert.True(device.CreatePipelineLayout(new PipelineLayoutDesc()).TryGetValue(
                out PipelineLayoutHandle emptyLayout),
                "a layout binding nothing is still a root signature");

            RenderPipelineDesc desc = new RenderPipelineDesc
            {
                Layout = emptyLayout,
            };

            desc.Vertex.Shader = new ProgrammableStage
            {
                Module = vs,
                EntryPoint = "main",
                Stage = ShaderStage.Vertex,
            };

            desc.Primitive.FillMode = FillMode.Wireframe;

            Assert.True(device.CreateRenderPipeline(desc).TryGetValue(
                out RenderPipelineHandle pipeline),
                "a wireframe pipeline builds on DX12");

            device.DestroyRenderPipeline(ref pipeline);
            device.DestroyPipelineLayout(ref emptyLayout);
            device.DestroyShaderModule(ref vs);

            device.WaitIdle();
            Assert.False(device.IsLost());
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// `source` compiled for `target`, or false with what the compiler said.
    ///
    /// D3DCompile lives in D3DCOMPILER_47.dll, which is a Windows SDK redistributable rather
    /// than part of the OS, so a machine without it skips rather than fails: the backend's own
    /// blit pipeline has the same dependency and the same tolerance.
    private static bool TryCompile(ReadOnlySpan<byte> source, string target,
        out byte[] bytecode, out string error)
    {
        bytecode = [];
        error = string.Empty;

        ID3DBlob* code = null;
        ID3DBlob* errors = null;

        try
        {
            HRESULT hr;
            try
            {
                hr = PInvoke.D3DCompile(source, null, null, null, "main", target, 0, 0,
                    &code, &errors);
            }
            catch (DllNotFoundException notFound)
            {
                error = notFound.Message;
                return false;
            }

            if (hr.Failed || (code == null))
            {
                error = (errors != null) ? DxStrings.FromBlob(errors)
                    : $"0x{(uint)hr.Value:X8}";
                return false;
            }

            bytecode = new ReadOnlySpan<byte>(code->GetBufferPointer(),
                (int)code->GetBufferSize()).ToArray();
            return true;
        }
        finally
        {
            if (code != null)
            {
                _ = code->Release();
            }

            if (errors != null)
            {
                _ = errors->Release();
            }
        }
    }
}
