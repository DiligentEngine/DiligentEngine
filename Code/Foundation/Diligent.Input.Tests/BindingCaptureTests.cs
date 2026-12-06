using Diligent.Shell;
using Xunit;

namespace Diligent.Input.Tests;

/// Listening for the next physical input, for a rebind screen.
public class BindingCaptureTests
{
    private static CaptureFilter KeysOnly()
    {
        CaptureFilter filter = new CaptureFilter();
        filter.MouseButtons = false;
        filter.GamepadButtons = false;
        return filter;
    }

    [Fact]
    public void NothingActiveKeepsListening()
    {
        FakeDevices devices = new FakeDevices();
        _ = devices.AddPad();
        Assert.False(BindingCapture.Capture(devices, KeysOnly(), out _));
    }

    [Fact]
    public void AKeyPressCapturesAsAKeyBinding()
    {
        FakeDevices devices = new FakeDevices();
        devices.FakeKeyboard.SetPressed(KeyCode.F);

        Assert.True(BindingCapture.Capture(devices, KeysOnly(), out Binding binding));
        Assert.Equal(BindingSource.Key, binding.Source);
        Assert.Equal((uint)KeyCode.F, binding.Code);
    }

    /// A rebind captures the PRESS edge, not the hold: a key still down from the click that opened
    /// the rebind screen must not bind itself.
    [Fact]
    public void AHeldKeyIsNotACapture()
    {
        FakeDevices devices = new FakeDevices();
        devices.FakeKeyboard.SetDown(KeyCode.F);
        Assert.False(BindingCapture.Capture(devices, KeysOnly(), out _));
    }

    /// Stick drift is ignored unless the screen asked for sticks, which is the whole reason the
    /// analog filters default off.
    [Fact]
    public void StickNoiseIsIgnoredUnlessAskedFor()
    {
        FakeDevices devices = new FakeDevices();
        FakeGamepad pad = devices.AddPad();
        pad.SetAxis(GamepadAxis.RightX, 0.9f);

        Assert.False(BindingCapture.Capture(devices, KeysOnly(), out _));

        CaptureFilter sticks = new CaptureFilter();
        sticks.Keys = false;
        sticks.MouseButtons = false;
        sticks.GamepadButtons = false;
        sticks.GamepadSticks = true;

        Assert.True(BindingCapture.Capture(devices, sticks, out Binding binding));
        Assert.Equal(BindingSource.GamepadStick, binding.Source);
        Assert.Equal((uint)StickCode.Right, binding.Code);
    }

    /// And a stick barely off centre is not an activation either: the threshold is well above the
    /// press point precisely so drift never binds.
    [Fact]
    public void ASlightlyDeflectedStickIsNotAnActivation()
    {
        FakeDevices devices = new FakeDevices();
        FakeGamepad pad = devices.AddPad();
        pad.SetAxis(GamepadAxis.LeftX, 0.5f);

        CaptureFilter sticks = new CaptureFilter();
        sticks.Keys = false;
        sticks.MouseButtons = false;
        sticks.GamepadButtons = false;
        sticks.GamepadSticks = true;
        Assert.False(BindingCapture.Capture(devices, sticks, out _));
    }

    [Fact]
    public void APadButtonCapturesWhileKeysAreFilteredOut()
    {
        FakeDevices devices = new FakeDevices();
        FakeGamepad pad = devices.AddPad();
        pad.SetPressed(GamepadButton.North);

        CaptureFilter filter = new CaptureFilter();
        filter.Keys = false;
        filter.MouseButtons = false;

        Assert.True(BindingCapture.Capture(devices, filter, out Binding binding));
        Assert.Equal(BindingSource.GamepadButton, binding.Source);
        Assert.Equal((uint)GamepadButton.North, binding.Code);
    }

    [Fact]
    public void AMouseButtonCaptures()
    {
        FakeDevices devices = new FakeDevices();
        devices.FakeMouse.SetPressed(MouseButton.Right);

        Assert.True(BindingCapture.Capture(devices, new CaptureFilter(), out Binding binding));
        Assert.Equal(BindingSource.MouseButton, binding.Source);
        Assert.Equal((uint)MouseButton.Right, binding.Code);
    }

    /// An axis rebind opts in, and then a trigger past the threshold binds as an axis.
    [Fact]
    public void AnAxisCapturesOnlyWhenOptedIn()
    {
        FakeDevices devices = new FakeDevices();
        FakeGamepad pad = devices.AddPad();
        pad.SetAxis(GamepadAxis.RightTrigger, 0.9f);

        CaptureFilter noAxes = new CaptureFilter();
        noAxes.Keys = false;
        noAxes.MouseButtons = false;
        noAxes.GamepadButtons = false;
        Assert.False(BindingCapture.Capture(devices, noAxes, out _));

        CaptureFilter axes = noAxes;
        axes.GamepadAxes = true;
        Assert.True(BindingCapture.Capture(devices, axes, out Binding binding));
        Assert.Equal(BindingSource.GamepadAxis, binding.Source);
        Assert.Equal((uint)GamepadAxis.RightTrigger, binding.Code);
    }

    /// A disconnected pad is not a source: it reports whatever it last held, and binding that
    /// would bind a ghost.
    [Fact]
    public void ADisconnectedPadCapturesNothing()
    {
        FakeDevices devices = new FakeDevices();
        FakeGamepad pad = devices.AddPad();
        pad.SetPressed(GamepadButton.South);
        pad.Connected = false;

        CaptureFilter filter = new CaptureFilter();
        filter.Keys = false;
        filter.MouseButtons = false;
        Assert.False(BindingCapture.Capture(devices, filter, out _));
    }

    /// A provider with no devices keeps listening rather than faulting.
    [Fact]
    public void NoDevicesKeepsListening()
    {
        ShellInputSource devices = new ShellInputSource(null);
        CaptureFilter filter = new CaptureFilter();
        filter.GamepadAxes = true;
        filter.GamepadSticks = true;
        Assert.False(BindingCapture.Capture(devices, filter, out _));
    }
}
