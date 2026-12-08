using System;
using Wgpu;
using Xunit;

namespace Diligent.RHI.WebGPU.Tests;

/// The binding actually reaches wgpu-native, which is the one thing that has to be true
/// before any of the backend is worth writing.
///
/// These call the library rather than inspecting the declarations, because a generated
/// binding that compiles can still be wrong about linkage, and a version read back out of
/// the sidecar catches a stale one beside the executable.
public sealed unsafe class BindingTests
{
    /// The vendored sidecar, whose headers the generator's bindings came from.
    private const uint ExpectedVersion = 0x1D000101; // v29.0.1.1

    [Fact]
    public void TheSidecarLoadsAndReportsThePinnedVersion()
    {
        uint version = WebGpuBackendInfo.NativeVersion;

        // wgpu-native answered, so the sidecar resolved.
        Assert.NotEqual(0u, version);

        string spelled = WebGpuBackendInfo.NativeVersionString();
        Assert.Equal(ExpectedVersion, version);
        Assert.Equal("29.0.1.1", spelled);
    }

    /// An instance is the first object the standard header can make, and making one proves the
    /// descriptor layout agrees with the library's: a struct the generator got wrong shows up
    /// here as a null instance rather than as a compile error.
    [Fact]
    public void AnInstanceCreatesAndReleasesThroughTheStandardHeader()
    {
        WGPUInstance* instance = WgpuNative.wgpuCreateInstance(null);
        Assert.True(instance != null, "the standard entry point built an instance");
        WgpuNative.wgpuInstanceRelease(instance);
    }

    /// The wgpu-native EXTENSION surface, which is the desktop-only half and the part a browser
    /// build compiles out. Enumerating adapters has no standard counterpart, so this is what
    /// says the extension header's entry points linked too.
    ///
    /// It is also what would have caught the generator reading one header at a time: before
    /// webgpu.h became wgpu.h's prelude, WGPUInstance was an unknown name here and the instance
    /// went in BY VALUE as a one byte empty struct.
    [Fact]
    public void TheNativeExtensionEnumeratesAdapters()
    {
        WGPUInstance* instance = WgpuNative.wgpuCreateInstance(null);
        Assert.True(instance != null);

        try
        {
            // Count first with a null array, which is how the call reports how many there are.
            nuint count = WgpuNative.wgpuInstanceEnumerateAdapters(instance, null, null);
            Assert.True(count > 0, "the machine has at least one WebGPU adapter");

            WGPUAdapter*[] adapters = new WGPUAdapter*[count];
            fixed (WGPUAdapter** first = adapters)
            {
                nuint filled = WgpuNative.wgpuInstanceEnumerateAdapters(instance, null, first);
                Assert.Equal(count, filled);
            }

            foreach (WGPUAdapter* adapter in adapters)
            {
                Assert.True(adapter != null, "every enumerated adapter is real");
                WgpuNative.wgpuAdapterRelease(adapter);
            }
        }
        finally
        {
            WgpuNative.wgpuInstanceRelease(instance);
        }
    }
}
