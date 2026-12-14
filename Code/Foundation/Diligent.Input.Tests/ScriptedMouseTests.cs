using System;
using Diligent.Shell;
using Xunit;

namespace Diligent.Input.Tests;

/// The scripted mouse keeps the frame's steps as a device does: in order, each where it happened.
public class ScriptedMouseTests
{
    private static ScriptedInput MouseEntry(ScriptedInputKind kind, float x, float y, bool down)
    {
        ScriptedInput input = new ScriptedInput();
        input.Kind = kind;
        input.Button = MouseButton.Left;
        input.X = x;
        input.Y = y;
        input.Down = down;
        return input;
    }

    [Fact]
    public void TheScriptedMouseKeepsTheFramesStepsInOrderAndALetGoFrameItsRelease()
    {
        ScriptedInputSource source = new ScriptedInputSource();
        ScriptedInput shift = new ScriptedInput();
        shift.Kind = ScriptedInputKind.Key;
        shift.Key = KeyCode.LeftShift;
        shift.Down = true;
        Assert.True(source.Add(shift));
        Assert.True(source.Add(MouseEntry(ScriptedInputKind.MouseMove, 100.0f, 40.0f, false)));
        Assert.True(source.Add(MouseEntry(ScriptedInputKind.MouseButton, 0.0f, 0.0f, true)));

        source.Advance(0.0);
        ReadOnlySpan<MouseStep> steps = source.Mouse!.Steps;
        Assert.Equal(2, steps.Length);
        Assert.Equal(MouseStepKind.Move, steps[0].Kind);
        Assert.Equal(MouseStepKind.Down, steps[1].Kind);
        Assert.Equal(MouseButton.Left, steps[1].Button);
        Assert.True((steps[1].At.X == 100.0f) && (steps[1].At.Y == 40.0f));
        // The keys held as it went down.
        Assert.Equal(KeyModifiers.LeftShift, steps[1].Modifiers);

        // Released as a frame of its own: its steps are the release alone.
        source.ReleaseAll();
        ReadOnlySpan<MouseStep> released = source.Mouse.Steps;
        Assert.Equal(1, released.Length);
        Assert.Equal(MouseStepKind.Up, released[0].Kind);
    }
}
