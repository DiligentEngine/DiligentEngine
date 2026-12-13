using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Diligent.RHI.DX12;
using Diligent.RHI.Null;
using Diligent.RHI.Validation;
using Diligent.RHI.Vulkan;
using Diligent.RHI.WebGPU;
using Diligent.Shaders;
using Diligent.Shell;
using Diligent.Shell.SDL3;

namespace Diligent.Samples.RHI.Smoketest;

/// Creates one of everything the RHI offers, prints what came back, and destroys it.
///
/// Not a rendering sample: nothing is drawn beyond a bare transition to Present, and the point is
/// that every create and destroy pair on every backend survives being called for real. It is what
/// gets run first on a new machine, or after a backend change, to say whether the backend is alive
/// at all before a sample is blamed for anything.
///
/// DX12 IS LINKED EVERYWHERE and refused at run time off Windows, where the Beef compiled the
/// backend out: the port's DX12 project builds on every platform and its entry point answers
/// Unsupported, as the ported RHI suites have it.
public static class Program
{
    /// A no-op SPIR-V fragment shader: a module has to be created from SOMETHING, and this is the
    /// smallest blob a driver will accept.
    private static readonly uint[] SpvNoop =
    [
        0x07230203, 0x00010000, 0x00080001, 0x00000005, 0x00000000, 0x00020011, 0x00000001,
        0x0003000E, 0x00000000, 0x00000001, 0x0005000F, 0x00000004, 0x00000001, 0x6E69616D,
        0x00000000, 0x00030010, 0x00000001, 0x00000007, 0x00020013, 0x00000002, 0x00030021,
        0x00000003, 0x00000002, 0x00050036, 0x00000002, 0x00000001, 0x00000000, 0x00000003,
        0x000200F8, 0x00000004, 0x000100FD, 0x00010038,
    ];

    public static int Main(string[] args)
    {
        WindowSettings settings = new WindowSettings
        {
            Title = "RHI Smoketest",
            Width = 1280,
            Height = 720,
        };

        using SDL3Shell shell = new SDL3Shell(settings);
        IWindow? window = shell.MainWindow;
        if (window == null)
        {
            Console.Error.WriteLine("shell/window init failed");
            return 1;
        }

        NativeWindow native = window.Native;
        if (native.Window == 0)
        {
            Console.Error.WriteLine("no native handle on shell window");
            return 1;
        }

        if (!RunVulkan(native))
        {
            return 1;
        }

        Console.WriteLine("\n=== WebGPU Backend ===");
        RunWebGpu();

        Console.WriteLine("\n=== DX12 Backend ===");
        RunDx12();

        Console.WriteLine("\n=== Null Backend ===");
        RunNull();
        return 0;
    }

