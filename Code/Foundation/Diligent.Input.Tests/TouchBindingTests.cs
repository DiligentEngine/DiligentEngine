using Diligent.Core;
using Xunit;

namespace Diligent.Input.Tests;

/// The touch sources, which are the only ones carrying per action state: a virtual stick has to
/// remember which finger owns it and where that finger landed.
public class TouchBindingTests
{
    private const float Step = 1.0f / 60.0f;

    private static bool Near(float a, float b, float epsilon = 0.01f) =>
        float.Abs(a - b) <= epsilon;

    /// Fire on the bottom right quadrant, Move as a floating stick on the left half.
    private static InputMap TouchMap()
    {
        InputMap map = new InputMap();
        ActionSet set = new ActionSet();
        set.Name = "S";
        map.Sets.Add(set);

        InputAction fire = new InputAction();
        fire.Name = "Fire";
        fire.Kind = ActionKind.Button;
        Binding region = new Binding();
        region.Source = BindingSource.TouchButton;
        region.RegionX = 0.5f;
        region.RegionY = 0.5f;
        region.RegionW = 0.5f;
        region.RegionH = 0.5f;
        fire.Bindings.Add(region);
        set.Actions.Add(fire);

        InputAction move = new InputAction();
        move.Name = "Move";
        move.Kind = ActionKind.Axis2D;
        Binding stick = new Binding();
        stick.Source = BindingSource.TouchStick;
        stick.RegionX = 0.0f;
        stick.RegionY = 0.0f;
        stick.RegionW = 0.5f;
        stick.RegionH = 1.0f;
        stick.StickRadius = 0.1f;
        stick.DeadZone = 0.1f;
        move.Bindings.Add(stick);
        set.Actions.Add(move);

        return map;
    }

    [Fact]
    public void TheTouchMapIsWellFormed()
    {
        InputMap map = TouchMap();
        Assert.True(InputMapValidation.Validate(map, out string error), error);

        // And the kinds are still enforced: a stick is not a button.
        Binding wrong = new Binding();
        wrong.Source = BindingSource.TouchStick;
        map.Sets[0].Actions[0].Bindings.Add(wrong);
        Assert.False(InputMapValidation.Validate(map));
    }

    [Fact]
    public void ARegionButtonOnlyFiresInsideItsRegion()
    {
        InputMap map = TouchMap();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef fire = runtime.Resolve("Fire");
        FakeDevices devices = new FakeDevices();

        devices.FakeTouch.Set(1, 0.2f, 0.2f);
        runtime.Update(devices, Step);
        Assert.False(runtime.IsDown(fire));

        devices.FakeTouch.Set(1, 0.8f, 0.8f);
        runtime.Update(devices, Step);
        Assert.True(runtime.IsDown(fire));
        Assert.True(runtime.WasPressed(fire));

        devices.FakeTouch.Remove(1);
        runtime.Update(devices, Step);
        Assert.False(runtime.IsDown(fire));
        Assert.True(runtime.WasReleased(fire));
    }

