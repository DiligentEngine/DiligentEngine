using System;
using Diligent.Core;
using Diligent.RHI;
using Diligent.RHI.WebGPU;
using Diligent.Shell;
using Diligent.Shell.Web;

namespace Diligent.Samples.WebLifetimeCheck;

/// In a browser, GPU resources destroyed while work still uses them stay alive for that work.
///
/// The WebGPU backend frees a destroyed buffer, texture, view or sampler at once, releasing its
/// reference, on the ground that what recorded and submitted work uses holds references of its
/// own. This app tests that every frame. It makes a texture, its view, a sampler, a uniform
/// buffer and a bind group, records a full screen draw that samples them, and then destroys them:
/// on even frames right after recording, before the frame's commands are submitted, and on odd
/// frames at the start of the next frame, after the submit and before the browser has run it. If
/// the browser did not keep them, it reports "Destroyed ... used in a submit" (or a lost device)
/// to the console and the frame is dropped. The app logs its frame count; a clean console beside
/// it is the pass.
///
/// The browser build publishes a site, as the WebTriangle sample does; open its page in a WebGPU
/// browser over https.
internal static class Program
{
    /// A full screen triangle sampling the frame's texture, tinted by its uniform. Bindings are
    /// the WebGPU backend's shifted ones: uniforms from 0, textures from 100, samplers from 300.
    private const string LifetimeWgsl = """
        struct Tint { color : vec4f };
        @group(0) @binding(0) var<uniform> tint : Tint;
        @group(0) @binding(100) var image : texture_2d<f32>;
        @group(0) @binding(300) var imageSampler : sampler;

        struct VSOut {
            @builtin(position) position : vec4f,
            @location(0) uv : vec2f,
        };
        @vertex fn vs(@builtin(vertex_index) index : u32) -> VSOut {
            var corners = array<vec2f, 3>(vec2f(-1.0, -1.0), vec2f(3.0, -1.0), vec2f(-1.0, 3.0));
            var out : VSOut;
            out.position = vec4f(corners[index], 0.0, 1.0);
            out.uv = corners[index] * vec2f(0.5, -0.5) + vec2f(0.5, 0.5);
            return out;
        }
        @fragment fn fs(in : VSOut) -> @location(0) vec4f {
            return textureSample(image, imageSampler, in.uv * 4.0) * tint.color;
        }
        """;

    private const uint ImageSize = 8;
    private const uint ReportEvery = 300;

    private static WebShell? s_shell;
    private static IBackend? s_backend;
    private static IDevice? s_device;
    private static ISurface? s_surface;
    private static ISwapChain? s_swapChain;
    private static ICommandPool? s_pool;
    private static ShaderModuleHandle s_shader;
    private static BindGroupLayoutHandle s_layout;
    private static PipelineLayoutHandle s_pipelineLayout;
    private static RenderPipelineHandle s_pipeline;

    /// Last frame's set: submitted, and the browser may not have run it yet.
    private static FrameSet s_submitted;

    private static uint s_frames;

    public static int Main(string[] args)
    {
        s_shell = new WebShell();
        IWindow? window = s_shell.MainWindow;
        if (window == null)
        {
            Console.Error.WriteLine("WebLifetimeCheck: the shell produced no canvas");
            return 1;
        }

        if (!WebGpuRhi.CreateBackend().TryGetValue(out IBackend? backend))
        {
            Console.Error.WriteLine(
                "WebLifetimeCheck: no WebGPU. A recent Chrome or Edge is needed.");
            return 1;
        }

        s_backend = backend;
        NativeWindow native = window.Native;
        if (!s_backend!.CreateSurface(native.Window, native.Display, SurfacePlatform.Web)
            .TryGetValue(out ISurface? surface))
        {
            Console.Error.WriteLine(
                "WebLifetimeCheck: the canvas surface could not be created");
            return 1;
        }

        s_surface = surface;
        ReadOnlySpan<IAdapter> adapters = s_backend.EnumerateAdapters();
        if (adapters.IsEmpty)
        {
            Console.Error.WriteLine("WebLifetimeCheck: no adapters - nothing to check");
            return 1;
        }

        if (!adapters[0].CreateDevice(new DeviceDesc()).TryGetValue(out IDevice? device))
        {
            Console.Error.WriteLine("WebLifetimeCheck: no device - nothing to check");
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
            Console.Error.WriteLine("WebLifetimeCheck: the swap chain could not be created");
            return 1;
        }

        s_swapChain = swapChain;
        if (!s_device.CreateCommandPool(QueueType.Graphics).TryGetValue(out ICommandPool? pool))
        {
            return 1;
        }

        s_pool = pool;

        if (!CreatePipeline())
        {
            Console.Error.WriteLine("WebLifetimeCheck: no pipeline, clearing only");
        }

        // The browser owns the cadence; see WebFrameLoop for why this cannot be a loop. THE
        // SHELL'S OWN LOOP, where the Beef called emscripten_set_main_loop_arg itself: the port
        // declares those imports inside Shell.Web and hands a plain delegate out.
        _ = WebFrameLoop.Run(Frame);
        return 0;
    }

