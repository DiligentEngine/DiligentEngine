using Diligent.Core;
using Xunit;

namespace Diligent.Input.Tests;

/// Where the pointer is over the game's view: 0 to 1 over the area the source measures the mouse
/// in, a finger before the mouse, and none while the mouse is locked for mouse look.
public class PointerTests
{
    private const float Step = 1.0f / 60.0f;

    [Fact]
    public void ThePointerReadsZeroToOneOverItsAreaAFingerFirstAndNoneWhileLocked()
    {
        ActionRuntime runtime = new ActionRuntime();
        FakeDevices devices = new FakeDevices();

        // A mouse over an area of unknown size is no pointer.
        devices.FakeMouse.X = 320.0f;
        devices.FakeMouse.Y = 90.0f;
        runtime.Update(devices, Step);
        Assert.False(runtime.HasPointer);

        // Over a 640 x 360 view: half across, a quarter down.
        devices.PointerArea = new Float2(640.0f, 360.0f);
        runtime.Update(devices, Step);
        Assert.True(runtime.HasPointer);
        Assert.Equal(0.5f, runtime.Pointer.X, 1e-5f);
        Assert.Equal(0.25f, runtime.Pointer.Y, 1e-5f);

        // Past the view (a letterbox bar), past 1.
        devices.FakeMouse.X = 700.0f;
        runtime.Update(devices, Step);
        Assert.True(runtime.Pointer.X > 1.0f);

        // A finger down is the pointer, already normalized.
        devices.FakeTouch.Set(1, 0.1f, 0.9f);
        runtime.Update(devices, Step);
        Assert.True(runtime.HasPointer);
        Assert.Equal(0.1f, runtime.Pointer.X, 1e-5f);
        Assert.Equal(0.9f, runtime.Pointer.Y, 1e-5f);
        devices.FakeTouch.Remove(1);

        // Locked for mouse look, the mouse points at nothing.
        runtime.SetPointerLock(true);
        runtime.Update(devices, Step);
        Assert.False(runtime.HasPointer);
        runtime.SetPointerLock(false);
        runtime.Update(devices, Step);
        Assert.True(runtime.HasPointer);
    }
}
