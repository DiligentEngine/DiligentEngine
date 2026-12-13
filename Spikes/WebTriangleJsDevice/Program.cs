using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Wgpu;

namespace Diligent.Spikes.WebTriangleJsDevice;

/// A triangle in a browser with NO SUSPEND MECHANISM, which is the whole point.
///
/// JavaScript awaits navigator.gpu's adapter and device and leaves the device in
/// Module.preinitializedWebGPUDevice; this asks emdawnwebgpu for it through
/// `emscripten_webgpu_get_device()`, which imports that JS object into the C handle space. No
/// future is waited on, so nothing calls emscripten_sleep, so the module needs neither asyncify
/// nor JSPI, neither of which can serve Mono on this toolchain.
///
/// A FRAME LOOP, driven from JavaScript. The engine's WebFrameLoop hands the browser a function
/// POINTER through emscripten_set_main_loop, and the interpreter has no trampoline for that
/// signature, which is what forces AOT on every web host in the tree. This drives the loop the
/// other way instead: Init and Frame are [JSExport]s, main.js calls Frame from
/// requestAnimationFrame, and the marshalling is generated rather than a raw pointer, so the
/// interpreter is enough.
///
/// Main is never run. The page calls Init through the exports, so nothing takes .NET's exit path
/// and runtimeKeepaliveCounter is never zeroed under an outstanding pop, which is the assert the
/// one-shot version tripped.
[SupportedOSPlatform("browser")]
internal static unsafe partial class Program
{
    private static WGPUDevice* s_device;
    private static WGPUSurface* s_surface;
    private static WGPURenderPipeline* s_pipeline;
    private static uint s_frames;
    /// Position and colour come from arrays indexed by vertex id, so there is no vertex buffer
    /// and no bind group: the fewest moving parts that still prove a pipeline draws.
    private const string TriangleWgsl = """
        struct VSOut {
            @builtin(position) position : vec4f,
            @location(0) color : vec3f,
        };
        @vertex fn vs(@builtin(vertex_index) index : u32) -> VSOut {
            var positions = array<vec2f, 3>(
                vec2f( 0.0,  0.5), vec2f( 0.5, -0.5), vec2f(-0.5, -0.5));
            var colors = array<vec3f, 3>(
                vec3f(1.0, 0.0, 0.0), vec3f(0.0, 1.0, 0.0), vec3f(0.0, 0.0, 1.0));
            var out : VSOut;
            out.position = vec4f(positions[index], 0.0, 1.0);
            out.color = colors[index];
            return out;
        }
        @fragment fn fs(in : VSOut) -> @location(0) vec4f {
            return vec4f(in.color, 1.0);
        }
        """;

    /// The device JavaScript already created. Declared by emdawnwebgpu's library_webgpu.js, which
    /// resolves it to importJsDevice(Module['preinitializedWebGPUDevice']).
    [LibraryImport("*", EntryPoint = "emscripten_webgpu_get_device")]
    private static partial WGPUDevice* GetPreinitializedDevice();

    /// NEVER CALLED: the page creates the runtime and goes straight to Init through the exports,
    /// so no managed Main runs and no exit path does either. An Exe still needs one to link.
    public static void Main()
    {
    }

    /// Everything that happens once: the device JavaScript made, a surface on the canvas, and the
    /// pipeline. Answers 0 so the page can report it the way a Main's exit code reads.
    [JSExport]
    public static int Init()
    {
        Console.WriteLine("spike: asking emdawnwebgpu for the device JavaScript made");
        WGPUDevice* device = GetPreinitializedDevice();
        if (device == null)
        {
            Console.Error.WriteLine("spike: no preinitialized device. Did main.js set it?");
            return 1;
        }

        Console.WriteLine("spike: device in hand, no future was waited on");

        // An instance is still needed to make a surface, but NOT to make the device, which is the
        // whole difference: wgpuCreateInstance does not wait on anything.
        WGPUInstance* instance = WgpuNative.wgpuCreateInstance(null);
        if (instance == null)
        {
            Console.Error.WriteLine("spike: wgpuCreateInstance returned null");
            return 1;
        }

        WGPUSurface* surface = CreateCanvasSurface(instance, "#canvas");
        if (surface == null)
        {
            Console.Error.WriteLine("spike: no surface for #canvas");
            return 1;
        }

        // BGRA8Unorm is what a browser canvas reports; taking it as read keeps the spike from
        // needing surface capabilities, which is another call with another struct to get wrong.
        const WGPUTextureFormat Format = WGPUTextureFormat.WGPUTextureFormat_BGRA8Unorm;
        // FIXED, and index.html sets the canvas backing store to match. Reading the live size
        // would mean a C shim with EM_JS for two numbers; a spike does not need to resize.
        const uint Width = 800;
        const uint Height = 600;
        Console.WriteLine($"spike: configuring the surface at {Width}x{Height}");

        WGPUSurfaceConfiguration config = default;
        config.device = device;
        config.format = Format;
        config.usage = WGPUTextureUsage.WGPUTextureUsage_RenderAttachment;
        config.width = Width;
        config.height = Height;
        config.presentMode = WGPUPresentMode.WGPUPresentMode_Fifo;
        config.alphaMode = WGPUCompositeAlphaMode.WGPUCompositeAlphaMode_Auto;
        WgpuNative.wgpuSurfaceConfigure(surface, &config);

        WGPURenderPipeline* pipeline = CreatePipeline(device, Format);
        if (pipeline == null)
        {
            Console.Error.WriteLine("spike: the pipeline could not be created");
            return 1;
        }

        s_device = device;
        s_surface = surface;
        s_pipeline = pipeline;

        Console.WriteLine("spike: initialised. The page drives Frame from requestAnimationFrame.");
        return 0;
    }