    /// In the swap chain's format, which the browser picks (RGBA or BGRA).
    private static bool CreatePipeline()
    {
        ShaderModuleDesc moduleDesc = new ShaderModuleDesc
        {
            Code = System.Text.Encoding.UTF8.GetBytes(LifetimeWgsl),
            Label = "LifetimeCheckWGSL",
        };

        if (!s_device!.CreateShaderModule(moduleDesc).TryGetValue(out s_shader))
        {
            return false;
        }

        BindGroupLayoutEntry[] entries =
        [
            BindGroupLayoutEntry.UniformBuffer(0, ShaderStage.Fragment),
            BindGroupLayoutEntry.SampledTexture(0, ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(0, ShaderStage.Fragment),
        ];

        BindGroupLayoutDesc layoutDesc = new BindGroupLayoutDesc
        {
            Entries = entries,
            Label = "LifetimeCheckBGL",
        };

        if (!s_device.CreateBindGroupLayout(layoutDesc).TryGetValue(out s_layout))
        {
            return false;
        }

        PipelineLayoutDesc pipelineLayoutDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = new BindGroupLayoutHandle[] { s_layout },
            Label = "LifetimeCheckPL",
        };

        if (!s_device.CreatePipelineLayout(pipelineLayoutDesc).TryGetValue(out s_pipelineLayout))
        {
            return false;
        }

        ColorTargetState colorTarget = new ColorTargetState
        {
            Format = s_swapChain!.Format,
            WriteMask = ColorWriteMask.All,
        };

        FragmentState fragment = new FragmentState
        {
            Shader = new ProgrammableStage(s_shader, "fs", ShaderStage.Fragment),
            Targets = new ColorTargetState[] { colorTarget },
        };

        RenderPipelineDesc pipelineDesc = new RenderPipelineDesc
        {
            Layout = s_pipelineLayout,
            Fragment = fragment,
            Label = "LifetimeCheckPipeline",
        };

        pipelineDesc.Vertex.Shader = new ProgrammableStage(s_shader, "vs", ShaderStage.Vertex);
        pipelineDesc.Primitive.Topology = PrimitiveTopology.TriangleList;
        return s_device.CreateRenderPipeline(pipelineDesc).TryGetValue(out s_pipeline);
    }

