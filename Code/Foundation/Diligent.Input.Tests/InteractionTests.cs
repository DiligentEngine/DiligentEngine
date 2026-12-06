using Diligent.Shell;
using Xunit;

namespace Diligent.Input.Tests;

/// The press state machines, so a game does not write the same timing logic for every ability it
/// has.
public class InteractionTests
{
    private const float Step = 1.0f / 60.0f;

    private static InputMap Button(InteractionKind kind, float seconds)
    {
        InputMap map = InputTestMaps.Single("Act", ActionKind.Button,
            InputTestMaps.Key(KeyCode.Space));
        map.Sets[0].Actions[0].Interaction = new Interaction { Kind = kind, Seconds = seconds };
        return map;
    }

    /// Hold: nothing until the threshold, then a single edge and a press that STAYS down rather
    /// than pulsing on the one frame that crossed it.
    [Fact]
    public void AHoldWaitsForItsThresholdAndThenStaysDown()
    {
        InputMap map = Button(InteractionKind.Hold, 0.2f);
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef act = runtime.Resolve("Act");
        FakeDevices devices = new FakeDevices();

        devices.FakeKeyboard.SetDown(KeyCode.Space);
        for (int i = 0; i < 6; i++)
        {
            runtime.Update(devices, Step);
            Assert.False(runtime.IsDown(act), "0.1s is not 0.2s");
        }

        bool edged = false;
        for (int i = 0; i < 8; i++)
        {
            runtime.Update(devices, Step);
            edged = edged || runtime.WasPressed(act);
        }

        Assert.True(edged, "exactly one edge, once the threshold was crossed");
        Assert.True(runtime.IsDown(act));

        runtime.Update(devices, Step);
        Assert.True(runtime.IsDown(act));
        Assert.False(runtime.WasPressed(act));

        devices.FakeKeyboard.SetDown(KeyCode.Space, false);
        runtime.Update(devices, Step);
        Assert.False(runtime.IsDown(act));
        Assert.True(runtime.WasReleased(act));
    }

    /// Releasing a hold before its threshold rearms it: the next press starts from zero rather than
    /// inheriting the time already spent.
    [Fact]
    public void AnAbandonedHoldRestartsItsClock()
    {
        InputMap map = Button(InteractionKind.Hold, 0.2f);
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef act = runtime.Resolve("Act");
        FakeDevices devices = new FakeDevices();

        devices.FakeKeyboard.SetDown(KeyCode.Space);
        for (int i = 0; i < 10; i++)
        {
            runtime.Update(devices, Step);
        }

        devices.FakeKeyboard.SetDown(KeyCode.Space, false);
        runtime.Update(devices, Step);

        devices.FakeKeyboard.SetDown(KeyCode.Space);
        for (int i = 0; i < 6; i++)
        {
            runtime.Update(devices, Step);
            Assert.False(runtime.IsDown(act), "the abandoned 0.16s did not carry over");
        }
    }

    /// Tap: a pulse at RELEASE and only if the press was short. A tap cannot be recognised while
    /// it is still going on, which is why it fires late rather than early.
    [Fact]
    public void ATapPulsesOnceAtReleaseAndOnlyIfItWasShort()
    {
        InputMap map = Button(InteractionKind.Tap, 0.15f);
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef act = runtime.Resolve("Act");
        FakeDevices devices = new FakeDevices();

        devices.FakeKeyboard.SetDown(KeyCode.Space);
        for (int i = 0; i < 4; i++)
        {
            runtime.Update(devices, Step);
            Assert.False(runtime.IsDown(act), "nothing fires while the finger is still down");
        }

        devices.FakeKeyboard.SetDown(KeyCode.Space, false);
        runtime.Update(devices, Step);
        Assert.True(runtime.WasPressed(act));
        Assert.True(runtime.IsDown(act));

        runtime.Update(devices, Step);
        Assert.False(runtime.IsDown(act), "one frame, then gone");
        Assert.True(runtime.WasReleased(act));

        // A long press is not a tap, and produces nothing at all.
        devices.FakeKeyboard.SetDown(KeyCode.Space);
        for (int i = 0; i < 20; i++)
        {
            runtime.Update(devices, Step);
        }

        devices.FakeKeyboard.SetDown(KeyCode.Space, false);
        runtime.Update(devices, Step);
        Assert.False(runtime.WasPressed(act));
        Assert.False(runtime.IsDown(act));
    }

    /// DoubleTap: the pulse is on the SECOND press, and only if it lands inside the window.
    [Fact]
    public void ADoubleTapFiresOnTheSecondPressInsideTheWindow()
    {
        InputMap map = Button(InteractionKind.DoubleTap, 0.25f);
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef act = runtime.Resolve("Act");
        FakeDevices devices = new FakeDevices();

        bool Tap(int gapFrames)
        {
            devices.FakeKeyboard.SetDown(KeyCode.Space);
            runtime.Update(devices, Step);
            bool fired = runtime.WasPressed(act);

            devices.FakeKeyboard.SetDown(KeyCode.Space, false);
            runtime.Update(devices, Step);
            for (int i = 0; i < gapFrames; i++)
            {
                runtime.Update(devices, Step);
            }

            return fired;
        }

        Assert.False(Tap(2), "the first tap only arms the window");
        Assert.True(Tap(2), "the second inside it fires");
        Assert.False(Tap(30), "the pair was consumed, so this arms again");
        Assert.False(Tap(30), "and a tap outside the window never completes a pair");
    }

    /// None passes the press straight through, which is what most actions want.
    [Fact]
    public void NoInteractionPassesThePressThrough()
    {
        InputMap map = Button(InteractionKind.None, 0.3f);
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef act = runtime.Resolve("Act");
        FakeDevices devices = new FakeDevices();

        devices.FakeKeyboard.SetDown(KeyCode.Space);
        runtime.Update(devices, Step);
        Assert.True(runtime.IsDown(act));
        Assert.True(runtime.WasPressed(act));
    }

    /// An interaction reshapes the reported PRESS, not the value: a hold below its threshold still
    /// reports the physical value, which is what a charge meter reads.
    [Fact]
    public void AnInteractionShapesThePressNotTheValue()
    {
        InputMap map = Button(InteractionKind.Hold, 0.2f);
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef act = runtime.Resolve("Act");
        FakeDevices devices = new FakeDevices();

        devices.FakeKeyboard.SetDown(KeyCode.Space);
        runtime.Update(devices, Step);
        Assert.False(runtime.IsDown(act));
        Assert.Equal(1.0f, runtime.Value(act));
    }
}
