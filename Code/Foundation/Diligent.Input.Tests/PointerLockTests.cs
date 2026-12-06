using Xunit;

namespace Diligent.Input.Tests;

/// A pointer lock is asked of the runtime and reaches the mouse through the next update's devices,
/// as a rumble reaches its pad.
public class PointerLockTests
{
    private const float Step = 1.0f / 60.0f;

    [Fact]
    public void APointerLockWaitsForTheNextUpdateHoldsUntilFreedAndReadsWhatTheHostGrants()
    {
        InputMap map = InputTestMaps.Gameplay();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        FakeDevices devices = new FakeDevices();
        FakeMouse mouse = devices.FakeMouse;

        // Asked between frames: the mouse is told at the next update, and hides.
        runtime.SetPointerLock(true);
        Assert.False(mouse.Relative);
        Assert.False(runtime.PointerLocked);
        runtime.Update(devices, Step);
        Assert.True(mouse.Relative);
        Assert.False(mouse.Visible);
        Assert.True(runtime.PointerLocked);

        // Held: later updates tell the mouse nothing more.
        runtime.Update(devices, Step);
        Assert.Equal(1, mouse.RelativeCalls);

        // The host ends the lock (a browser's Escape): it reads unlocked while still asked, and
        // the runtime does not fight the host for it.
        mouse.Relative = false;
        runtime.Update(devices, Step);
        Assert.False(runtime.PointerLocked);
        Assert.True(runtime.PointerLockApplied);
        Assert.False(mouse.Relative);

        // Freed: the mouse is told and shows again.
        mouse.Relative = true;
        runtime.SetPointerLock(false);
        runtime.Update(devices, Step);
        Assert.False(mouse.Relative);
        Assert.True(mouse.Visible);
        Assert.False(runtime.PointerLocked);

        // A run's end frees the devices and forgets the ask.
        runtime.SetPointerLock(true);
        runtime.Update(devices, Step);
        Assert.True(mouse.Relative);
        ActionRuntime.ReleasePointerLock(devices);
        runtime.ResetPointerLock();
        Assert.False(mouse.Relative);
        Assert.True(mouse.Visible);
        runtime.Update(devices, Step);
        Assert.False(mouse.Relative);
        Assert.False(runtime.PointerLockApplied);
    }

    /// A host that swaps its devices while a lock holds (the editor's scripted input for a test
    /// run, in and out): the new mouse is locked as asked, so the lock does not read as ended by
    /// the host.
    [Fact]
    public void APointerLockFollowsTheHostOntoAnotherMouse()
    {
        InputMap map = InputTestMaps.Gameplay();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        FakeDevices first = new FakeDevices();
        FakeDevices second = new FakeDevices();

        runtime.SetPointerLock(true);
        runtime.Update(first, Step);
        Assert.True(runtime.PointerLocked);

        runtime.Update(second, Step);
        Assert.True(second.FakeMouse.Relative);
        Assert.False(second.FakeMouse.Visible);
        Assert.True(runtime.PointerLocked);

        // Freed on the second and back on the first: the first is freed too.
        runtime.SetPointerLock(false);
        runtime.Update(second, Step);
        Assert.False(second.FakeMouse.Relative);
        runtime.Update(first, Step);
        Assert.False(first.FakeMouse.Relative);
        Assert.True(first.FakeMouse.Visible);

        // A runtime that never locked leaves a new mouse as it is.
        ActionRuntime other = new ActionRuntime();
        other.SetMap(map);
        FakeDevices third = new FakeDevices();
        third.FakeMouse.Relative = true;
        other.Update(first, Step);
        other.Update(third, Step);
        Assert.True(third.FakeMouse.Relative);
    }
}
