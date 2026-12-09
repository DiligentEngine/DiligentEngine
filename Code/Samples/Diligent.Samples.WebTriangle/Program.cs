using System;
using System.Text;
using Diligent.Core;
using Diligent.RHI;
using Diligent.RHI.WebGPU;
using Diligent.Shell;
using Diligent.Shell.Web;

namespace Diligent.Samples.WebTriangle;

/// The smallest thing that proves the browser stack is wired: a canvas shell, a WebGPU device on
/// it, a swap chain, and one WGSL triangle recorded into it every frame.
///
/// Deliberately NOT a raw wgpu sample. The point is the chain the engine adds, shell to surface
/// to backend, which is what the rest of the web tier stands on; a triangle through wgpu directly
/// would skip exactly that.
///
/// The triangle carries its own weight as a DIAGNOSTIC: it is the only sample that creates a
/// shader module without the content pipeline in the way, so it separates "WGSL does not reach
/// the browser" from "the shader pack does not load".
///
/// Position and colour are selected by vertex index out of arrays baked into the shader, so there
/// is no vertex buffer and no bind group to get wrong.
internal static class Program
{
    /// Browsers ingest WGSL directly and there is no runtime HLSL compiler on the web, so the
    /// source is the shader: nothing here is cooked.
    private const string TriangleWgsl = """
        struct VSOut {
            @builtin(position) position : vec4f,
            @location(0) color : vec3f,
        };
        @vertex fn vs(@builtin(vertex_index) index : u32) -> VSOut {
            var positions = array<vec2f, 3>(
                vec2f( 0.0,  0.5),
                vec2f( 0.5, -0.5),
                vec2f(-0.5, -0.5));
            var colors = array<vec3f, 3>(
                vec3f(1.0, 0.0, 0.0),
                vec3f(0.0, 1.0, 0.0),
                vec3f(0.0, 0.0, 1.0));
            var out : VSOut;
            out.position = vec4f(positions[index], 0.0, 1.0);
            out.color = colors[index];
            return out;
        }
        @fragment fn fs(in : VSOut) -> @location(0) vec4f {
            return vec4f(in.color, 1.0);
        }
        """;

    private static WebShell? s_shell;
    private static IBackend? s_backend;
    private static IDevice? s_device;
    private static ISurface? s_surface;
    private static ISwapChain? s_swapChain;
    private static ICommandPool? s_pool;
    private static uint s_frame;
    private static ShaderModuleHandle s_shader;
    private static BindGroupLayoutHandle s_bindGroupLayout;
    private static PipelineLayoutHandle s_pipelineLayout;
    private static RenderPipelineHandle s_pipeline;

    private static int Main()
    {
        s_shell = new WebShell();
        IWindow? window = s_shell.MainWindow;
        if (window == null)
        {
            Console.Error.WriteLine("WebTriangle: the shell produced no canvas");
            return 1;
        }

        if (!WebGpuRhi.CreateBackend().TryGetValue(out IBackend? backend))
        {
            Console.Error.WriteLine(
                "WebTriangle: no WebGPU. A recent Chrome or Edge is needed.");
            return 1;
        }

        s_backend = backend;

        // The canvas selector IS the native handle on web: see WebWindow.Native.
        NativeWindow native = window.Native;
        if (!s_backend!.CreateSurface(native.Window, native.Display, SurfacePlatform.Web)
            .TryGetValue(out ISurface? surface))
        {
            Console.Error.WriteLine("WebTriangle: the canvas surface could not be created");
            return 1;
        }

        s_surface = surface;

        ReadOnlySpan<IAdapter> adapters = s_backend.EnumerateAdapters();
        if (adapters.IsEmpty)
        {
            Console.Error.WriteLine("WebTriangle: no adapters");
            return 1;
        }

        if (!adapters[0].CreateDevice(new DeviceDesc()).TryGetValue(out IDevice? device))
        {
            Console.Error.WriteLine("WebTriangle: the device could not be created");
            return 1;
        }

        s_device = device;

        SwapChainDesc desc = new SwapChainDesc
        {
            Width = window.Width,
            Height = window.Height,
            Format = TextureFormat.BGRA8Unorm,
            PresentMode = PresentMode.Fifo,
            BufferCount = 2,
            Label = "canvas",
        };

        if (!s_device!.CreateSwapChain(s_surface!, desc).TryGetValue(out ISwapChain? swapChain))
        {
            Console.Error.WriteLine("WebTriangle: the swap chain could not be created");
            return 1;
        }

        s_swapChain = swapChain;

        if (!s_device.CreateCommandPool(QueueType.Graphics).TryGetValue(out ICommandPool? pool))
        {
            return 1;
        }

        s_pool = pool;

        Console.WriteLine("WebTriangle: WebGPU is up on the canvas");

        // A failure here leaves s_pipeline invalid and the frame falls back to the clear alone,
        // which is the signal that the device came up but shaders did not.
        if (CreatePipeline().IsError)
        {
            Console.Error.WriteLine("WebTriangle: no pipeline, clearing only");
        }

        // The browser owns the cadence, so Main ENDS here rather than looping: a browser cannot
        // be blocked. WebFrameLoop stands in for Runtime.Web, which is not ported yet.
        if (!WebFrameLoop.Run(Frame))
        {
            Console.Error.WriteLine("WebTriangle: not a browser, so there is no frame loop");
            return 1;
        }

        return 0;
    }