    /// The stick anchors where the finger LANDED, deflects over its radius, and clamps at full.
    /// Anchoring on the finger rather than on the art is what makes one usable without looking
    /// down at it. The finger is id 0, as a browser numbers its first finger: the stick once took
    /// id 0 to mean no finger, so a phone's first touch never held it.
    [Fact]
    public void AFloatingStickAnchorsDeflectsAndClamps()
    {
        InputMap map = TouchMap();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef move = runtime.Resolve("Move");
        FakeDevices devices = new FakeDevices();

        devices.FakeTouch.Set(0, 0.25f, 0.5f);
        runtime.Update(devices, Step);
        Assert.True(Near(runtime.Value2D(move).X, 0.0f), "the anchor IS the position");

        // Half the radius out, minus what the dead zone takes off the bottom.
        devices.FakeTouch.Set(0, 0.30f, 0.5f);
        runtime.Update(devices, Step);
        Assert.True(runtime.Value2D(move).X > 0.30f);
        Assert.True(runtime.Value2D(move).X < 0.60f);

        devices.FakeTouch.Set(0, 0.60f, 0.5f);
        runtime.Update(devices, Step);
        Assert.True(Near(runtime.Value2D(move).X, 1.0f), "way past the radius is still full");
        Assert.True(Near(runtime.Value2D(move).Y, 0.0f));

        // The controls, as an on-screen guide reads them: each binding with its action, the stick
        // held where its finger came down and where it is now.
        int shown = 0;
        bool fireFirst = false;
        bool stickHeld = false;
        Float2 anchor = Float2.Zero;
        Float2 finger = Float2.Zero;
        runtime.ForEachTouchControl(control =>
        {
            if (shown == 0)
            {
                fireFirst = control.Action == "Fire";
            }

            shown++;
            if (control.Binding.Source == BindingSource.TouchStick)
            {
                stickHeld = control.Held;
                anchor = control.Anchor;
                finger = control.Finger;
            }
        });
        Assert.True((shown == 2) && fireFirst, "in map order");
        Assert.True(stickHeld);
        Assert.True(Near(anchor.X, 0.25f) && Near(finger.X, 0.60f));

        // A disabled set shows nothing.
        runtime.EnableSet("S", false);
        int disabled = 0;
        runtime.ForEachTouchControl(control => disabled++);
        Assert.Equal(0, disabled);
        runtime.EnableSet("S");

        devices.FakeTouch.Remove(0);
        runtime.Update(devices, Step);
        Assert.True(Near(runtime.Value2D(move).X, 0.0f),
            "and it lets go when the finger does");
    }

    /// A finger that wanders in re-anchors where it entered, so it never arrives already
    /// deflected: the value starts at zero either way.
    [Fact]
    public void AFingerEnteringTheRegionAnchorsWhereItEntered()
    {
        InputMap map = TouchMap();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef move = runtime.Resolve("Move");
        FakeDevices devices = new FakeDevices();

        devices.FakeTouch.Set(3, 0.9f, 0.9f);
        runtime.Update(devices, Step);
        Assert.True(Near(runtime.Value2D(move).X, 0.0f));

        devices.FakeTouch.Set(3, 0.25f, 0.5f);
        runtime.Update(devices, Step);
        Assert.True(Near(runtime.Value2D(move).X, 0.0f), "no jump on the frame it arrived");

        devices.FakeTouch.Set(3, 0.35f, 0.5f);
        runtime.Update(devices, Step);
        Assert.True(runtime.Value2D(move).X > 0.0f, "and it deflects from there");
    }

    /// A second finger does not steal a stick that is already owned. The contact id is what makes
    /// a two thumb layout work at all.
    [Fact]
    public void AStickKeepsItsOwnFingerWhileAnotherIsDown()
    {
        InputMap map = TouchMap();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef move = runtime.Resolve("Move");
        ActionRef fire = runtime.Resolve("Fire");
        FakeDevices devices = new FakeDevices();

        devices.FakeTouch.Set(1, 0.20f, 0.5f);
        runtime.Update(devices, Step);
        devices.FakeTouch.Set(1, 0.30f, 0.5f);
        devices.FakeTouch.Set(2, 0.10f, 0.9f);
        runtime.Update(devices, Step);

        Assert.True(runtime.Value2D(move).X > 0.0f, "the first finger still owns the stick");

        // And the other thumb drives the button at the same time.
        devices.FakeTouch.Set(2, 0.80f, 0.80f);
        runtime.Update(devices, Step);
        Assert.True(runtime.IsDown(fire));
        Assert.True(runtime.Value2D(move).X > 0.0f);
    }