    private static bool RunVulkan(NativeWindow native)
    {
        if (!VulkanRhi.CreateBackend(true).TryGetValue(out IBackend? rawBackend))
        {
            Console.Error.WriteLine("createBackend failed");
            return false;
        }

        // The wrapper BORROWS the real backend, so both are kept: one to use, one to destroy.
        IBackend backend = ValidationRhi.Wrap(rawBackend)!;
        try
        {
            ReadOnlySpan<IAdapter> adapters = backend.EnumerateAdapters();
            if (adapters.IsEmpty)
            {
                return false;
            }

            IAdapter chosen = adapters[0];
            AdapterInfo adapterInfo = new AdapterInfo();
            chosen.GetInfo(adapterInfo);
            Console.WriteLine(
                $"adapter: {adapterInfo.Name} ({AdapterTypeName(adapterInfo.Type)})");

            DeviceDesc deviceDesc = new DeviceDesc
            {
                GraphicsQueueCount = 1,
                ComputeQueueCount = 1,
                TransferQueueCount = 1,
            };

            deviceDesc.RequiredFeatures.MeshShaders = adapterInfo.SupportedFeatures.MeshShaders;
            if (!chosen.CreateDevice(deviceDesc).TryGetValue(out IDevice? device))
            {
                Console.Error.WriteLine("createDevice failed");
                return false;
            }

            if (!backend.CreateSurface(native.Window, native.Display, SurfacePlatformOf(native))
                .TryGetValue(out ISurface? surface))
            {
                Console.Error.WriteLine("createSurface failed");
                device!.Destroy();
                return false;
            }

            Console.WriteLine("surface created");

            SwapChainDesc swapDesc = new SwapChainDesc
            {
                Width = 1280,
                Height = 720,
                Format = TextureFormat.BGRA8UnormSrgb,
                PresentMode = PresentMode.Fifo,
                BufferCount = 2,
                Label = "main",
            };

            if (!device!.CreateSwapChain(surface!, swapDesc)
                .TryGetValue(out ISwapChain? swapChain))
            {
                Console.Error.WriteLine("createSwapChain failed");
                device.DestroySurface(ref surface);
                device.Destroy();
                return false;
            }

            Console.WriteLine($"swap chain: {swapChain!.Width}x{swapChain.Height}, "
                + $"bufferCount={swapChain.BufferCount}");

            CheckBuffer(device);
            CheckSampler(device);
            CheckShaderModule(device);
            CheckLayoutsAndCache(device);

            ICommandPool? pool = CheckCommandPool(device);
            IFence? fence = CheckFence(device);
            QuerySetHandle querySet = CheckQuerySet(device);

            RunFrames(device, swapChain, pool, fence);
            ReportFeatures(device);
            CheckShaderCompiler();

            if (querySet.IsValid)
            {
                device.DestroyQuerySet(ref querySet);
            }

            if (fence != null)
            {
                device.DestroyFence(ref fence);
            }

            if (pool != null)
            {
                device.DestroyCommandPool(ref pool);
            }

            device.WaitIdle();
            device.DestroySwapChain(ref swapChain);
            device.DestroySurface(ref surface);
            device.Destroy();
            return true;
        }
        finally
        {
            rawBackend!.Destroy();
        }
    }

    /// A mapped uniform buffer: the create, the map, and a write through the pointer.
    private static unsafe void CheckBuffer(IDevice device)
    {
        BufferDesc desc = new BufferDesc
        {
            Size = 1024,
            Usage = BufferUsage.Uniform | BufferUsage.CopyDst,
            Memory = MemoryLocation.CpuToGpu,
            Label = "smoketest_uniform",
        };

        if (!device.CreateBuffer(desc).TryGetValue(out BufferHandle buffer))
        {
            Console.Error.WriteLine("createBuffer failed");
            return;
        }

        void* mapped = device.Map(buffer);
        Console.WriteLine($"uniform buffer: size={device.Describe(buffer)?.Size} "
            + $"mapped=0x{(nint)mapped:X}");
        if (mapped != null)
        {
            new Span<byte>(mapped, 16).Fill(0xAB);
        }

        device.Unmap(buffer);
        device.DestroyBuffer(ref buffer);
    }

    private static void CheckSampler(IDevice device)
    {
        SamplerDesc desc = new SamplerDesc
        {
            MaxAnisotropy = 16,
            Label = "smoketest_sampler",
        };

        if (!device.CreateSampler(desc).TryGetValue(out SamplerHandle sampler))
        {
            Console.Error.WriteLine("createSampler failed");
            return;
        }

        Console.WriteLine($"sampler created (aniso={device.Describe(sampler)?.MaxAnisotropy})");
        device.DestroySampler(ref sampler);
    }

    private static void CheckShaderModule(IDevice device)
    {
        ShaderModuleDesc desc = new ShaderModuleDesc
        {
            Code = MemoryMarshal.AsBytes<uint>(SpvNoop).ToArray(),
            Label = "smoketest_noop_fs",
        };

        if (!device.CreateShaderModule(desc).TryGetValue(out ShaderModuleHandle module))
        {
            Console.Error.WriteLine("createShaderModule failed");
            return;
        }

        Console.WriteLine($"shader module created ({desc.Code.Length} bytes)");
        device.DestroyShaderModule(ref module);
    }