    private static Result CreatePipeline()
    {
        // The WGSL TEXT is the blob: ShaderModuleDesc.Code is bytes for SPIR-V and DXIL, and
        // source for WGSL. No terminator, the length carries it. The Beef handed over the
        // string's own bytes; C# has to encode, and UTF-8 is what the browser reads.
        ShaderModuleDesc moduleDesc = new ShaderModuleDesc
        {
            Code = Encoding.UTF8.GetBytes(TriangleWgsl),
            Label = "TriangleWGSL",
        };

        if (!s_device!.CreateShaderModule(moduleDesc).TryGetValue(out ShaderModuleHandle shader))
        {
            Console.Error.WriteLine("WebTriangle: the shader module could not be created");
            return Result.Fail(ErrorCode.Unknown);
        }

        s_shader = shader;

        // EMPTY, but not absent: the shader declares no bindings, and a pipeline layout with no
        // groups at all is a different thing from one group that happens to be empty.
        BindGroupLayoutDesc bglDesc = new BindGroupLayoutDesc
        {
            Label = "EmptyBGL",
        };

        if (!s_device.CreateBindGroupLayout(bglDesc).TryGetValue(
            out BindGroupLayoutHandle bgl))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        s_bindGroupLayout = bgl;

        PipelineLayoutDesc plDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = new[] { s_bindGroupLayout },
            Label = "TrianglePL",
        };

        if (!s_device.CreatePipelineLayout(plDesc).TryGetValue(
            out PipelineLayoutHandle pipelineLayout))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        s_pipelineLayout = pipelineLayout;

        ColorTargetState colorTarget = new ColorTargetState
        {
            // The swap chain's ACTUAL format, not the one the desc asked for. On a canvas the
            // browser negotiates its own and hands back what it chose, so a hard coded format is
            // a pipeline/pass incompatibility at the first draw rather than a wrong colour.
            Format = s_swapChain!.Format,
            WriteMask = ColorWriteMask.All,
        };

        FragmentState fragment = new FragmentState
        {
            Shader = new ProgrammableStage(s_shader, "fs", ShaderStage.Fragment),
            Targets = new[] { colorTarget },
        };

        RenderPipelineDesc pipelineDesc = new RenderPipelineDesc
        {
            Layout = s_pipelineLayout,
            Fragment = fragment,
            Label = "TrianglePipeline",
        };

        pipelineDesc.Vertex.Shader = new ProgrammableStage(s_shader, "vs", ShaderStage.Vertex);
        pipelineDesc.Primitive.Topology = PrimitiveTopology.TriangleList;

        if (!s_device.CreateRenderPipeline(pipelineDesc).TryGetValue(
            out RenderPipelineHandle pipeline))
        {
            Console.Error.WriteLine("WebTriangle: the render pipeline could not be created");
            return Result.Fail(ErrorCode.Unknown);
        }

        s_pipeline = pipeline;
        return Result.Ok;
    }

    private static void Frame()
    {
        s_shell!.ProcessEvents();
        if (!s_shell.IsRunning)
        {
            WebFrameLoop.Cancel();
            return;
        }

        if (s_swapChain!.AcquireNextImage().IsError)
        {
            return;
        }

        if (!s_pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
        {
            return;
        }

        // A colour that walks, so a still frame is visibly distinguishable from a stalled one.
        float t = s_frame * 0.01f;

        ColorAttachment colorAttachment = new ColorAttachment
        {
            View = s_swapChain.CurrentTextureView,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = new ClearColor
            {
                R = System.Math.Abs((float)System.Math.Sin(t)),
                G = 0.2f,
                B = 0.6f,
                A = 1.0f,
            },
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);

        IRenderPassEncoder pass = encoder!.BeginRenderPass(passDesc);
        if (s_pipeline.IsValid)
        {
            pass.SetPipeline(s_pipeline);
            pass.SetViewport(0, 0, s_swapChain.Width, s_swapChain.Height);
            pass.SetScissor(0, 0, s_swapChain.Width, s_swapChain.Height);
            pass.Draw(3);
        }

        pass.End();

        encoder.TransitionTexture(s_swapChain.CurrentTexture, ResourceState.RenderTarget,
            ResourceState.Present);

        ICommandBuffer? commands = encoder.Finish();
        if (commands != null)
        {
            IQueue queue = s_device!.GetQueue(QueueType.Graphics, 0);
            ICommandBuffer[] buffers = [commands];
            queue.Submit(buffers);
            _ = s_swapChain.Present(queue);
        }

        s_pool.DestroyEncoder(ref encoder);
        s_frame++;
    }
}
