using System.Collections.Generic;
using Diligent.Core;
using Xunit;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.Tests;

/// What a gesture event said, kept past its dispatch.
internal struct GestureSeen
{
    public GestureSeen()
    {
    }

    public GestureSeen(GestureEvent e)
    {
        Scale = e.Scale;
        Rotation = e.Rotation;
        Translation = e.Translation;
        ScaleDelta = e.ScaleDelta;
    }

    public float Scale { get; set; } = 1.0f;

    public float Rotation { get; set; }

    public Float2 Translation { get; set; }

    public float ScaleDelta { get; set; } = 1.0f;
}

/// A root 400 by 400 with a pad at (50, 50), 300 by 300, of the touch actions given, and what the
/// pad heard.
internal sealed class GestureBed
{
    public GestureBed(byte touchActions)
    {
        Root = SceneFixtures.NewScene(400.0f, 400.0f);
        Pad = new UIWidget
        {
            Position = new Float2(50.0f, 50.0f),
            Size = new Float2(300.0f, 300.0f),
            TouchActions = touchActions,
        };

        Root.AddChild(Pad);
        EventType[] types =
        [
            EventType.GestureStart, EventType.GestureChange, EventType.GestureEnd,
            EventType.GestureCancel, EventType.PointerCancel, EventType.MouseClick,
        ];

        foreach (EventType type in types)
        {
            _ = Pad.AddEventListener(type, e =>
            {
                Seen.Add(Events.EventTypeName(e.Type));
                if (e.Type == EventType.GestureChange)
                {
                    Changes.Add(new GestureSeen((GestureEvent)e));
                }

                if ((e.Type == EventType.GestureEnd) || (e.Type == EventType.GestureCancel)
                    || (e.Type == EventType.GestureChange))
                {
                    Last = new GestureSeen((GestureEvent)e);
                }
            });
        }

        _ = Root.UpdateLayout();
    }

    public SceneRoot Root { get; }

    public UIWidget Pad { get; }

    public List<string> Seen { get; } = [];

    public List<GestureSeen> Changes { get; } = [];

    public GestureSeen Last { get; set; } = new GestureSeen();

    public EventDispatcher D => Root.EventDispatcher;

    public bool Saw(string name) => Seen.Contains(name);
}

/// Gestures: two fingers over a node whose touch-action leaves pinch-zoom out pinch, turn and pan
/// it as one; over a node that leaves it to the GUI, a second finger does nothing.
///
/// ALL SIX CASES OF THE BEEF SUITE.
public class GestureTests
{
    private static bool Near(float a, float b, float epsilon) =>
        CoreMath.Abs(a - b) < epsilon * (1.0f + CoreMath.Max(CoreMath.Abs(a), CoreMath.Abs(b)));

    [Fact]
    public void TwoFingersOverANodeThatKeepsPinchZoomPinchTurnAndPanItAsOne()
    {
        // pinch-zoom left out: two fingers are the node's.
        GestureBed bed = new GestureBed(Events.TouchPanX | Events.TouchPanY);
        EventDispatcher d = bed.D;
        _ = d.InjectTouchDown(1, new Float2(150.0f, 200.0f));
        Assert.True(d.InjectTouchDown(2, new Float2(250.0f, 200.0f)));
        Assert.True(d.IsGesturing);
        Assert.True(bed.Seen.Count >= 2);

        // The first finger's press: a gesture, not a tap.
        Assert.True(bed.Saw("pointercancel"));
        Assert.Equal("gesturestart", bed.Seen[^1]);

        // Spread from 100 apart to 200: twice the scale, about the same middle.
        _ = d.InjectTouchMove(1, new Float2(100.0f, 200.0f));
        _ = d.InjectTouchMove(2, new Float2(300.0f, 200.0f));
        Assert.True(NodeFixtures.Near(bed.Last.Scale, 2.0f));
        Assert.True(NodeFixtures.Near(bed.Last.Translation.X, 0.0f));

        // The deltas multiply up to the total.
        float product = 1.0f;
        foreach (GestureSeen e in bed.Changes)
        {
            product *= e.ScaleDelta;
        }

        Assert.True(NodeFixtures.Near(product, 2.0f));

        // Turned a quarter, clockwise (y runs down): the second finger below the middle.
        _ = d.InjectTouchMove(1, new Float2(200.0f, 100.0f));
        _ = d.InjectTouchMove(2, new Float2(200.0f, 300.0f));
        Assert.True(Near(bed.Last.Rotation, CoreMath.Pi * 0.5f, 0.01f));
        Assert.True(NodeFixtures.Near(bed.Last.Scale, 2.0f));

        _ = d.InjectTouchUp(2, new Float2(200.0f, 300.0f));
        Assert.False(d.IsGesturing);
        Assert.Equal("gestureend", bed.Seen[^1]);
        Assert.True(Near(bed.Last.Rotation, CoreMath.Pi * 0.5f, 0.01f));
        _ = d.InjectTouchUp(1, new Float2(200.0f, 100.0f));
        Assert.False(bed.Saw("click"));
    }

