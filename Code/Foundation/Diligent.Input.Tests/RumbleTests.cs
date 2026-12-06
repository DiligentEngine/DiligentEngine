using Xunit;

namespace Diligent.Input.Tests;

/// A rumble is asked of the runtime and reaches a pad through the next update's devices.
public class RumbleTests
{
    private const float Step = 1.0f / 60.0f;

    private static bool Near(float a, float b) => float.Abs(a - b) <= 0.001f;

    [Fact]
    public void ARumbleWaitsForTheNextUpdateAndReachesItsPadThroughThatFramesDevices()
    {
        InputMap map = InputTestMaps.Gameplay();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        FakeDevices devices = new FakeDevices();
        FakeGamepad pad0 = devices.AddPad();
        FakeGamepad pad1 = devices.AddPad();

        // Asked between frames: nothing reaches a pad until the update that has the devices.
        runtime.Rumble(1, 0.8f, 0.4f, 0.25f);
        Assert.Equal(0, pad1.RumbleCalls);
        runtime.Update(devices, Step);
        Assert.Equal(1, pad1.RumbleCalls);
        Assert.True(Near(pad1.RumbleLow, 0.8f));
        Assert.True(Near(pad1.RumbleHigh, 0.4f));
        Assert.Equal(250u, pad1.RumbleMs);
        Assert.Equal(0, pad0.RumbleCalls);

        // Applied once: the next update asks nothing more.
        runtime.Update(devices, Step);
        Assert.Equal(1, pad1.RumbleCalls);

        // A later request for the same pad replaces the waiting one; the motors clamp to 0..1.
        runtime.Rumble(0, 0.2f, 0.2f, 1.0f);
        runtime.Rumble(0, 2.0f, -1.0f, 0.1f);
        runtime.Update(devices, Step);
        Assert.Equal(1, pad0.RumbleCalls);
        Assert.True(Near(pad0.RumbleLow, 1.0f));
        Assert.True(Near(pad0.RumbleHigh, 0.0f));
        Assert.Equal(100u, pad0.RumbleMs);

        // A pad that is not there is skipped; StopRumble stops every pad and drops what was
        // waiting.
        runtime.Rumble(5, 1.0f, 1.0f, 1.0f);
        runtime.Rumble(0, 1.0f, 1.0f, 1.0f);
        runtime.StopRumble();
        runtime.Update(devices, Step);
        Assert.True(Near(pad0.RumbleLow, 0.0f));
        Assert.Equal(0u, pad0.RumbleMs);
        Assert.True(Near(pad1.RumbleLow, 0.0f));

        // The run's end has no update to wait for: the helper stops every pad of its source at
        // once.
        pad0.RumbleLow = 0.5f;
        ActionRuntime.StopAllRumble(devices);
        Assert.True(Near(pad0.RumbleLow, 0.0f));
    }
}
