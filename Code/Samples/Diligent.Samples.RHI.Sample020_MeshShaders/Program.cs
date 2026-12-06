using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;

namespace Diligent.Samples.RHI.Sample020_MeshShaders;

/// What the mesh shader is handed each frame.
[StructLayout(LayoutKind.Sequential)]
internal struct PushData
{
    public float Time;
    public float AspectRatio;
    public float Pad0;
    public float Pad1;
}

/// A rotating triangle produced entirely by a MESH SHADER.
///
/// There is no vertex buffer, no index buffer and no vertex shader: the mesh shader emits the
/// vertices and the one triangle joining them. That is the point of the stage, and it is why the
/// pipeline is a mesh pipeline rather than a render pipeline.
internal sealed unsafe class MeshShaderSample : SampleApp
{
    private ShaderModuleHandle m_meshModule = ShaderModuleHandle.Invalid;
    private ShaderModuleHandle m_fragmentModule = ShaderModuleHandle.Invalid;
    private PipelineLayoutHandle m_pipelineLayout = PipelineLayoutHandle.Invalid;
    private MeshPipelineHandle m_meshPipeline = MeshPipelineHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;

    protected override string Title => "Sample020 - Mesh Shaders (Rotating Triangle)";

    protected override DeviceFeatures RequiredFeatures
    {
        get
        {
            DeviceFeatures features = new DeviceFeatures
            {
                MeshShaders = true,
            };
            return features;
        }
    }

    protected override Result OnInit()
    {
        if (!Device!.Features.MeshShaders)
        {
            Console.Error.WriteLine("Sample020: this device does not support mesh shaders");
            return ErrorCode.NotSupported;
        }

        // SHADER MODEL 6.5: the mesh stage does not exist below it, and the default 6.0 would
        // fail to compile rather than fail to link.
        if (!LoadShader("Sample020_MeshShaders/MeshShader.hlsl", Shaders.ShaderStage.Mesh,
            "MSMain", "MeshShader", "6_5").TryGetValue(out ShaderModuleHandle meshModule))
        {
            return ErrorCode.Unknown;
        }

        m_meshModule = meshModule;

        if (!LoadShader("Sample020_MeshShaders/FragmentShader.hlsl",
            Shaders.ShaderStage.Fragment, "PSMain", "FragmentShader")
            .TryGetValue(out ShaderModuleHandle fragmentModule))
        {
            return ErrorCode.Unknown;
        }

        m_fragmentModule = fragmentModule;

        if (!CreatePipeline().IsOk)
        {
            return ErrorCode.Unknown;
        }

        if (!Device.CreateCommandPool(QueueType.Graphics).TryGetValue(out ICommandPool? pool))
        {
            return ErrorCode.Unknown;
        }

        m_pool = pool;

        if (!Device.CreateFence(0).TryGetValue(out IFence? fence))
        {
            return ErrorCode.Unknown;
        }

        m_fence = fence;
        return Result.Ok;
    }

    protected override void OnRender()
    {
        if (m_fenceValue > 0)
        {
            _ = m_fence!.Wait(m_fenceValue);
        }

        if (!SwapChain!.AcquireNextImage().IsOk)
        {
            return;
        }

        m_pool!.Reset();
        if (!m_pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
        {
            return;
        }

        encoder!.TransitionTexture(SwapChain.CurrentTexture, ResourceState.Undefined,
            ResourceState.RenderTarget);

        ColorAttachment colorAttachment = new ColorAttachment
        {
            View = SwapChain.CurrentTextureView,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = new ClearColor(0.05f, 0.05f, 0.08f, 1.0f),
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);

        IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc)!;
        pass.SetViewport(0, 0, Width, Height, 0, 1);
        pass.SetScissor(0, 0, Width, Height);

        // Mesh shading is an EXTENSION on the pass, not part of its base interface: a backend
        // without it simply does not offer this.
        if (pass is IMeshShaderPassExt meshPass)
        {
            meshPass.SetMeshPipeline(m_meshPipeline);

            // AFTER the pipeline is bound: push constants belong to the bound layout.
            PushData pushData = new PushData
            {
                Time = TotalTime,
                AspectRatio = (float)Width / Height,
            };

            // Through the PASS, not the extension: push constants belong to the pipeline layout,
            // which is the same one either way.
            pass.SetPushConstants(ShaderStage.Mesh, 0, (uint)sizeof(PushData), &pushData);

            // ONE workgroup: the shader's numthreads is one, and it emits the whole triangle by
            // itself.
            meshPass.DrawMeshTasks(1, 1, 1);
        }

        pass.End();

        encoder.TransitionTexture(SwapChain.CurrentTexture, ResourceState.RenderTarget,
            ResourceState.Present);

        ICommandBuffer commandBuffer = encoder.Finish()!;
        m_fenceValue++;
        ICommandBuffer[] buffers = [commandBuffer];
        GraphicsQueue!.SubmitFrame(buffers, SwapChain, m_fence!, m_fenceValue);
        _ = SwapChain.Present(GraphicsQueue);
        m_pool.DestroyEncoder(ref encoder);
    }

    protected override void OnShutdown()
    {
        if (m_fence != null)
        {
            Device!.DestroyFence(ref m_fence);
        }

        if (m_pool != null)
        {
            Device!.DestroyCommandPool(ref m_pool);
        }

        if (m_meshPipeline.IsValid)
        {
            Device!.DestroyMeshPipeline(ref m_meshPipeline);
        }

        if (m_pipelineLayout.IsValid)
        {
            Device!.DestroyPipelineLayout(ref m_pipelineLayout);
        }

        if (m_fragmentModule.IsValid)
        {
            Device!.DestroyShaderModule(ref m_fragmentModule);
        }

        if (m_meshModule.IsValid)
        {
            Device!.DestroyShaderModule(ref m_meshModule);
        }
    }

    private Result CreatePipeline()
    {
        // Visible to the MESH stage, which is where the geometry is built.
        PushConstantRange[] pushConstants =
        [
            new PushConstantRange
            {
                Stages = ShaderStage.Mesh, Offset = 0, Size = (uint)sizeof(PushData),
            },
        ];

        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
        {
            PushConstantRanges = pushConstants,
            Label = "MeshPipelineLayout",
        };

        if (!Device!.CreatePipelineLayout(pipelineLayoutDesc)
            .TryGetValue(out PipelineLayoutHandle pipelineLayout))
        {
            return ErrorCode.Unknown;
        }

        m_pipelineLayout = pipelineLayout;

        ColorTargetState colorTarget = new ColorTargetState
        {
            Format = SwapChain!.Format,
            WriteMask = ColorWriteMask.All,
        };

        ColorTargetState[] targets = [colorTarget];

        MeshPipelineDesc desc = new MeshPipelineDesc
        {
            Layout = m_pipelineLayout,
            Mesh = new ProgrammableStage(m_meshModule, "MSMain", ShaderStage.Mesh),
            Fragment = new FragmentState
            {
                Shader = new ProgrammableStage(m_fragmentModule, "PSMain",
                    ShaderStage.Fragment),
                Targets = targets,
            },
            ColorTargets = targets,
            Label = "MeshShaderPipeline",
        };

        if (!Device.CreateMeshPipeline(desc).TryGetValue(out MeshPipelineHandle pipeline))
        {
            return ErrorCode.Unknown;
        }

        m_meshPipeline = pipeline;
        return Result.Ok;
    }
}

internal static class Program
{
    public static int Main(string[] args)
    {
        using MeshShaderSample app = new MeshShaderSample();
        return app.Run(args);
    }
}