    /// The bind group layout, the pipeline layout over it, and a cold pipeline cache.
    ///
    /// Together rather than separately because the pipeline layout NAMES the bind group layout,
    /// so the three have to be destroyed in the reverse order they were made.
    private static void CheckLayoutsAndCache(IDevice device)
    {
        BindGroupLayoutEntry[] entries =
        [
            BindGroupLayoutEntry.UniformBuffer(0, Diligent.RHI.ShaderStage.Vertex),
            BindGroupLayoutEntry.SampledTexture(1, Diligent.RHI.ShaderStage.Fragment),
        ];

        BindGroupLayoutDesc bglDesc = new BindGroupLayoutDesc
        {
            Entries = entries,
            Label = "smoketest_bgl",
        };

        if (!device.CreateBindGroupLayout(bglDesc)
            .TryGetValue(out BindGroupLayoutHandle bindGroupLayout))
        {
            Console.Error.WriteLine("createBindGroupLayout failed");
            return;
        }

        Console.WriteLine(
            $"bind group layout: {device.LayoutEntries(bindGroupLayout).Length} entries");

        PipelineLayoutDesc plDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = new BindGroupLayoutHandle[] { bindGroupLayout },
            Label = "smoketest_pl",
        };

        PipelineLayoutHandle pipelineLayout = PipelineLayoutHandle.Invalid;
        if (device.CreatePipelineLayout(plDesc).TryGetValue(out PipelineLayoutHandle created))
        {
            pipelineLayout = created;
            Console.WriteLine("pipeline layout created");
        }
        else
        {
            Console.Error.WriteLine("createPipelineLayout failed");
        }

        PipelineCacheDesc pcDesc = new PipelineCacheDesc
        {
            Label = "smoketest_pc",
        };

        PipelineCacheHandle pipelineCache = PipelineCacheHandle.Invalid;
        if (device.CreatePipelineCache(pcDesc).TryGetValue(out PipelineCacheHandle cache))
        {
            pipelineCache = cache;
            Console.WriteLine(
                $"pipeline cache created (size={device.PipelineCacheDataSize(cache)})");
        }
        else
        {
            Console.Error.WriteLine("createPipelineCache failed");
        }

        if (pipelineCache.IsValid)
        {
            device.DestroyPipelineCache(ref pipelineCache);
        }

        if (pipelineLayout.IsValid)
        {
            device.DestroyPipelineLayout(ref pipelineLayout);
        }