    [Fact]
    public void ATwoFingerPansTranslationIsInTheGUIsUnitsAtAnyScaleAndAnyTurnOfTheNode()
    {
        GestureBed bed = new GestureBed(0);

        // Device pixels twice the root's units.
        bed.Root.DisplayScale = 2.0f;
        _ = bed.Root.UpdateLayout();
        EventDispatcher d = bed.D;
        _ = d.InjectTouchDown(1, new Float2(300.0f, 300.0f));
        _ = d.InjectTouchDown(2, new Float2(400.0f, 300.0f));
        _ = d.InjectTouchMove(1, new Float2(340.0f, 260.0f));
        _ = d.InjectTouchMove(2, new Float2(440.0f, 260.0f));

        // 40 device pixels: 20 units.
        Assert.True(NodeFixtures.Near(bed.Last.Translation.X, 20.0f));
        Assert.True(NodeFixtures.Near(bed.Last.Translation.Y, -20.0f));
        Assert.True(NodeFixtures.Near(bed.Last.Scale, 1.0f));
        _ = d.InjectTouchUp(2, new Float2(440.0f, 260.0f));
        _ = d.InjectTouchUp(1, new Float2(340.0f, 260.0f));

        // Turned a quarter by its last gesture, as a viewer turns its picture: a move across is
        // still across. About its middle: still under the fingers.
        bed.Pad.RotationOrigin = new Float2(150.0f, 150.0f);
        bed.Pad.Rotation = CoreMath.Pi * 0.5f;
        _ = bed.Root.UpdateLayout();
        _ = d.InjectTouchDown(1, new Float2(300.0f, 300.0f));
        _ = d.InjectTouchDown(2, new Float2(400.0f, 300.0f));
        Assert.True(d.IsGesturing);
        _ = d.InjectTouchMove(1, new Float2(340.0f, 300.0f));
        _ = d.InjectTouchMove(2, new Float2(440.0f, 300.0f));
        Assert.True(NodeFixtures.Near(bed.Last.Translation.X, 20.0f));
        Assert.True(Near(bed.Last.Translation.Y, 0.0f, 0.001f));
    }

    [Fact]
    public void OverANodeThatLeavesPinchZoomToTheGUIASecondFingerDoesNothing()
    {
        GestureBed bed = new GestureBed(Events.TouchAuto);
        EventDispatcher d = bed.D;
        _ = d.InjectTouchDown(1, new Float2(150.0f, 200.0f));
        Assert.False(d.InjectTouchDown(2, new Float2(250.0f, 200.0f)));
        Assert.False(d.IsGesturing);
        _ = d.InjectTouchUp(2, new Float2(250.0f, 200.0f));
        _ = d.InjectTouchUp(1, new Float2(150.0f, 200.0f));

        // The first finger still taps.
        Assert.True(bed.Saw("click"));
        Assert.False(bed.Saw("gesturestart"));
    }

