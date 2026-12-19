using System;
using System.Globalization;
using System.Text;
using Diligent.Json;
using Diligent.Shell;

namespace Diligent.Input;

/// A scripted input timeline read from JSON, as the playtest tools take one: each entry
/// `{at, key, down}`, `{at, mouseButton, down}`, `{at, mouseMove: [x, y]}`, `{at, wheel: [x, y]}`,
/// `{at, gamepad, button, down}`, `{at, gamepad, axis, value}` or `{at, text}`, the names the enums' case names
/// in any case. One reader, so the tools take the same timeline and say the same of a wrong one.
public static class ScriptedInputJson
{
    /// One timeline entry; false with the error, which names it as `input[index]`, appended.
    public static bool ParseScriptedInput(JsonValue? entry, int i, out ScriptedInput outInput,
        StringBuilder outError)
    {
        ArgumentNullException.ThrowIfNull(outError);

        outInput = default;
        if ((entry == null) || !entry.IsObject)
        {
            _ = outError.Append(CultureInfo.InvariantCulture, $"input[{i}]: an object");
            return false;
        }

        JsonValue? at = entry.Get("at");
        if ((at == null) || !at.IsNumber || (at.AsNumber() < 0))
        {
            _ = outError.Append(CultureInfo.InvariantCulture,
                $"input[{i}]: `at` takes run seconds from 0");
            return false;
        }

        outInput.At = at.AsNumber();
        JsonValue? downArg = entry.Get("down");
        outInput.Down = (downArg == null) || downArg.AsBool(true);
        JsonValue? gamepadArg = entry.Get("gamepad");
        outInput.Gamepad = ((gamepadArg != null) && gamepadArg.IsNumber)
            ? (int)gamepadArg.AsInt() : 0;

        JsonValue? key = entry.Get("key");
        if (key != null)
        {
            outInput.Kind = ScriptedInputKind.Key;
            if (!ScriptedInputSource.ParseKey(key.AsString(), out KeyCode parsedKey))
            {
                _ = outError.Append(CultureInfo.InvariantCulture,
                    $"input[{i}]: no key '{key.AsString()}' (KeyCode names: A to Z, Num0 to Num9, F1 to F24, Space, Return, Escape, Tab, Left, Right, Up, Down, LeftShift, LeftCtrl, LeftAlt, ...)");
                return false;
            }

            outInput.Key = parsedKey;
            return true;
        }

        JsonValue? mouseButton = entry.Get("mouseButton");
        if (mouseButton != null)
        {
            outInput.Kind = ScriptedInputKind.MouseButton;
            if (!ScriptedInputSource.ParseMouseButton(mouseButton.AsString(),
                out MouseButton parsedButton))
            {
                _ = outError.Append(CultureInfo.InvariantCulture,
                    $"input[{i}]: no mouse button '{mouseButton.AsString()}' (Left, Middle, Right, X1, X2)");
                return false;
            }

            outInput.Button = parsedButton;
            return true;
        }

        JsonValue? move = entry.Get("mouseMove");
        if (move != null)
        {
            outInput.Kind = ScriptedInputKind.MouseMove;
            bool ok = ReadPair(move, i, "mouseMove", out float x, out float y, outError);
            outInput.X = x;
            outInput.Y = y;
            return ok;
        }

        JsonValue? wheel = entry.Get("wheel");
        if (wheel != null)
        {
            outInput.Kind = ScriptedInputKind.MouseWheel;
            bool ok = ReadPair(wheel, i, "wheel", out float x, out float y, outError);
            outInput.X = x;
            outInput.Y = y;
            return ok;
        }

        JsonValue? button = entry.Get("button");
        if (button != null)
        {
            outInput.Kind = ScriptedInputKind.PadButton;
            if (!ScriptedInputSource.ParsePadButton(button.AsString(),
                out GamepadButton parsedPadButton))
            {
                _ = outError.Append(CultureInfo.InvariantCulture,
                    $"input[{i}]: no gamepad button '{button.AsString()}' (South, East, West, North, LeftShoulder, RightShoulder, DPadUp, DPadDown, DPadLeft, DPadRight, Start, Back, ...)");
                return false;
            }

            outInput.PadButton = parsedPadButton;
            return true;
        }

        JsonValue? axis = entry.Get("axis");
        if (axis != null)
        {
            outInput.Kind = ScriptedInputKind.PadAxis;
            if (!ScriptedInputSource.ParsePadAxis(axis.AsString(), out GamepadAxis parsedAxis))
            {
                _ = outError.Append(CultureInfo.InvariantCulture,
                    $"input[{i}]: no gamepad axis '{axis.AsString()}' (LeftX, LeftY, RightX, RightY, LeftTrigger, RightTrigger)");
                return false;
            }

            outInput.PadAxis = parsedAxis;

            JsonValue? value = entry.Get("value");
            if ((value == null) || !value.IsNumber || (value.AsNumber() < -1)
                || (value.AsNumber() > 1))
            {
                _ = outError.Append(CultureInfo.InvariantCulture,
                    $"input[{i}]: an axis takes `value` from -1 to 1");
                return false;
            }

            outInput.Value = (float)value.AsNumber();
            return true;
        }

        JsonValue? text = entry.Get("text");
        if (text != null)
        {
            if (!text.IsString || (text.AsString().Length == 0))
            {
                _ = outError.Append(CultureInfo.InvariantCulture,
                    $"input[{i}]: `text` takes the text to type");
                return false;
            }

            outInput.Kind = ScriptedInputKind.Text;
            outInput.Text = text.AsString();
            return true;
        }

        _ = outError.Append(CultureInfo.InvariantCulture,
            $"input[{i}]: name one of `key`, `mouseButton`, `mouseMove`, `wheel`, `button`, `axis` or `text`");
        return false;
    }

    /// Every entry of timeline (a JSON array) into source, none after duration seconds; false with
    /// the first wrong entry's error appended, nothing added past it.
    public static bool AddScriptedTimeline(JsonValue? timeline, double duration,
        ScriptedInputSource source, StringBuilder outError)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(outError);

        if ((timeline == null) || !timeline.IsArray)
        {
            _ = outError.Append("`input` takes an array of timeline entries");
            return false;
        }

        for (int i = 0; i < timeline.Count; i++)
        {
            if (!ParseScriptedInput(timeline.At(i), i, out ScriptedInput entry, outError))
            {
                return false;
            }

            if (entry.At > duration)
            {
                _ = outError.Append(CultureInfo.InvariantCulture,
                    $"input[{i}]: `at` {entry.At} is after the run's end ({duration})");
                return false;
            }

            if (!source.Add(entry))
            {
                _ = outError.Append(CultureInfo.InvariantCulture,
                    $"input[{i}]: `gamepad` takes 0 to {ScriptedInputSource.MaxGamepads - 1}");
                return false;
            }
        }

        return true;
    }

    private static bool ReadPair(JsonValue value, int i, string name, out float outX,
        out float outY, StringBuilder outError)
    {
        outX = 0;
        outY = 0;
        if (!value.IsArray || (value.Count != 2) || (value.At(0) is not JsonValue first)
            || !first.IsNumber || (value.At(1) is not JsonValue second) || !second.IsNumber)
        {
            _ = outError.Append(CultureInfo.InvariantCulture,
                $"input[{i}]: `{name}` takes [x, y]");
            return false;
        }

        outX = (float)first.AsNumber();
        outY = (float)second.AsNumber();
        return true;
    }
}
