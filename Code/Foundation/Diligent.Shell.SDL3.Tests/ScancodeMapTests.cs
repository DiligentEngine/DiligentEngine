namespace Diligent.Shell.SDL3.Tests;

using System;
using global::SDL3;
using Xunit;

/// The scancode table.
///
/// A case for exactly this because KP_ENTER was once silently Unknown: a key that maps
/// to nothing produces no error, it just never does anything, and that is only ever found
/// by someone pressing it. Checked through the real pump, so the mapping and the fold
/// into the snapshot are both covered.
[Collection("Shell")]
public class ScancodeMapTests
{
    private static void RoundTrip(ShellFixture fixture, SDL_Scancode scancode,
        KeyCode expected)
    {
        fixture.PushKey(scancode, true);
        fixture.Shell.ProcessEvents();
        Assert.True(fixture.Shell.Input.Keyboard.IsKeyDown(expected),
            $"{scancode} did not reach {expected}");

        fixture.PushKey(scancode, false);
        fixture.Shell.ProcessEvents();
        Assert.False(fixture.Shell.Input.Keyboard.IsKeyDown(expected));
    }

    /// The keypad and the high function keys, which are the ones a table written by hand
    /// tends to miss.
    [Fact]
    public void TheAwkwardScancodesMap()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_KP_ENTER, KeyCode.KeypadEnter);
        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_KP_0, KeyCode.Keypad0);
        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_KP_5, KeyCode.Keypad5);
        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_KP_PLUS, KeyCode.KeypadPlus);
        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_F13, KeyCode.F13);
        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_GRAVE, KeyCode.Grave);
        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_PRINTSCREEN, KeyCode.PrintScreen);

        // What SDL reports for a phone's back button.
        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_AC_BACK, KeyCode.Back);
    }

    /// The contiguous ranges, at both ends: an off by one shows at an edge and nowhere else.
    [Fact]
    public void TheRangesMapAtBothEnds()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_A, KeyCode.A);
        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_Z, KeyCode.Z);

        // SDL runs the digit row 1..9 then 0, and so does KeyCode, so zero is the one that
        // is not simply an offset.
        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_1, KeyCode.Num1);
        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_9, KeyCode.Num9);
        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_0, KeyCode.Num0);

        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_F1, KeyCode.F1);
        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_F12, KeyCode.F12);
        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_KP_1, KeyCode.Keypad1);
        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_KP_9, KeyCode.Keypad9);
    }

    /// Left and right stay APART: a shortcut that means right alt cannot be told from one
    /// that means left once they are merged.
    [Fact]
    public void ModifierKeysKeepTheirSide()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_LSHIFT, KeyCode.LeftShift);
        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_RSHIFT, KeyCode.RightShift);
        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_LCTRL, KeyCode.LeftCtrl);
        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_RALT, KeyCode.RightAlt);
        RoundTrip(fixture, SDL_Scancode.SDL_SCANCODE_LGUI, KeyCode.LeftGui);
    }

    /// A scancode the shell does not name folds to Unknown rather than onto a real key,
    /// which would fire the wrong action.
    [Fact]
    public void AnUnnamedScancodeIsUnknownAndNotSomeoneElse()
    {
        using ShellFixture fixture = new ShellFixture();
        if (!fixture.Usable)
        {
            return;
        }

        fixture.PushKey(SDL_Scancode.SDL_SCANCODE_LANG5, true);
        fixture.Shell.ProcessEvents();

        // It reaches the STREAM, so a consumer working in scancodes is not cut off.
        bool inStream = false;
        foreach (InputEvent e in fixture.Shell.Input.Events)
        {
            if ((e.Kind == InputEventKind.KeyDown) && (e.Key == KeyCode.Unknown))
            {
                inStream = true;
            }
        }

        Assert.True(inStream);

        // But nothing in the snapshot went down with it.
        for (int i = 1; i < (int)KeyCode.Count; i++)
        {
            Assert.False(fixture.Shell.Input.Keyboard.IsKeyDown((KeyCode)i),
                $"an unnamed scancode pressed {(KeyCode)i}");
        }
    }
}