    /// ONE FRAME, called by the page per animation frame. This is the path the one-shot version
    /// never exercised: acquire, draw, submit and release, over and over, with the texture's
    /// lifetime crossing frames.
    [JSExport]
    public static void Frame()
    {
        if ((s_device == null) || (s_surface == null) || (s_pipeline == null))
        {
            return;
        }

        if (!DrawOneFrame(s_device, s_surface, s_pipeline))
        {
            // Said once: a failing acquire every frame would bury the page in identical lines.
            Console.Error.WriteLine("spike: a frame failed, stopping the report");
            s_device = null;
            return;
        }

        ++s_frames;
        if ((s_frames % 120) == 0)
        {
            Console.WriteLine($"spike: {s_frames} frames");
        }
    }

    /// The canvas selector IS the surface source, chained onto the descriptor. The SType is
    /// emdawnwebgpu's own (0x00040000, EmscriptenSurfaceSourceCanvasHTMLSelector), which is why
    /// the chain is built by hand rather than taken from the binding's enum.
    private static WGPUSurface* CreateCanvasSurface(WGPUInstance* instance, string selector)
    {
        byte[] utf8 = System.Text.Encoding.UTF8.GetBytes(selector + "\0");
        fixed (byte* selectorBytes = utf8)
        {
            CanvasSurfaceSource canvas = default;
            canvas.Chain.sType = (WGPUSType)0x00040000;
            canvas.Selector.data = selectorBytes;
            canvas.Selector.length = (nuint)(utf8.Length - 1);

            WGPUSurfaceDescriptor desc = default;
            desc.nextInChain = &canvas.Chain;
            return WgpuNative.wgpuInstanceCreateSurface(instance, &desc);
        }
    }

    /// The engine has this as WebGpuCanvasSurfaceSource; repeated here so the spike pulls in the
    /// binding alone and nothing of the RHI.
    private struct CanvasSurfaceSource
    {
        public WGPUChainedStruct Chain;
        public WGPUStringView Selector;
    }

    private static WGPURenderPipeline* CreatePipeline(WGPUDevice* device, WGPUTextureFormat format)
    {
        byte[] wgsl = System.Text.Encoding.UTF8.GetBytes(TriangleWgsl + "\0");
        byte[] vs = System.Text.Encoding.UTF8.GetBytes("vs\0");
        byte[] fs = System.Text.Encoding.UTF8.GetBytes("fs\0");

        fixed (byte* wgslBytes = wgsl)
        fixed (byte* vsBytes = vs)
        fixed (byte* fsBytes = fs)
        {
            WGPUShaderSourceWGSL source = default;
            source.chain.sType = WGPUSType.WGPUSType_ShaderSourceWGSL;
            source.code.data = wgslBytes;
            source.code.length = (nuint)(wgsl.Length - 1);

            WGPUShaderModuleDescriptor moduleDesc = default;
            moduleDesc.nextInChain = &source.chain;
            WGPUShaderModule* module = WgpuNative.wgpuDeviceCreateShaderModule(device, &moduleDesc);
            if (module == null)
            {
                return null;
            }

            WGPUColorTargetState target = default;
            target.format = format;
            target.writeMask = WGPUColorWriteMask.WGPUColorWriteMask_All;

            WGPUFragmentState fragment = default;
            fragment.module = module;
            fragment.entryPoint.data = fsBytes;
            fragment.entryPoint.length = (nuint)(fs.Length - 1);
            fragment.targetCount = 1;
            fragment.targets = &target;

            WGPURenderPipelineDescriptor desc = default;
            desc.vertex.module = module;
            desc.vertex.entryPoint.data = vsBytes;
            desc.vertex.entryPoint.length = (nuint)(vs.Length - 1);
            desc.primitive.topology = WGPUPrimitiveTopology.WGPUPrimitiveTopology_TriangleList;
            desc.primitive.frontFace = WGPUFrontFace.WGPUFrontFace_CCW;
            desc.primitive.cullMode = WGPUCullMode.WGPUCullMode_None;
            desc.multisample.count = 1;
            desc.multisample.mask = 0xFFFFFFFF;
            desc.fragment = &fragment;

            // NO EXPLICIT LAYOUT: null means auto, and the shader binds nothing, so there is no
            // bind group layout to agree about.
            return WgpuNative.wgpuDeviceCreateRenderPipeline(device, &desc);
        }
    }

