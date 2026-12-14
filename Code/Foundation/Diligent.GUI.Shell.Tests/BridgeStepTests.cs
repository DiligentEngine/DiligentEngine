using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Shell.Tests;

/// A mouse whose frame the test writes out: where the pointer ended, and the steps that led there.
internal sealed class StepMouse : Diligent.Shell.IMouse
{
    public Float2 At { get; set; } = new Float2(0.0f, 0.0f);

    public List<Diligent.Shell.MouseStep> StepList { get; } = [];

    public void Move(float x, float y) => StepList.Add(new Diligent.Shell.MouseStep(
        Diligent.Shell.MouseStepKind.Move, Diligent.Shell.MouseButton.Left, new Float2(x, y)));

    public void Down(float x, float y) => StepList.Add(new Diligent.Shell.MouseStep(
        Diligent.Shell.MouseStepKind.Down, Diligent.Shell.MouseButton.Left, new Float2(x, y)));

    public void Up(float x, float y) => StepList.Add(new Diligent.Shell.MouseStep(
        Diligent.Shell.MouseStepKind.Up, Diligent.Shell.MouseButton.Left, new Float2(x, y)));

    public float X => At.X;

    public float Y => At.Y;

    public float GlobalX => At.X;

    public float GlobalY => At.Y;

    public float DeltaX => 0.0f;

    public float DeltaY => 0.0f;

    public float ScrollX => 0.0f;

    public float ScrollY => 0.0f;

    // The polled edges a frame's steps leave, which the GUI no longer reads: a release then a press
    // reads as pressed, released and held at once.
    public bool IsButtonDown(Diligent.Shell.MouseButton button) => false;

    public bool IsButtonPressed(Diligent.Shell.MouseButton button) => false;

    public bool IsButtonReleased(Diligent.Shell.MouseButton button) => false;

    public ReadOnlySpan<Diligent.Shell.MouseStep> Steps => CollectionsMarshal.AsSpan(StepList);

    public bool RelativeMode => false;

    public bool CursorVisible => true;

    public void SetRelativeMode(bool enabled)
    {
    }

    public void SetCursorVisible(bool visible)
    {
    }

    public void SetCursor(Diligent.Shell.CursorType cursor)
    {
    }

    public void SetGlobalCapture(bool enabled)
    {
    }
}

/// A button the frames click, recording what reaches it.
internal sealed class ClickBed
{
    public ClickBed()
    {
        Root = BridgeFixtures.NewScene(400.0f, 200.0f);
        Button = BridgeFixtures.NewPanel(new Float2(0.0f, 0.0f), new Float2(100.0f, 100.0f));
        Root.AddChild(Button);
        Bridge = new GuiInputBridge(Root.EventDispatcher);
        _ = Button.AddEventListener(EventType.MouseClick, e => Clicks++);
        _ = Button.AddEventListener(EventType.MouseDown, e => Seen.Add(e.Type));
        _ = Button.AddEventListener(EventType.MouseUp, e => Seen.Add(e.Type));
        _ = Button.AddEventListener(
            EventType.MouseMove, e => Moves.Add(((MouseEvent)e).Position));
    }

    public SceneRoot Root { get; }

    public Node Button { get; }

    public GuiInputBridge Bridge { get; }

    public int Clicks { get; private set; }

    /// The presses and releases, in order.
    public List<EventType> Seen { get; } = [];

    /// Where the moves over it were.
    public List<Float2> Moves { get; } = [];

    public void Frame(StepMouse mouse)
    {
        Bridge.PumpDevices(mouse, null, null);
        mouse.StepList.Clear();
    }
}

/// The bridge replays the frame's mouse steps: each click, release and move where and in the order
/// it happened, whatever the polled place and edges say.
public sealed class BridgeStepTests
{
    /// A slow frame: the button went down and up over the button, and the pointer had moved off it
    /// by the frame's end. Polled, the click landed where the pointer ended and missed.
    [Fact]
    public void AClickLandsWhereItHappenedNotWhereThePointerEndedTheFrame()
    {
        ClickBed bed = new ClickBed();
        StepMouse mouse = new StepMouse();
        mouse.Move(50.0f, 50.0f);
        mouse.Down(50.0f, 50.0f);
        mouse.Up(52.0f, 50.0f);
        mouse.Move(300.0f, 50.0f);
        mouse.At = new Float2(300.0f, 50.0f);
        bed.Frame(mouse);
        Assert.Equal(1, bed.Clicks);
    }

    [Fact]
    public void TwoClicksInOneFrameAreTwoClicks()
    {
        ClickBed bed = new ClickBed();
        StepMouse mouse = new StepMouse();
        mouse.At = new Float2(50.0f, 50.0f);
        mouse.Down(50.0f, 50.0f);
        mouse.Up(50.0f, 50.0f);
        mouse.Down(50.0f, 50.0f);
        mouse.Up(50.0f, 50.0f);
        bed.Frame(mouse);
        Assert.Equal(2, bed.Clicks);
    }

    /// Polled, a release then a press in one frame arrived as a press then a release: the GUI took
    /// the button for up while it was held, and the real release came later with no press before
    /// it.
    [Fact]
    public void AReleaseThenAPressInOneFrameArriveInThatOrderAndTheButtonStaysHeld()
    {
        ClickBed bed = new ClickBed();
        StepMouse mouse = new StepMouse();
        mouse.At = new Float2(50.0f, 50.0f);
        mouse.Down(50.0f, 50.0f);
        bed.Frame(mouse);
        mouse.Up(50.0f, 50.0f);
        mouse.Down(50.0f, 50.0f);
        bed.Frame(mouse);
        Assert.Equal(3, bed.Seen.Count);
        Assert.Equal(EventType.MouseDown, bed.Seen[0]);
        Assert.Equal(EventType.MouseUp, bed.Seen[1]);
        Assert.Equal(EventType.MouseDown, bed.Seen[2]);
        Assert.Equal(1, bed.Clicks);

        // Its release, frames later, ends the held press with a second click.
        mouse.Up(50.0f, 50.0f);
        bed.Frame(mouse);
        Assert.Equal(2, bed.Clicks);
    }

    [Fact]
    public void ADragGetsEveryPointTheFrameMovedThrough()
    {
        ClickBed bed = new ClickBed();
        StepMouse mouse = new StepMouse();
        mouse.At = new Float2(40.0f, 50.0f);
        mouse.Down(10.0f, 50.0f);
        mouse.Move(20.0f, 50.0f);
        mouse.Move(30.0f, 50.0f);
        mouse.Move(40.0f, 50.0f);
        bed.Frame(mouse);
        Assert.True(bed.Moves.Count >= 3);
        Assert.Equal(20.0f, bed.Moves[0].X);
        Assert.Equal(30.0f, bed.Moves[1].X);
        Assert.Equal(40.0f, bed.Moves[2].X);
    }
}
