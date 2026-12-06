using System.Collections.Generic;
using System.Text;
using Diligent.Shell;
using Xunit;

namespace Diligent.Input.Tests;

/// The input kind in use: the pointer, the keyboard or a pad, from deliberate input only, with a
/// change told to listeners.
public class InputKindTests
{
    /// What binding reads as, for the asserts.
    private static string Describe(Binding? binding)
    {
        if (!binding.HasValue)
        {
            return string.Empty;
        }

        StringBuilder text = new StringBuilder();
        BindingNames.DescribeBinding(binding.Value, text);
        return text.ToString();
    }

    [Fact]
    public void ItStartsAsThePointerAndFollowsAKeyAPadButtonAndAClick()
    {
        Bed bed = new Bed();
        Assert.Equal(InputKind.Pointer, bed.Tracker.Kind);
        bed.Press(KeyCode.A);
        Assert.Equal(InputKind.Keyboard, bed.Frame());
        bed.PressPad(GamepadButton.South);
        Assert.Equal(InputKind.Pad, bed.Frame());
        Assert.Equal(InputKind.Pad, bed.Frame());
        bed.Click();
        Assert.Equal(InputKind.Pointer, bed.Frame());
    }

    [Fact]
    public void TheMouseCountsPastAFewPixelsOrAWheelTurnNotANudge()
    {
        Bed bed = new Bed();
        bed.Tracker.SetKind(InputKind.Pad);
        bed.Devices.FakeMouse.DeltaX = 1.0f;
        bed.Devices.FakeMouse.DeltaY = 1.0f;
        Assert.Equal(InputKind.Pad, bed.Frame());
        bed.Devices.FakeMouse.DeltaX = 6.0f;
        Assert.Equal(InputKind.Pointer, bed.Frame());
        bed.Tracker.SetKind(InputKind.Keyboard);
        bed.Devices.FakeMouse.ScrollY = 1.0f;
        Assert.Equal(InputKind.Pointer, bed.Frame());
    }

    [Fact]
    public void AStickCountsWhenPushedPastThePressPointNotWhileItRestsOrStaysHeldThere()
    {
        Bed bed = new Bed();

        // Drift.
        bed.Pad.SetAxis(GamepadAxis.LeftX, 0.2f);
        Assert.Equal(InputKind.Pointer, bed.Frame());

        // Pushed.
        bed.Pad.SetAxis(GamepadAxis.LeftX, 0.9f);
        Assert.Equal(InputKind.Pad, bed.Frame());
        bed.Click();
        Assert.Equal(InputKind.Pointer, bed.Frame());
        Assert.Equal(InputKind.Pointer, bed.Frame());
        bed.Pad.SetAxis(GamepadAxis.LeftX, 0.0f);
        Assert.Equal(InputKind.Pointer, bed.Frame());

        // A trigger too.
        bed.Pad.SetAxis(GamepadAxis.RightTrigger, 1.0f);
        Assert.Equal(InputKind.Pad, bed.Frame());
    }

    [Fact]
    public void InOneFrameAPressOutranksMotionAPadTheKeyboardTheKeyboardTheMouse()
    {
        Bed bed = new Bed();
        bed.Press(KeyCode.W);
        bed.Devices.FakeMouse.DeltaX = 40.0f;
        Assert.Equal(InputKind.Keyboard, bed.Frame());
        bed.Press(KeyCode.W);
        bed.PressPad(GamepadButton.East);
        Assert.Equal(InputKind.Pad, bed.Frame());
        bed.Click();
        bed.Press(KeyCode.Space);
        Assert.Equal(InputKind.Keyboard, bed.Frame());
    }

    [Fact]
    public void AFingerPutDownIsThePointerAndOneHeldIsNotAgain()
    {
        Bed bed = new Bed();
        bed.Tracker.SetKind(InputKind.Pad);
        bed.Devices.FakeTouch.Set(1, 0.5f, 0.5f);
        Assert.Equal(InputKind.Pointer, bed.Frame());
        bed.Tracker.SetKind(InputKind.Pad);
        Assert.Equal(InputKind.Pad, bed.Frame());
    }

    [Fact]
    public void ListenersHearEachChangeOnceAndOneMayLeaveFromInside()
    {
        Bed bed = new Bed();
        List<InputKind> heard = [];
        uint token = 0;
        bool removed = false;
        token = bed.Tracker.AddListener(kind =>
        {
            heard.Add(kind);
            if (kind == InputKind.Pointer)
            {
                removed = bed.Tracker.RemoveListener(token);
            }
        });

        // One after it still hears the change the first left during.
        List<InputKind> after = [];
        _ = bed.Tracker.AddListener(after.Add);
        bed.PressPad(GamepadButton.South);
        _ = bed.Frame();
        bed.PressPad(GamepadButton.South);

        // The same kind: no change.
        _ = bed.Frame();
        bed.Click();
        _ = bed.Frame();
        bed.Press(KeyCode.A);

        // It left.
        _ = bed.Frame();
        Assert.True(removed);
        Assert.Equal(2, heard.Count);
        Assert.Equal(InputKind.Pad, heard[0]);
        Assert.Equal(InputKind.Pointer, heard[1]);
        Assert.Equal(3, after.Count);
        Assert.Equal(InputKind.Pointer, after[1]);
        Assert.False(bed.Tracker.RemoveListener(token));
        Assert.Equal("pad", InputKind.Pad.Name());
        Assert.Equal("keyboard", InputKind.Keyboard.Name());
        Assert.Equal("pointer", InputKind.Pointer.Name());
    }

