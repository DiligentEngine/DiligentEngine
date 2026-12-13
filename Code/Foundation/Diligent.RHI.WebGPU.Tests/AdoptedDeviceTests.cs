using System;
using Xunit;

namespace Diligent.RHI.WebGPU.Tests;

/// The seam that lets a browser host hand the engine a device it already made.
///
/// WHAT A DESKTOP SUITE CAN ACTUALLY CHECK, which is less than the whole: the decision, not the
/// adoption. A device can only be adopted where one exists to adopt, and that is a page with
/// navigator.gpu; these cases pin the off-browser half, which is that nothing is adopted, no
/// import is looked for, and the ordinary request path is left alone. The browser half is proved
/// by running it: Spikes/WebTriangleJsDevice draws and keeps drawing through exactly this
/// mechanism, and the sample does the same once its page awaits the device.
public sealed class AdoptedDeviceTests
{
    [Fact]
    public void OffBrowserThereIsNoPreinitializedDeviceAndNothingIsImported()
    {
        // The import is declared unconditionally and resolved at its first call, so the real
        // assertion here is that the call does not happen: a desktop run that looked for
        // emscripten_webgpu_get_device would fail to resolve it and throw rather than answer.
        Assert.False(OperatingSystem.IsBrowser());
        Assert.False(WebGpuApi.TryGetPreinitializedDevice(out nint device));
        Assert.Equal(0, device);
    }

    [Fact]
    public void AskingTwiceOffBrowserIsStillNothing()
    {
        // Idempotent and side effect free: the browser path caches a device id inside
        // emdawnwebgpu, and this one must not be remembering anything at all.
        Assert.False(WebGpuApi.TryGetPreinitializedDevice(out nint first));
        Assert.False(WebGpuApi.TryGetPreinitializedDevice(out nint second));
        Assert.Equal(0, first);
        Assert.Equal(0, second);
    }
}