    private static void Frame()
    {
        s_shell!.ProcessEvents();
        if (!s_shell.IsRunning)
        {
            Destroy(ref s_submitted);
            WebFrameLoop.Cancel();
            return;
        }

        if (s_swapChain!.AcquireNextImage().IsError)
        {
            return;
        }

        // Last frame's set was submitted and the browser may not have run it yet.
        Destroy(ref s_submitted);

        FrameSet set = default;
        bool made = s_pipeline.IsValid && Make(ref set);

        if (!s_pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
        {
            Destroy(ref set);
            return;
        }

        ColorAttachment colorAttachment = new ColorAttachment
        {
            View = s_swapChain.CurrentTextureView,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = new ClearColor(0.05f, 0.06f, 0.10f, 1.0f),
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);
        IRenderPassEncoder pass = encoder!.BeginRenderPass(passDesc);
        if (made)
        {
            pass.SetPipeline(s_pipeline);
            pass.SetBindGroup(0, set.Group);
            pass.SetViewport(0, 0, s_swapChain.Width, s_swapChain.Height);
            pass.SetScissor(0, 0, s_swapChain.Width, s_swapChain.Height);
            pass.Draw(3);
        }

        pass.End();
        encoder.TransitionTexture(s_swapChain.CurrentTexture, ResourceState.RenderTarget,
            ResourceState.Present);

        // Even frames: gone before the commands that use them are submitted.
        if ((s_frames & 1) == 0)
        {
            Destroy(ref set);
        }
        else
        {
            s_submitted = set;
        }

        ICommandBuffer? commands = encoder.Finish();
        if (commands != null)
        {
            IQueue queue = s_device!.GetQueue(QueueType.Graphics)!;
            queue.Submit([commands]);
            _ = s_swapChain.Present(queue);
        }

        s_pool.DestroyEncoder(ref encoder);

        s_frames++;
        if (made && ((s_frames % ReportEvery) == 0))
        {
            Console.WriteLine($"[lifetime-check] {s_frames} frames drawn with resources "
                + "destroyed before their commands ran");
        }
    }

    /// A checker whose colours turn with the frame, its view and a sampler, a tint, and the group
    /// that binds them.
    private static unsafe bool Make(ref FrameSet set)
    {
        TextureDesc textureDesc = new TextureDesc
        {
            Width = ImageSize,
            Height = ImageSize,
            Format = TextureFormat.RGBA8Unorm,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "lifetime.image",
        };

        if (!s_device!.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture))
        {
            return false;
        }

        set.Texture = texture;

        byte[] pixels = new byte[ImageSize * ImageSize * 4];
        byte turn = (byte)(s_frames * 3);
        for (uint y = 0; y < ImageSize; y++)
        {
            for (uint x = 0; x < ImageSize; x++)
            {
                bool light = ((x + y) & 1) == 0;
                int p = (int)(((y * ImageSize) + x) * 4);
                pixels[p] = light ? turn : (byte)40;
                pixels[p + 1] = light ? (byte)200 : (byte)40;
                pixels[p + 2] = light ? (byte)(255 - turn) : (byte)60;
                pixels[p + 3] = 255;
            }
        }

        IQueue? queue = s_device.GetQueue(QueueType.Graphics);
        if ((queue == null)
            || !queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
        {
            Destroy(ref set);
            return false;
        }

        TextureDataLayout layout = new TextureDataLayout
        {
            BytesPerRow = ImageSize * 4,
            RowsPerImage = ImageSize,
        };

        batch!.WriteTexture(set.Texture, pixels, layout,
            new Extent3D(ImageSize, ImageSize, 1));
        _ = batch.Submit();
        queue.DestroyTransferBatch(ref batch);

        SamplerDesc samplerDesc = new SamplerDesc
        {
            MinFilter = FilterMode.Nearest,
            MagFilter = FilterMode.Nearest,
        };

        BufferDesc tintDesc = new BufferDesc
        {
            Size = 16,
            Usage = BufferUsage.Uniform,
            Memory = MemoryLocation.CpuToGpu,
            Label = "lifetime.tint",
        };

        if (!s_device.CreateTextureView(set.Texture, new TextureViewDesc())
            .TryGetValue(out TextureViewHandle view))
        {
            Destroy(ref set);
            return false;
        }

        set.View = view;
        if (!s_device.CreateSampler(samplerDesc).TryGetValue(out SamplerHandle sampler))
        {
            Destroy(ref set);
            return false;
        }

        set.Sampler = sampler;
        if (!s_device.CreateBuffer(tintDesc).TryGetValue(out BufferHandle tint))
        {
            Destroy(ref set);
            return false;
        }

        set.Tint = tint;
        float* mapped = (float*)s_device.Map(set.Tint);
        if (mapped != null)
        {
            for (int i = 0; i < 4; i++)
            {
                mapped[i] = 1.0f;
            }

            s_device.FlushRange(set.Tint, 0, 16);
            s_device.Unmap(set.Tint);
        }

        BindGroupEntry[] groupEntries =
        [
            BindGroupEntry.BufferEntry(set.Tint, 0, 16),
            BindGroupEntry.TextureEntry(set.View),
            BindGroupEntry.SamplerEntry(set.Sampler),
        ];

        BindGroupDesc groupDesc = new BindGroupDesc
        {
            Layout = s_layout,
            Entries = groupEntries,
            Label = "lifetime.group",
        };

        if (!s_device.CreateBindGroup(groupDesc).TryGetValue(out BindGroupHandle group))
        {
            Destroy(ref set);
            return false;
        }

        set.Group = group;
        return true;
    }

    private static void Destroy(ref FrameSet set)
    {
        if (set.Group.IsValid)
        {
            s_device!.DestroyBindGroup(ref set.Group);
        }

        s_device!.DestroyBuffer(ref set.Tint);
        s_device.DestroySampler(ref set.Sampler);
        s_device.DestroyTextureView(ref set.View);
        s_device.DestroyTexture(ref set.Texture);
        set = default;
    }

    /// What one frame makes and destroys.
    private struct FrameSet
    {
        public TextureHandle Texture;
        public TextureViewHandle View;
        public SamplerHandle Sampler;
        public BufferHandle Tint;
        public BindGroupHandle Group;
    }
}