    /// No touch device at all: released, and the anchor is dropped rather than kept for a contact
    /// that ended in another session.
    [Fact]
    public void NoTouchDeviceReadsReleased()
    {
        InputMap map = TouchMap();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef move = runtime.Resolve("Move");
        ActionRef fire = runtime.Resolve("Fire");

        ShellInputSource devices = new ShellInputSource(null);
        runtime.Update(devices, Step);
        Assert.False(runtime.IsDown(fire));
        Assert.Equal(Float2.Zero, runtime.Value2D(move));
    }

    /// Touch is a POINTER class, so a menu eating the pointer mutes it the same way it mutes the
    /// mouse.
    [Fact]
    public void TouchIsGatedByThePointerConsumption()
    {
        InputMap map = TouchMap();
        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        ActionRef fire = runtime.Resolve("Fire");
        FakeDevices devices = new FakeDevices();

        devices.FakeTouch.Set(1, 0.8f, 0.8f);
        runtime.Update(devices, Step);
        Assert.True(runtime.IsDown(fire));

        runtime.SetConsumptionMask(new ConsumptionMask { Pointer = true });
        runtime.Update(devices, Step);
        Assert.False(runtime.IsDown(fire));
    }

    /// Touch look: a drag captures a touch that comes down in its region, and reads how far it
    /// moved each frame (scaled), nothing while it rests, and lets it go when it lifts. A touch
    /// that came down elsewhere and slides in is not taken, and the drag is not among the
    /// on-screen controls.
    [Fact]
    public void ADragReadsTheMovementOfTheTouchItCaptured()
    {
        InputMap map = new InputMap();
        ActionSet set = new ActionSet();
        set.Name = "S";
        map.Sets.Add(set);
        InputAction look = new InputAction();
        look.Name = "Look";
        look.Kind = ActionKind.Axis2D;
        Binding drag = new Binding();
        drag.Source = BindingSource.TouchDrag;

        // The right half.
        drag.RegionX = 0.5f;
        drag.RegionY = 0.0f;
        drag.RegionW = 0.5f;
        drag.RegionH = 1.0f;
        drag.Scale = 100.0f;
        look.Bindings.Add(drag);
        set.Actions.Add(look);
        Assert.True(InputMapValidation.Validate(map, out string error), error);

        ActionRuntime runtime = new ActionRuntime();
        runtime.SetMap(map);
        FakeDevices devices = new FakeDevices();
        ActionRef reference = runtime.Resolve("Look");

        devices.FakeTouch.Set(0, 0.70f, 0.50f);

        // Captured: no movement yet.
        runtime.Update(devices, Step);
        Assert.True(Near(runtime.Value2D(reference).X, 0.0f));

        devices.FakeTouch.Set(0, 0.72f, 0.47f);
        runtime.Update(devices, Step);
        Assert.True(Near(runtime.Value2D(reference).X, 2.0f));
        Assert.True(Near(runtime.Value2D(reference).Y, -3.0f));

        // Resting: nothing.
        runtime.Update(devices, Step);
        Assert.True(Near(runtime.Value2D(reference).X, 0.0f));

        // It follows its touch out of the region.
        devices.FakeTouch.Set(0, 0.40f, 0.47f);
        runtime.Update(devices, Step);
        Assert.True(Near(runtime.Value2D(reference).X, -32.0f));
        devices.FakeTouch.Remove(0);
        runtime.Update(devices, Step);
        Assert.True(Near(runtime.Value2D(reference).X, 0.0f));

        // A touch that came down on the left half and slides into the region is not taken.
        devices.FakeTouch.Set(1, 0.20f, 0.50f);
        runtime.Update(devices, Step);
        devices.FakeTouch.Set(1, 0.70f, 0.50f);
        runtime.Update(devices, Step);
        devices.FakeTouch.Set(1, 0.80f, 0.50f);
        runtime.Update(devices, Step);
        Assert.True(Near(runtime.Value2D(reference).X, 0.0f));
        devices.FakeTouch.Remove(1);
        runtime.Update(devices, Step);

        int shown = 0;
        runtime.ForEachTouchControl(control => shown++);
        Assert.Equal(0, shown);
    }
}