    /// Acquire, clear, draw, submit, present. Every call here is synchronous by nature: none of
    /// them is a future, which is why this works without suspension.
    private static bool DrawOneFrame(WGPUDevice* device, WGPUSurface* surface,
        WGPURenderPipeline* pipeline)
    {
        WGPUSurfaceTexture surfaceTexture = default;
        WgpuNative.wgpuSurfaceGetCurrentTexture(surface, &surfaceTexture);
        if (surfaceTexture.texture == null)
        {
            Console.Error.WriteLine($"spike: no surface texture, status {surfaceTexture.status}");
            return false;
        }

        WGPUTextureView* view = WgpuNative.wgpuTextureCreateView(surfaceTexture.texture, null);
        WGPUCommandEncoder* encoder = WgpuNative.wgpuDeviceCreateCommandEncoder(device, null);

        WGPURenderPassColorAttachment attachment = default;
        attachment.view = view;
        attachment.loadOp = WGPULoadOp.WGPULoadOp_Clear;
        attachment.storeOp = WGPUStoreOp.WGPUStoreOp_Store;
        attachment.depthSlice = WgpuConstants.WGPU_DEPTH_SLICE_UNDEFINED;

        // The clear MOVES, so a running loop and a single frame look different on the page: a
        // static triangle on a static background would prove only that one frame drew.
        double phase = s_frames * 0.01;
        attachment.clearValue = new WGPUColor
        {
            r = 0.05 + (0.04 * Math.Sin(phase)),
            g = 0.06 + (0.04 * Math.Sin(phase + 2.1)),
            b = 0.12 + (0.06 * Math.Sin(phase + 4.2)),
            a = 1.0,
        };

        WGPURenderPassDescriptor passDesc = default;
        passDesc.colorAttachmentCount = 1;
        passDesc.colorAttachments = &attachment;

        WGPURenderPassEncoder* pass = WgpuNative.wgpuCommandEncoderBeginRenderPass(encoder, &passDesc);
        WgpuNative.wgpuRenderPassEncoderSetPipeline(pass, pipeline);
        WgpuNative.wgpuRenderPassEncoderDraw(pass, 3, 1, 0, 0);
        WgpuNative.wgpuRenderPassEncoderEnd(pass);

        WGPUCommandBuffer* commands = WgpuNative.wgpuCommandEncoderFinish(encoder, null);
        WGPUQueue* queue = WgpuNative.wgpuDeviceGetQueue(device);
        WgpuNative.wgpuQueueSubmit(queue, 1, &commands);

        // NO PRESENT CALL. emdawnwebgpu's wgpuSurfacePresent does not no-op on the web, it
        // ABORTS: "wgpuSurfacePresent is unsupported (use requestAnimationFrame via html5.h
        // instead)". The browser composites the canvas itself once the task yields. The engine's
        // WebGpuSwapChain already branches on OperatingSystem.IsBrowser() for exactly this, and
        // this spike called it anyway until the page aborted in _wgpuSurfacePresent.

        // RELEASED ON THE FRAME BOUNDARY, which is the thing being tested. The engine's swapchain
        // says this is exactly what cannot be done to the SURFACE TEXTURE on web: wgpuQueueSubmit
        // validates and executes asynchronously, the browser draining the queue after this
        // animation frame callback returns, so dropping the last reference here can destroy the
        // texture under a submit that has not run yet, and Dawn answers "Destroyed texture used
        // in a submit" and drops the whole command buffer. The engine hands the borrow to the
        // queue instead and releases it from a work done callback.
        //
        // The other four are ordinary wgpu lifetimes and safe to drop once recorded and
        // submitted: the pass and encoder are consumed by Finish, the command buffer by Submit,
        // the queue reference is ours from GetQueue.
        WgpuNative.wgpuRenderPassEncoderRelease(pass);
        WgpuNative.wgpuCommandBufferRelease(commands);
        WgpuNative.wgpuCommandEncoderRelease(encoder);
        WgpuNative.wgpuQueueRelease(queue);
        WgpuNative.wgpuTextureViewRelease(view);
        WgpuNative.wgpuTextureRelease(surfaceTexture.texture);
        return true;
    }
}
