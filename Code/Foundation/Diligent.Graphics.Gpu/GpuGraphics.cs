using System;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Graphics.Null;
using Diligent.RHI;
using Diligent.RHI.DX12;
using Diligent.RHI.Validation;
using Diligent.RHI.Vulkan;
using Diligent.RHI.WebGPU;

namespace Diligent.Graphics.Gpu;

/// Turning a GraphicsDeviceDesc into a live device on a real backend.
///
/// The one place a backend is named. Everything above it, the application host, the UI, the
/// renderer, talks to GraphicsDevice and never to Vulkan, which is what lets a headless consumer
/// link Diligent.Graphics.Null instead of this and change nothing else.
///
/// THE PLATFORM SPLITS ARE AT RUN TIME, not compile time, which is this port's standing
/// divergence. Beef compiled whole backends out with `#if BF_PLATFORM_WINDOWS` and
/// `#if !BF_PLATFORM_ANDROID`, so their namespaces did not exist off those platforms. Here every
/// backend is one assembly that always references, and the refusal is a check: `RHI.DX12` carries
/// an assembly wide `SupportedOSPlatform("windows10.0.17763.0")`, so the DX12 arm is guarded by
/// the matching `OperatingSystem` call, which is also what satisfies CA1416. The error messages
/// say the same thing the Beef's compiled out arms said.
public static class GpuGraphics
{
    public static Result<GraphicsDevice> CreateDevice(GraphicsDeviceDesc desc)
    {
        if (desc.Backend == BackendType.Null)
        {
            return NullGraphics.CreateDevice(desc.FramesInFlight);
        }

        IBackend? inner;
        switch (desc.Backend)
        {
            case BackendType.Vulkan:
                if (!VulkanRhi.CreateBackend(desc.EnableValidation).TryGetValue(
                    out IBackend? vulkan))
                {
                    GlobalLogger.Log(LogLevel.Error,
                        $"GpuGraphics.CreateDevice: the Vulkan backend could not be created");
                    return Result<GraphicsDevice>.Fail(ErrorCode.Unknown);
                }

                inner = vulkan;
                break;

            case BackendType.DX12:
                // The Beef compiled this arm out off Windows; here the reference always exists
                // and the floor is the one RHI.DX12's assembly declares.
                if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
                {
                    GlobalLogger.Log(LogLevel.Error,
                        $"GpuGraphics.CreateDevice: DX12 is Windows only");
                    return Result<GraphicsDevice>.Fail(ErrorCode.NotSupported);
                }

                if (!DxRhi.CreateBackend(desc.EnableValidation).TryGetValue(out IBackend? dx12))
                {
                    GlobalLogger.Log(LogLevel.Error,
                        $"GpuGraphics.CreateDevice: the DX12 backend could not be created");
                    return Result<GraphicsDevice>.Fail(ErrorCode.Unknown);
                }

                inner = dx12;
                break;

            case BackendType.WebGPU:
                // Android has no wgpu-native library, which is why the Beef compiled this arm
                // out there. A browser reaches WebGPU through emdawnwebgpu instead, so a browser
                // is not refused.
                if (OperatingSystem.IsAndroid())
                {
                    GlobalLogger.Log(LogLevel.Error,
                        $"GpuGraphics.CreateDevice: WebGPU is not available on Android");
                    return Result<GraphicsDevice>.Fail(ErrorCode.NotSupported);
                }

                if (!WebGpuRhi.CreateBackend().TryGetValue(out IBackend? webgpu))
                {
                    GlobalLogger.Log(LogLevel.Error,
                        $"GpuGraphics.CreateDevice: the WebGPU backend could not be created");
                    return Result<GraphicsDevice>.Fail(ErrorCode.Unknown);
                }

                inner = webgpu;
                break;

            default:
                // Null is handled above, and an unknown value is a caller's mistake rather than
                // a backend that failed. The Beef fell through to an Err with a comment; this
                // says which value it was, because the enum can grow.
                GlobalLogger.Log(LogLevel.Error,
                    $"GpuGraphics.CreateDevice: no such backend {desc.Backend}");
                return Result<GraphicsDevice>.Fail(ErrorCode.NotSupported);
        }

        // The wrapper BORROWS the real backend, so both are handed over: one to use, one to
        // destroy.
        IBackend? outer = desc.EnableValidation ? ValidationRhi.Wrap(inner) : inner;
        return GraphicsDevice.FromBackend(outer, inner, desc.FramesInFlight,
            desc.RequiredFeatures);
    }
}
