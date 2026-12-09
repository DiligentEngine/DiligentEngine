using System;
using Diligent.Core;
using Diligent.Graphics;
using Diligent.Graphics.Gpu;
using Xunit;

namespace Diligent.Graphics.Gpu.Tests;

/// Backend SELECTION, which is this module's entire job: it is the one place a backend is named,
/// so what is worth asserting is that each name reaches the backend it names and that each
/// refusal refuses.
///
/// Three of the four arms want real hardware. Those rows SKIP where the backend is not present
/// rather than passing quietly, because a selection test that passes without creating anything
/// would be the easiest kind of false green here.
public sealed class GpuGraphicsTests
{
    /// The headless arm, which runs anywhere and is what a test host or a cook links instead of
    /// a real backend.
    [Fact]
    public void TheNullBackendCreatesADeviceAnywhere()
    {
        GraphicsDeviceDesc desc = new GraphicsDeviceDesc
        {
            Backend = BackendType.Null,
            FramesInFlight = 3,
        };

        Assert.True(GpuGraphics.CreateDevice(desc).TryGetValue(out GraphicsDevice? device));
        using GraphicsDevice owned = device!;

        Assert.Equal(3u, owned.FramesInFlight);
        Assert.NotNull(owned.Raw);
    }

    /// Null is answered BEFORE the switch, so validation never wraps it: the null backend has
    /// nothing to validate and wrapping it would only add a layer over a stub.
    [Fact]
    public void TheNullBackendIgnoresTheValidationRequest()
    {
        GraphicsDeviceDesc desc = new GraphicsDeviceDesc
        {
            Backend = BackendType.Null,
            EnableValidation = true,
            FramesInFlight = 2,
        };

        Assert.True(GpuGraphics.CreateDevice(desc).TryGetValue(out GraphicsDevice? device));
        using GraphicsDevice owned = device!;
        Assert.NotNull(owned.Raw);
    }

    /// A value the enum does not have is a CALLER's mistake, not a backend that failed, and it is
    /// refused as unsupported rather than reported as a creation failure. The Beef fell through
    /// to a bare error; this names the value, because the enum can grow and the next one to be
    /// added will arrive here first.
    [Fact]
    public void ABackendTheEnumDoesNotHaveIsRefusedAsUnsupported()
    {
        GraphicsDeviceDesc desc = new GraphicsDeviceDesc
        {
            Backend = (BackendType)200,
            FramesInFlight = 2,
        };

        Result<GraphicsDevice> result = GpuGraphics.CreateDevice(desc);
        Assert.True(result.IsError);
        Assert.Equal(ErrorCode.NotSupported, result.Error);
    }

    /// Each real backend, selected by name, actually producing a device. This is the contract:
    /// everything above this module talks to GraphicsDevice and never to Vulkan, so if a name
    /// reaches the wrong backend or no backend, this is where it shows.
    [Theory]
    [InlineData(BackendType.Vulkan)]
    [InlineData(BackendType.DX12)]
    [InlineData(BackendType.WebGPU)]
    public void EachRealBackendSelectedByNameProducesADevice(BackendType backend)
    {
        if (!Available(backend, out string why))
        {
            Assert.Skip(why);
            return;
        }

        GraphicsDeviceDesc desc = new GraphicsDeviceDesc
        {
            Backend = backend,
            FramesInFlight = 2,
        };

        Result<GraphicsDevice> result = GpuGraphics.CreateDevice(desc);
        if (result.IsError)
        {
            // A machine without a usable driver for this backend is not a failure of the
            // selection, which is what is under test, so it is reported as a skip with the code
            // rather than a pass or a hard failure.
            Assert.Skip($"{backend}: the backend did not come up here ({result.Error})");
            return;
        }

        Assert.True(result.TryGetValue(out GraphicsDevice? device));
        using GraphicsDevice owned = device!;
        Assert.NotNull(owned.Raw);
        Assert.Equal(2u, owned.FramesInFlight);
    }

    /// The validation wrapper BORROWS the real backend, so the device holds both: one to use and
    /// one to destroy. What is observable from here is that asking for it still yields a working
    /// device and that disposing it does not double free, which is what borrowing gets wrong.
    [Theory]
    [InlineData(BackendType.Vulkan)]
    [InlineData(BackendType.DX12)]
    public void AValidatedBackendStillProducesADeviceThatDisposesOnce(BackendType backend)
    {
        if (!Available(backend, out string why))
        {
            Assert.Skip(why);
            return;
        }

        GraphicsDeviceDesc desc = new GraphicsDeviceDesc
        {
            Backend = backend,
            EnableValidation = true,
            FramesInFlight = 2,
        };

        Result<GraphicsDevice> result = GpuGraphics.CreateDevice(desc);
        if (result.IsError)
        {
            Assert.Skip($"{backend}: the validated backend did not come up here ({result.Error})");
            return;
        }

        Assert.True(result.TryGetValue(out GraphicsDevice? device));
        Assert.NotNull(device!.Raw);

        // Disposed explicitly, twice: the second is what a borrowed inner backend turns into a
        // double free if the device destroys both.
        device.Dispose();
        device.Dispose();
    }

    /// DX12 off Windows is refused by the platform check rather than attempted, and the message
    /// says so. On Windows there is nothing to assert here, so the row skips: the refusal cannot
    /// be provoked on the platform that supports it.
    [Fact]
    public void Dx12IsRefusedOffWindows()
    {
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
        {
            Assert.Skip("this machine meets the DX12 floor, so the refusal cannot be provoked");
            return;
        }

        GraphicsDeviceDesc desc = new GraphicsDeviceDesc
        {
            Backend = BackendType.DX12,
            FramesInFlight = 2,
        };

        Result<GraphicsDevice> result = GpuGraphics.CreateDevice(desc);
        Assert.True(result.IsError);
        Assert.Equal(ErrorCode.NotSupported, result.Error);
    }

    /// Why a backend cannot be tried here. Only the platform floors are checked, not whether a
    /// driver exists: a present platform with no driver is a skip decided by the creation call
    /// itself, which is the honest place for it.
    private static bool Available(BackendType backend, out string why)
    {
        switch (backend)
        {
            case BackendType.DX12 when !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763):
                why = "DX12 needs Windows 10 1809 or later";
                return false;

            case BackendType.WebGPU when OperatingSystem.IsAndroid():
                why = "WebGPU has no wgpu-native library on Android";
                return false;

            default:
                why = string.Empty;
                return true;
        }
    }
}