        device.DestroyBindGroupLayout(ref bindGroupLayout);
    }

    private static ICommandPool? CheckCommandPool(IDevice device)
    {
        if (!device.CreateCommandPool(QueueType.Graphics).TryGetValue(out ICommandPool? pool))
        {
            Console.Error.WriteLine("createCommandPool failed");
            return null;
        }

        Console.WriteLine("command pool created");
        return pool;
    }

    private static IFence? CheckFence(IDevice device)
    {
        if (!device.CreateFence(0).TryGetValue(out IFence? fence))
        {
            Console.Error.WriteLine("createFence failed");
            return null;
        }

        Console.WriteLine($"fence created (initial={fence!.CompletedValue()})");
        return fence;
    }

    private static QuerySetHandle CheckQuerySet(IDevice device)
    {
        QuerySetDesc desc = new QuerySetDesc
        {
            Type = QueryType.Timestamp,
            Count = 16,
            Label = "smoketest_qs",
        };

        if (!device.CreateQuerySet(desc).TryGetValue(out QuerySetHandle querySet))
        {
            Console.Error.WriteLine("createQuerySet failed");
            return QuerySetHandle.Invalid;
        }

        Console.WriteLine($"query set created (type={(uint?)device.Describe(querySet)?.Type} "
            + $"count={device.Describe(querySet)?.Count})");
        return querySet;
    }

    /// Three frames of the smallest possible submission: acquire, transition to Present, submit,
    /// present, wait.
    ///
    /// Nothing is drawn. What is being checked is that the acquire, submit, present and fence wait
    /// cycle turns over more than once, which is where a swap chain that hands back the same image
    /// twice or a fence that never signals shows up.
    private static void RunFrames(IDevice device, ISwapChain swapChain, ICommandPool? pool,
        IFence? fence)
    {
        IQueue graphics = device.GetQueue(QueueType.Graphics)!;
        ulong fenceValue = 0;

        for (int frame = 0; frame < 3; frame++)
        {
            if (swapChain.AcquireNextImage().IsError)
            {
                Console.Error.WriteLine($"acquireNextImage failed on frame {frame}");
                break;
            }

            if ((pool != null) && pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
            {
                encoder!.TransitionTexture(swapChain.CurrentTexture, ResourceState.Undefined,
                    ResourceState.Present);
                ICommandBuffer? commandBuffer = encoder.Finish();
                ICommandBuffer[] buffers = [commandBuffer!];
                fenceValue++;
                graphics.SubmitFrame(buffers, swapChain, fence!, fenceValue);
                pool.DestroyEncoder(ref encoder);
            }

            _ = swapChain.Present(graphics);
            if (fence != null)
            {
                _ = fence.Wait(fenceValue, ulong.MaxValue);
            }

            pool?.Reset();
            Console.WriteLine($"frame {frame} acquired image_index={swapChain.CurrentImageIndex} "
                + $"fence={fenceValue}");
        }
    }

    private static void ReportFeatures(IDevice device)
    {
        DeviceFeatures features = device.Features;
        Console.WriteLine(features.MeshShaders
            ? "mesh shaders: supported"
            : "mesh shaders: not available");

        Console.WriteLine(features.RayTracing
            ? $"ray tracing: supported (handle_size={device.ShaderGroupHandleSize})"
            : "ray tracing: not available");
    }

    /// HLSL through the compiler, checked by the SPIR-V magic word rather than by running it: the
    /// point is that DXC is reachable and produces something of the right shape.
    private static void CheckShaderCompiler()
    {
        using ShaderCompiler compiler = new ShaderCompiler();
        if (compiler.Initialize().IsError)
        {
            Console.Error.WriteLine("shaders: createCompiler failed");
            return;
        }

        const string Hlsl = """
            float4 main(float2 uv : TEXCOORD0) : SV_Target {
                return float4(uv, 0.0, 1.0);
            }
            """;

        CompileOptions options = new CompileOptions
        {
            ShaderModel = "6_0",
            OptimizationLevel = 3,
        };

        CompileResult result = compiler.Compile(System.Text.Encoding.UTF8.GetBytes(Hlsl),
            Diligent.Shaders.ShaderStage.Fragment, "main", ShaderTarget.SPIRV, options);
        if (!result.Success)
        {
            Console.Error.WriteLine($"shaders: compile failed: {result.Messages}");
            return;
        }

        uint magic = (result.Bytecode != null) && (result.Bytecode.Length >= 4)
            ? MemoryMarshal.Read<uint>(result.Bytecode)
            : 0;
        Console.WriteLine($"HLSL->SPIR-V: {result.Bytecode?.Length} bytes, magic=0x{magic:X8} "
            + ((magic == 0x07230203) ? "(SPIR-V OK)" : "(unexpected)"));
    }

    /// DX12, which is Windows only. Elsewhere its create answers Unsupported and this says so and
    /// moves on, the way the other backends report themselves unavailable, so the smoketest reads
    /// the same on every platform.
    [System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763.0")]
    private static void RunDx12Windows()
    {
        if (!DxRhi.CreateBackend(true).TryGetValue(out IBackend? backend))
        {
            Console.WriteLine("DX12 backend: FAILED to create");
            return;
        }

        try
        {
            ReadOnlySpan<IAdapter> adapters = backend!.EnumerateAdapters();
            Console.WriteLine($"DX12 adapters: {adapters.Length}");
            for (int i = 0; i < adapters.Length; i++)
            {
                AdapterInfo info = new AdapterInfo();
                adapters[i].GetInfo(info);
                Console.WriteLine($"  [{i}] {info.Name} ({info.Type})");
            }

            if (adapters.IsEmpty)
            {
                return;
            }

            if (!adapters[0].CreateDevice(new DeviceDesc()).TryGetValue(out IDevice? device))
            {
                Console.Error.WriteLine("DX12 device: FAILED to create");
                return;
            }

            Console.WriteLine($"DX12 device created (type={device!.Type})");
            device.Destroy();
        }
        finally
        {
            backend!.Destroy();
        }
    }

    /// DX12 asks for Windows 10 1809 or later, which the analyzer makes the caller state: the
    /// backend's own entry point answers Unsupported below that, and this says so rather than
    /// calling it.
    private static void RunDx12()
    {
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
        {
            RunDx12Windows();
            return;
        }

        Console.WriteLine("DX12 backend: Windows 10 1809 or later only - skipped");
    }

    /// One of everything on WebGPU, which is the second real backend.
    ///
    /// No surface and no swap chain here: the window is already bound to the Vulkan surface the
    /// pass above made, and wgpu cannot take a second surface over the same one. The samples cover
    /// presenting; this covers that every object a device hands out can be made and unmade for
    /// real.
    private static unsafe void RunWebGpu()
    {
        if (!WebGpuRhi.CreateBackend().TryGetValue(out IBackend? backend))
        {
            Console.WriteLine("WebGPU backend: unavailable - skipped");
            return;
        }

        try
        {
            Console.WriteLine($"wgpu-native {WebGpuBackendInfo.NativeVersionString()}");

            // Which shader path this build actually takes. SPIR-V ingestion is a wgpu-native
            // instance feature that a browser never has, and the samples feed SPIR-V
            // unconditionally, so a "no" here means every one of them would fail to make a
            // module. Worth stating rather than inferring from whether they rendered.
            Console.WriteLine("SPIR-V ingestion: "
                + (WebGpuApi.SpirvIngestion ? "yes" : "no (WGSL only)"));

            ReadOnlySpan<IAdapter> adapters = backend!.EnumerateAdapters();
            Console.WriteLine($"WebGPU adapters: {adapters.Length}");
            for (int i = 0; i < adapters.Length; i++)
            {
                AdapterInfo info = new AdapterInfo();
                adapters[i].GetInfo(info);
                Console.WriteLine($"  [{i}] {info.Name} ({info.Type})");
            }

            if (adapters.IsEmpty)
            {
                return;
            }

            if (!adapters[0].CreateDevice(new DeviceDesc()).TryGetValue(out IDevice? device))
            {
                Console.Error.WriteLine("WebGPU device: FAILED to create");
                return;
            }

            Console.WriteLine($"WebGPU device created (type={device!.Type})");

            // The buffer is the Map EMULATION: a CPU shadow that flushes through WriteBuffer.
            BufferDesc bufferDesc = new BufferDesc
            {
                Size = 256,
                Usage = BufferUsage.Uniform,
                Memory = MemoryLocation.CpuToGpu,
            };

            if (device.CreateBuffer(bufferDesc).TryGetValue(out BufferHandle buffer))
            {
                void* mapped = device.Map(buffer);
                Console.WriteLine($"WebGPU buffer mapped: {((mapped != null) ? "OK" : "FAIL")}");
                if (mapped != null)
                {
                    new Span<byte>(mapped, 256).Fill(0x5A);
                    device.Unmap(buffer);
                }

                device.DestroyBuffer(ref buffer);
            }

            TextureHandle texture = device
                .CreateTexture(TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 64, 64))
                .ValueOr(default);
            TextureViewHandle view = TextureViewHandle.Invalid;
            if (texture.IsValid)
            {
                TextureViewDesc viewDesc = new TextureViewDesc
                {
                    Format = TextureFormat.RGBA8Unorm,
                };

                view = device.CreateTextureView(texture, viewDesc).ValueOr(default);
            }

            SamplerHandle sampler = device.CreateSampler(new SamplerDesc()).ValueOr(default);
            Console.WriteLine("WebGPU texture/view/sampler: "
                + $"{Ok(texture.IsValid)}/{Ok(view.IsValid)}/{Ok(sampler.IsValid)}");

            // WGSL rather than the SPIR-V blob above: which path a module takes is decided by
            // LOOKING at the code for the SPIR-V magic, so this exercises the other branch.
            const string Wgsl =
                "@vertex fn main() -> @builtin(position) vec4f { return vec4f(0.0); }";
            ShaderModuleDesc moduleDesc = new ShaderModuleDesc
            {
                Code = System.Text.Encoding.UTF8.GetBytes(Wgsl),
            };

            ShaderModuleHandle module = device.CreateShaderModule(moduleDesc).ValueOr(default);
            Console.WriteLine($"WebGPU WGSL shader module: {Ok(module.IsValid)}");
            if (module.IsValid)
            {
                device.DestroyShaderModule(ref module);
            }

            // The fence has no WebGPU object behind it, so an EMPTY submission carrying a signal
            // is the whole timeline emulation in one call.
            if (device.CreateFence(0).TryGetValue(out IFence? fence))
            {
                device.GetQueue(QueueType.Graphics, 0)!.Submit([], fence, 1);
                bool signaled = fence!.Wait(1, ulong.MaxValue);
                Console.WriteLine($"WebGPU fence signaled: {(signaled ? "OK" : "FAIL")} "
                    + $"(value {fence.CompletedValue()})");
                device.DestroyFence(ref fence);
            }

            if (sampler.IsValid)
            {
                device.DestroySampler(ref sampler);
            }

            if (view.IsValid)
            {
                device.DestroyTextureView(ref view);
            }

            if (texture.IsValid)
            {
                device.DestroyTexture(ref texture);
            }

            device.WaitIdle();
            Console.WriteLine($"WebGPU device lost: {(device.IsLost() ? "YES (bad)" : "no")}");
            device.Destroy();
            Console.WriteLine("WebGPU backend: OK");
        }
        finally
        {
            backend!.Destroy();
        }
    }

    private static string Ok(bool valid) => valid ? "OK" : "FAIL";

    /// The same sequence again with no GPU behind it.
    ///
    /// A backend that needs no hardware is the one place a create and destroy mismatch is
    /// unambiguous, so the null path is run every time rather than only when Vulkan is missing.
    private static unsafe void RunNull()
    {
        IBackend backend = NullRhi.CreateBackend();

        // The backend OWNS its adapter, its devices and its surfaces, so destroying it frees
        // them and calling DestroySurface as well would be a double free.
        try
        {
            ReadOnlySpan<IAdapter> adapters = backend.EnumerateAdapters();
            Console.WriteLine($"null adapters: {adapters.Length}");

            if (!adapters[0].CreateDevice(new DeviceDesc()).TryGetValue(out IDevice? device)
                || !backend.CreateSurface(0).TryGetValue(out ISurface? surface))
            {
                return;
            }

            SwapChainDesc swapDesc = new SwapChainDesc
            {
                Width = 800,
                Height = 600,
                BufferCount = 2,
            };

            if (!device!.CreateSwapChain(surface!, swapDesc)
                .TryGetValue(out ISwapChain? swapChain))
            {
                return;
            }

            Console.WriteLine($"null swap chain: {swapChain!.Width}x{swapChain.Height}");

            BufferDesc bufferDesc = new BufferDesc
            {
                Size = 256,
                Usage = BufferUsage.Uniform,
                Memory = MemoryLocation.CpuToGpu,
            };

            if (!device.CreateBuffer(bufferDesc).TryGetValue(out BufferHandle buffer))
            {
                return;
            }

            Console.WriteLine(
                $"null buffer mapped: {((device.Map(buffer) != null) ? "yes" : "no")}");
            device.Unmap(buffer);

            if (!device.CreateCommandPool(QueueType.Graphics).TryGetValue(out ICommandPool? pool)
                || !pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
            {
                return;
            }

            _ = swapChain.AcquireNextImage();
            encoder!.TransitionTexture(swapChain.CurrentTexture, ResourceState.Undefined,
                ResourceState.Present);
            ICommandBuffer? commandBuffer = encoder.Finish();

            if (!device.CreateFence(0).TryGetValue(out IFence? fence))
            {
                return;
            }

            ICommandBuffer[] buffers = [commandBuffer!];
            IQueue graphics = device.GetQueue(QueueType.Graphics)!;
            graphics.SubmitFrame(buffers, swapChain, fence, 1);
            _ = fence!.Wait(1, ulong.MaxValue);
            _ = swapChain.Present(graphics);
            Console.WriteLine("null frame completed");

            pool.DestroyEncoder(ref encoder);
            device.DestroyFence(ref fence);
            device.DestroyCommandPool(ref pool);
            device.DestroyBuffer(ref buffer);
            device.DestroySwapChain(ref swapChain);
            Console.WriteLine("null backend: OK");
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// Which windowing system the shell ACTUALLY used, so the backend picks the matching surface
    /// type rather than guessing.
    private static SurfacePlatform SurfacePlatformOf(NativeWindow native) => native.System switch
    {
        WindowSystem.Win32 => SurfacePlatform.Win32,
        WindowSystem.X11 => SurfacePlatform.X11,
        WindowSystem.Wayland => SurfacePlatform.Wayland,
        WindowSystem.Cocoa => SurfacePlatform.Cocoa,
        _ => SurfacePlatform.Unknown,
    };

    private static string AdapterTypeName(AdapterType type) => type switch
    {
        AdapterType.DiscreteGpu => "DiscreteGpu",
        AdapterType.IntegratedGpu => "IntegratedGpu",
        AdapterType.Cpu => "Cpu",
        _ => "Unknown",
    };
}
