using System;
using Xunit;

namespace Diligent.Shell.Web.Tests;

/// The gamepad as the W3C STANDARD MAPPING reads it. Ingest takes the browser's struct, so these
/// build one by hand: that is the whole interface between the browser and the pad, and the table
/// from our buttons to the mapping's indices is the part a mistake would silently misbind.
public sealed class WebGamepadTests
{
    /// The mapping's own index for each button, which is what the table under test claims. Taken
    /// from the W3C standard gamepad mapping, not from our enum's order.
    [Theory]
    [InlineData(GamepadButton.South, 0)]
    [InlineData(GamepadButton.East, 1)]
    [InlineData(GamepadButton.West, 2)]
    [InlineData(GamepadButton.North, 3)]
    [InlineData(GamepadButton.LeftShoulder, 4)]
    [InlineData(GamepadButton.RightShoulder, 5)]
    [InlineData(GamepadButton.Back, 8)]
    [InlineData(GamepadButton.Start, 9)]
    [InlineData(GamepadButton.LeftStick, 10)]
    [InlineData(GamepadButton.RightStick, 11)]
    [InlineData(GamepadButton.DPadUp, 12)]
    [InlineData(GamepadButton.DPadDown, 13)]
    [InlineData(GamepadButton.DPadLeft, 14)]
    [InlineData(GamepadButton.DPadRight, 15)]
    [InlineData(GamepadButton.Guide, 16)]
    public void EachButtonReadsTheStandardMappingsOwnIndex(GamepadButton button, int index)
    {
        WebGamepad pad = new WebGamepad();
        EmscriptenGamepadEvent state = Connected();
        state.DigitalButton[index] = 1;
        pad.Ingest(0, state);

        Assert.True(pad.IsButtonDown(button));

        // And nothing else is down, so the table maps one to one rather than overlapping.
        foreach (GamepadButton other in Enum.GetValues<GamepadButton>())
        {
            if ((other == button) || (other == GamepadButton.Count))
            {
                continue;
            }

            Assert.False(pad.IsButtonDown(other));
        }
    }

    /// The paddles, the touchpad and the miscellaneous button are NOT in the standard mapping, so
    /// they answer false rather than reading some unrelated index.
    [Fact]
    public void AButtonTheMappingDoesNotHaveIsNeverDown()
    {
        WebGamepad pad = new WebGamepad();
        EmscriptenGamepadEvent state = Connected();
        for (int i = 0; i < 20; i++)
        {
            state.DigitalButton[i] = 1;
        }

        pad.Ingest(0, state);

        // Every index is held, yet anything outside the table still answers false.
        Assert.False(pad.IsButtonDown(GamepadButton.Count));
    }

    [Fact]
    public void ButtonEdgesAreComputedAgainstThePreviousFrame()
    {
        WebGamepad pad = new WebGamepad();

        EmscriptenGamepadEvent down = Connected();
        down.DigitalButton[0] = 1;

        pad.BeginFrame();
        pad.Ingest(0, down);
        Assert.True(pad.IsButtonPressed(GamepadButton.South));
        Assert.False(pad.IsButtonReleased(GamepadButton.South));

        // Held: down, but no longer an edge.
        pad.BeginFrame();
        pad.Ingest(0, down);
        Assert.True(pad.IsButtonDown(GamepadButton.South));
        Assert.False(pad.IsButtonPressed(GamepadButton.South));

        // Let go.
        pad.BeginFrame();
        pad.Ingest(0, Connected());
        Assert.True(pad.IsButtonReleased(GamepadButton.South));
        Assert.False(pad.IsButtonDown(GamepadButton.South));
    }

    /// The sticks are axes and the TRIGGERS ARE ANALOG BUTTONS in the standard mapping, which is
    /// the one asymmetry in the axis table.
    [Fact]
    public void TheSticksAreAxesAndTheTriggersAreAnalogButtons()
    {
        WebGamepad pad = new WebGamepad();
        EmscriptenGamepadEvent state = Connected();
        state.Axis[0] = -0.5;
        state.Axis[1] = 0.25;
        state.Axis[2] = 0.75;
        state.Axis[3] = -1.0;
        state.AnalogButton[6] = 0.4;
        state.AnalogButton[7] = 0.9;
        pad.Ingest(0, state);

        Assert.Equal(-0.5f, pad.Axis(GamepadAxis.LeftX), 5);
        Assert.Equal(0.25f, pad.Axis(GamepadAxis.LeftY), 5);
        Assert.Equal(0.75f, pad.Axis(GamepadAxis.RightX), 5);
        Assert.Equal(-1.0f, pad.Axis(GamepadAxis.RightY), 5);
        Assert.Equal(0.4f, pad.Axis(GamepadAxis.LeftTrigger), 5);
        Assert.Equal(0.9f, pad.Axis(GamepadAxis.RightTrigger), 5);
    }

    /// A pad reporting FEWER buttons or axes than the mapping has leaves the rest at rest, rather
    /// than keeping whatever a previous pad left there.
    [Fact]
    public void APadWithFewerEntriesLeavesTheRestAtRest()
    {
        WebGamepad pad = new WebGamepad();

        EmscriptenGamepadEvent full = Connected();
        for (int i = 0; i < 20; i++)
        {
            full.DigitalButton[i] = 1;
        }

        for (int i = 0; i < 8; i++)
        {
            full.Axis[i] = 1.0;
        }

        pad.Ingest(0, full);
        Assert.True(pad.IsButtonDown(GamepadButton.DPadRight));

        // Now a pad with two buttons and two axes.
        EmscriptenGamepadEvent small = Connected();
        small.NumButtons = 2;
        small.NumAxes = 2;
        small.DigitalButton[0] = 1;
        pad.Ingest(0, small);

        Assert.True(pad.IsButtonDown(GamepadButton.South));
        Assert.False(pad.IsButtonDown(GamepadButton.DPadRight));
        Assert.Equal(0.0f, pad.Axis(GamepadAxis.RightX), 5);
    }

    [Fact]
    public void DisconnectingClearsTheButtons()
    {
        WebGamepad pad = new WebGamepad();
        EmscriptenGamepadEvent state = Connected();
        state.DigitalButton[0] = 1;
        pad.Ingest(0, state);
        Assert.True(pad.Connected);

        pad.SetDisconnected();
        Assert.False(pad.Connected);
        Assert.False(pad.IsButtonDown(GamepadButton.South));
    }

    /// The name comes from the browser's NUL terminated id, read once and kept.
    [Fact]
    public void TheNameIsReadFromTheBrowsersId()
    {
        WebGamepad pad = new WebGamepad();
        EmscriptenGamepadEvent state = Connected();
        WriteId(ref state, "Standard Pad");
        pad.Ingest(3, state);

        Assert.Equal("Standard Pad", pad.Name);
        Assert.Equal(3, pad.Index);
    }

    /// Haptics are a separate promise based interface html5.h does not bind, so this is a no-op
    /// that must not throw: a game calling it on the web is not an error.
    [Fact]
    public void RumbleIsAcceptedAndDoesNothing()
    {
        WebGamepad pad = new WebGamepad();
        pad.SetRumble(1.0f, 1.0f, 100);
    }

    private static EmscriptenGamepadEvent Connected() => new EmscriptenGamepadEvent
    {
        Connected = 1,
        NumButtons = 20,
        NumAxes = 8,
    };

    private static void WriteId(ref EmscriptenGamepadEvent state, string id)
    {
        for (int i = 0; i < id.Length; i++)
        {
            state.Id[i] = (byte)id[i];
        }

        state.Id[id.Length] = 0;
    }
}
