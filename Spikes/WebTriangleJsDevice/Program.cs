using System;
using System.Runtime.InteropServices;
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
/// ONE FRAME, drawn from Main, and then Main returns. A frame loop would need a callback from the
/// browser, which is a function pointer, which is what forces AOT in the engine's web shell; this
/// spike is answering a different question and stays out of that.
internal static unsafe partial class Program
{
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

    public static int Main()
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

        if (!DrawOneFrame(device, surface, pipeline))
        {
            return 1;
        }

        Console.WriteLine("spike: a frame was submitted. If a triangle is on the canvas, the "
            + "JS device path works and the engine's web tier can follow it.");
        return 0;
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

        // A dark blue clear, so a blank canvas and a failed draw look different.
        attachment.clearValue = new WGPUColor { r = 0.05, g = 0.06, b = 0.12, a = 1.0 };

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
        return true;
    }
}