    [Fact]
    public void OneCancelledOrWhoseNodeLeavesTheTreeEndsAsCancelled()
    {
        {
            GestureBed bed = new GestureBed(0);
            EventDispatcher d = bed.D;
            _ = d.InjectTouchDown(1, new Float2(150.0f, 200.0f));
            _ = d.InjectTouchDown(2, new Float2(250.0f, 200.0f));

            // The platform took a finger back.
            d.CancelGesture();
            Assert.False(d.IsGesturing);
            Assert.Equal("gesturecancel", bed.Seen[^1]);
        }

        {
            GestureBed bed = new GestureBed(0);
            EventDispatcher d = bed.D;
            _ = d.InjectTouchDown(1, new Float2(150.0f, 200.0f));
            _ = d.InjectTouchDown(2, new Float2(250.0f, 200.0f));
            bed.Pad.RemoveFromParent();
            int before = bed.Seen.Count;
            _ = d.InjectTouchMove(1, new Float2(140.0f, 200.0f));
            Assert.False(d.IsGesturing);

            // Gone: it hears nothing more.
            Assert.Equal(before, bed.Seen.Count);
        }
    }

    [Fact]
    public void TouchActionFromASheetAListOfItsKeywordsNarrowedByEveryAncestor()
    {
        SceneRoot root = SceneFixtures.NewScene();
        UIWidget outer = new UIWidget();
        outer.AddClass("outer");
        UIWidget inner = new UIWidget();
        inner.AddClass("inner");
        UIWidget plain = new UIWidget();
        root.AddChild(outer);
        outer.AddChild(inner);
        outer.AddChild(plain);
        StyleManager styles = new StyleManager();
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            ".outer { touch-action: pan-y pinch-zoom; } .inner { touch-action: pan-x pan-y; }",
            sheet);

        styles.StyleSheet = sheet;
        styles.ApplyTree(root);
        Assert.Equal(Events.TouchPanY | Events.TouchPinchZoom, outer.TouchActions);
        Assert.Equal(Events.TouchPanX | Events.TouchPanY, inner.TouchActions);

        // The outer keeps pan-x, the inner pinch-zoom.
        Assert.Equal(Events.TouchPanY, inner.EffectiveTouchActions);

        // Not inherited.
        Assert.Equal(Events.TouchAuto, plain.TouchActions);
        Assert.Equal(Events.TouchPanY | Events.TouchPinchZoom, plain.EffectiveTouchActions);

        StyleSheet none = new StyleSheet();
        CSSParser.Parse(
            ".outer { touch-action: none; } .inner { touch-action: pan-x sideways; }", none);

        styles.StyleSheet = none;
        styles.ApplyTree(root);
        Assert.Equal(0, outer.TouchActions);

        // A word it does not know: the declaration dropped.
        Assert.Equal(Events.TouchAuto, inner.TouchActions);
        StyleSheet manipulation = new StyleSheet();
        CSSParser.Parse(".outer { touch-action: manipulation; }", manipulation);
        styles.StyleSheet = manipulation;
        styles.ApplyTree(root);
        Assert.Equal(Events.TouchAuto, outer.TouchActions);
    }

    [Fact]
    public void AFingerMovingAlongAnAxisItsNodeKeepsDoesNotPanAndGoesOnAsThePointer()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        Panel view = new Panel
        {
            Size = new Float2(200.0f, 200.0f),
        };

        view.EditLayoutStyle(s => s.OverflowY = Overflow.Scroll);
        root.AddChild(view);

        // A horizontal drag of its own: pans up and down only.
        UIWidget slider = new UIWidget
        {
            Size = new Float2(200.0f, 600.0f),
            TouchActions = Events.TouchPanY,
        };

        view.AddChild(slider);
        _ = root.UpdateLayout();
        int moves = 0;
        _ = slider.AddEventListener(EventType.MouseMove, e => ++moves);
        EventDispatcher d = root.EventDispatcher;

        _ = d.InjectTouchDown(1, new Float2(50.0f, 100.0f));

        // Across, which it keeps.
        _ = d.InjectTouchMove(1, new Float2(80.0f, 102.0f));
        Assert.False(d.IsPanning);

        // The node's own drag.
        Assert.True(moves >= 1);
        _ = d.InjectTouchUp(1, new Float2(80.0f, 102.0f));

        _ = d.InjectTouchDown(1, new Float2(50.0f, 150.0f));

        // Up and down, which it leaves to the GUI.
        _ = d.InjectTouchMove(1, new Float2(50.0f, 100.0f));
        Assert.True(d.IsPanning);
        Assert.True(view.ScrollOffset.Y > 0.0f);
        _ = d.InjectTouchUp(1, new Float2(50.0f, 100.0f));
    }
}