    [Fact]
    public void ADisconnectedPadCountsForNothing()
    {
        Bed bed = new Bed();
        bed.Pad.Connected = false;
        bed.PressPad(GamepadButton.South);
        Assert.Equal(InputKind.Pointer, bed.Frame());
    }

    [Fact]
    public void AnActionShowsItsBindingForTheDeviceInHandElseItsFirst()
    {
        ActionRuntime runtime = new ActionRuntime();

        // Jump: Space, then the pad's south button.
        InputMap map = InputTestMaps.Gameplay();
        runtime.SetMap(map);
        runtime.DisableSet("Menu");

        Assert.True(ShownBinding.For(runtime, "Jump", string.Empty, InputKind.Keyboard)
            .HasValue);
        Assert.Equal("Space",
            Describe(ShownBinding.For(runtime, "Jump", string.Empty, InputKind.Keyboard)));
        Assert.Equal("Pad South",
            Describe(ShownBinding.For(runtime, "Jump", string.Empty, InputKind.Pad)));

        // The pointer has no keys of its own: it shows the keyboard's.
        Assert.Equal("Space",
            Describe(ShownBinding.For(runtime, "Jump", string.Empty, InputKind.Pointer)));

        // An action with no binding of the kind in hand shows its first; an unknown one shows
        // none.
        runtime.EnableSet("Menu");
        Binding? confirm = ShownBinding.For(runtime, "Confirm", string.Empty, InputKind.Pad);
        Assert.True(confirm.HasValue);
        Assert.Equal("Space", Describe(confirm));
        Assert.False(ShownBinding.For(runtime, "Fly", string.Empty, InputKind.Keyboard)
            .HasValue);
        Assert.False(ShownBinding.For(runtime, string.Empty, string.Empty, InputKind.Keyboard)
            .HasValue);
        Assert.False(ShownBinding.For(null, "Jump", string.Empty, InputKind.Keyboard).HasValue);

        // Named, a set is read whether enabled or not; unnamed, only an enabled set is.
        runtime.DisableSet("Menu");
        Assert.False(ShownBinding.For(runtime, "Confirm", string.Empty, InputKind.Keyboard)
            .HasValue);
        Assert.True(ShownBinding.For(runtime, "Confirm", "Menu", InputKind.Keyboard).HasValue);

        Binding stick = new Binding();
        stick.Source = BindingSource.GamepadStick;
        Assert.Equal(InputKind.Pad, ShownBinding.KindOf(stick));
        Binding touch = new Binding();
        touch.Source = BindingSource.TouchButton;
        Assert.Equal(InputKind.Pointer, ShownBinding.KindOf(touch));
        Binding mouse = new Binding();
        mouse.Source = BindingSource.MouseButton;
        Assert.Equal(InputKind.Keyboard, ShownBinding.KindOf(mouse));
    }

    /// One frame's devices: each test sets this frame's edges, then the tracker reads them.
    private sealed class Bed
    {
        public Bed() => Pad = Devices.AddPad();

        public FakeDevices Devices { get; } = new FakeDevices();

        public FakeGamepad Pad { get; }

        public InputKindTracker Tracker { get; } = new InputKindTracker();

        /// The edges of the last frame end, as the shell's pump ends them.
        public void NextFrame()
        {
            for (uint code = 0; code < (uint)KeyCode.Count; code++)
            {
                Devices.FakeKeyboard.SetPressed((KeyCode)code, false);
            }

            for (uint code = 0; code < (uint)MouseButton.Count; code++)
            {
                Devices.FakeMouse.SetPressed((MouseButton)code, false);
            }

            for (uint code = 0; code < (uint)GamepadButton.Count; code++)
            {
                Pad.SetPressed((GamepadButton)code, false);
            }

            Devices.FakeMouse.DeltaX = 0.0f;
            Devices.FakeMouse.DeltaY = 0.0f;
            Devices.FakeMouse.ScrollY = 0.0f;
        }

        public InputKind Frame()
        {
            Tracker.Update(Devices);
            NextFrame();
            return Tracker.Kind;
        }

        public void Press(KeyCode key) => Devices.FakeKeyboard.SetPressed(key);

        public void PressPad(GamepadButton button) => Pad.SetPressed(button);

        public void Click() => Devices.FakeMouse.SetPressed(MouseButton.Left);
    }
}
