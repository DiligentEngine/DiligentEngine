using System;
using System.Text;
using Diligent.Json;
using Diligent.Shell;
using Xunit;

namespace Diligent.Input.Tests;

/// A scripted timeline read from JSON, as the playtest tools take it, each wrong entry named.
public class ScriptedInputJsonTests
{
    /// What reading json says when it fails; empty when it reads.
    private static string ErrorOf(string json, double duration)
    {
        ScriptedInputSource source = new ScriptedInputSource();
        JsonValue timeline = JsonValue.Parse(json);
        StringBuilder error = new StringBuilder();
        _ = ScriptedInputJson.AddScriptedTimeline(timeline, duration, source, error);
        return error.ToString();
    }

    [Fact]
    public void ATimelineReadFromJsonAsThePlaytestToolsTakeItEachWrongEntryNamed()
    {
        ScriptedInputSource source = new ScriptedInputSource();
        JsonValue timeline = JsonValue.Parse("""
            [{"at": 0.5, "key": "leftshift"}, {"at": 0.1, "mouseMove": [320, 200]}, {"at": 0.2, "wheel": [0, 2]},
             {"at": 0.3, "mouseButton": "Left", "down": false}, {"at": 0.4, "gamepad": 1, "axis": "LeftX", "value": -0.5}]
            """);
        StringBuilder error = new StringBuilder();
        Assert.True(ScriptedInputJson.AddScriptedTimeline(timeline, 1.0, source, error),
            error.ToString());
        Assert.Equal(5, source.Count);

        source.Advance(0.25);
        Assert.True(float.Abs(source.Mouse!.X - 320.0f) < 0.001f);

        // This frame's.
        Assert.True(float.Abs(source.Mouse.ScrollY - 2.0f) < 0.001f);

        source.Advance(0.6);

        // The name in any case.
        Assert.True(source.Keyboard!.IsKeyDown(KeyCode.LeftShift));
        Assert.Equal(2, source.GamepadCount);

        Assert.StartsWith("input[0]: no key 'Nope'",
            ErrorOf("""[{"at": 0.1, "key": "Nope"}]""", 1.0), StringComparison.Ordinal);
        Assert.StartsWith("input[0]: name one of",
            ErrorOf("""[{"at": 0.1}, {"at": 2.0, "key": "A"}]""", 5.0),
            StringComparison.Ordinal);
        Assert.Contains("after the run's end",
            ErrorOf("""[{"at": 2.0, "key": "A"}]""", 1.0), StringComparison.Ordinal);
        Assert.Equal("input[0]: `wheel` takes [x, y]",
            ErrorOf("""[{"at": 0.1, "wheel": [1]}]""", 1.0));
        Assert.Equal("`input` takes an array of timeline entries",
            ErrorOf("""{"at": 0}""", 1.0));
    }

    /// A `text` entry types into the focused field: TextInput events in that frame, a long text
    /// split between whole characters, as a platform's text input splits one; no key is pressed.
    [Fact]
    public void TextIsTypedAsTextInputSplitBetweenWholeCharacters()
    {
        string longName = new string('\u00e9', 40); // 80 bytes: more than one event holds
        ScriptedInputSource source = new ScriptedInputSource();
        JsonValue timeline = JsonValue.Parse(
            "[{\"at\": 0.1, \"text\": \"Ann\"}, {\"at\": 0.2, \"text\": \"" + longName + "\"}]");
        StringBuilder error = new StringBuilder();
        Assert.True(ScriptedInputJson.AddScriptedTimeline(timeline, 1.0, source, error),
            error.ToString());

        source.Advance(0.15);
        Assert.Equal("Ann", TypedText(source));
        Assert.False(source.Keyboard!.IsKeyDown(KeyCode.A));

        source.Advance(0.25);
        Assert.True(TextEvents(source) > 1);
        Assert.Equal(longName, TypedText(source));

        Assert.Equal("input[0]: `text` takes the text to type",
            ErrorOf("""[{"at": 0.1, "text": ""}]""", 1.0));
    }

    private static int TextEvents(ScriptedInputSource source)
    {
        int count = 0;
        foreach (InputEvent e in source.Events)
        {
            count += (e.Kind == InputEventKind.TextInput) ? 1 : 0;
        }

        return count;
    }

    private static string TypedText(ScriptedInputSource source)
    {
        StringBuilder typed = new StringBuilder();
        foreach (InputEvent e in source.Events)
        {
            if (e.Kind == InputEventKind.TextInput)
            {
                ReadOnlySpan<byte> bytes = e.Text;
                int end = bytes.IndexOf((byte)0);
                _ = typed.Append(Encoding.UTF8.GetString((end >= 0) ? bytes[..end] : bytes));
            }
        }

        return typed.ToString();
    }
}
