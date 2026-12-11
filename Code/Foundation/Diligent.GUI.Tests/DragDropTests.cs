using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// Drag and drop: a press past the threshold offers the drag up from the pressed node, a node owning
/// its press ending the walk; every move, modifier change and requery asks the node under the
/// pointer and up its ancestors what a drop would do (an effect, a reason, a place); the cursor, the
/// preview (a DragPreview, Node's default) and a hint show it; a release drops, Escape, a right
/// press or the source leaving cancels; the source is told how it ended; a finger drags after a long
/// press; a source may follow the drag itself, with no preview. Across roots of one GUI, where a
/// host tells where they are: a drag goes on over another root, its targets asked there, and one let
/// go over none ends outside, where on the screen said; a root gone mid-drag is forgotten.
///
/// ALL TWENTY EIGHT CASES OF THE BEEF SUITE. Where the Beef dropped a reference to make a root or a
/// target go away mid-drag, this port takes it out of its tree instead, which is the event the
/// dispatcher actually listens for.
public class DragDropTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    /// A box at a place of its own in `root`, which holds it.
    private static Panel Box(Node root, float x, float y, float w, float h)
    {
        Panel panel = new Panel();
        panel.EditLayoutStyle(s =>
        {
            s.Placement = Position.Absolute;
            s.Left = LayoutLength.Px(x);
            s.Top = LayoutLength.Px(y);
            s.Width = LayoutLength.Px(w);
            s.Height = LayoutLength.Px(h);
        });

        root.AddChild(panel);
        return panel;
    }

    /// A root holding a source that drags a card and a target beside it.
    private sealed class Scene
    {
        public Scene()
        {
            Root = SceneFixtures.NewScene(400.0f, 300.0f);
            Source = Box(Root, 10.0f, 10.0f, 80.0f, 40.0f);
            Target = Box(Root, 200.0f, 10.0f, 100.0f, 100.0f);
            Source.SetDragSource(request =>
            {
                request.Payload.Type = "card";
                request.Payload.Value = "ace";
                request.Payload.Label = "Ace of spades";
                return true;
            });

            Source.SetOnDragEnd(result =>
            {
                Ended = result;
                Ends++;
            });

            _ = Root.UpdateLayout();
        }

        public SceneRoot Root { get; }

        public Panel Source { get; }

        public Panel Target { get; }

        public DragResult Ended { get; set; }

        public int Ends { get; set; }

        public EventDispatcher D => Root.EventDispatcher;

        /// Presses the source and moves `to`, in steps.
        public void DragTo(Float2 to, uint modifiers = 0)
        {
            _ = D.InjectMouseDown(new Float2(30.0f, 30.0f), MouseButton.Left);
            _ = D.InjectMouseMove(new Float2(40.0f, 30.0f), modifiers);
            _ = D.InjectMouseMove(to, modifiers);
        }
    }

    [Fact]
    public void APressStartsADragOnlyPastTheThresholdAndThePressIsCancelledNoClick()
    {
        Scene s = new Scene();
        int clicks = 0;
        _ = s.Source.AddEventListener(EventType.MouseClick, _ => clicks++);
        bool started = false;
        _ = s.Source.AddEventListener(EventType.DragStart, _ => started = true);
        _ = s.D.InjectMouseDown(new Float2(30.0f, 30.0f), MouseButton.Left);

        // 4 px: short of the 6.
        _ = s.D.InjectMouseMove(new Float2(33.0f, 31.0f));
        Assert.False(s.D.IsDragging);
        _ = s.D.InjectMouseMove(new Float2(38.0f, 31.0f));
        Assert.True(s.D.IsDragging);
        Assert.True(started);
        Assert.Same(s.Source, s.D.DragSource);

        // `:drag-source`.
        Assert.True(s.Source.IsDragSource);
        Assert.Equal("card", s.D.DragPayload.Type);
        _ = s.D.InjectMouseUp(new Float2(38.0f, 31.0f), MouseButton.Left);
        Assert.False(s.D.IsDragging);
        Assert.Equal(0, clicks);
        Assert.Equal(1, s.Ends);

        // Dropped where nothing takes it.
        Assert.Equal(DropEffect.None, s.Ended.Effect);
        Assert.False(s.Source.IsDragSource);

        // A press too short to drag still clicks.
        _ = s.D.InjectMouseDown(new Float2(30.0f, 30.0f), MouseButton.Left);
        _ = s.D.InjectMouseUp(new Float2(31.0f, 30.0f), MouseButton.Left);
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void TheDragIsOfferedUpFromThePressedNodeOneOwningItsPressEndsTheWalk()
    {
        Scene s = new Scene();

        // A plain child of the source: the source above it gives the drag.
        Panel child = new Panel();
        child.EditLayoutStyle(st =>
        {
            st.Width = LayoutLength.Px(20.0f);
            st.Height = LayoutLength.Px(20.0f);
        });

        s.Source.AddChild(child);
        _ = s.Root.UpdateLayout();
        Rect c = child.ScreenBounds;
        Float2 at = new Float2(c.X + 5.0f, c.Y + 5.0f);
        _ = s.D.InjectMouseDown(at, MouseButton.Left);
        _ = s.D.InjectMouseMove(new Float2(at.X + 20.0f, at.Y));
        Assert.True(s.D.IsDragging);
        Assert.Same(s.Source, s.D.DragSource);
        s.D.CancelDrag();
        _ = s.D.InjectMouseUp(at, MouseButton.Left);

        // A slider inside the source owns its press: no drag, the slider moves instead.
        child.RemoveFromParent();
        Slider slider = new Slider();
        slider.EditLayoutStyle(st =>
        {
            st.Width = LayoutLength.Px(70.0f);
            st.Height = LayoutLength.Px(20.0f);
        });

        s.Source.AddChild(slider);
        _ = s.Root.UpdateLayout();
        Rect sl = slider.ScreenBounds;
        _ = s.D.InjectMouseDown(new Float2(sl.X + 10.0f, sl.Y + 10.0f), MouseButton.Left);
        _ = s.D.InjectMouseMove(new Float2(sl.X + 50.0f, sl.Y + 10.0f));
        Assert.False(s.D.IsDragging);
        Assert.True(slider.Value > 0.0);
        _ = s.D.InjectMouseUp(new Float2(sl.X + 50.0f, sl.Y + 10.0f), MouseButton.Left);
    }

    [Fact]
    public void EachMoveAsksTheNodeUnderThePointerAndUpItsAncestorsTheFirstThatTakesItIsTheTarget()
    {
        Scene s = new Scene();

        // Over the target, not its child.
        Panel inner = Box(s.Root, 220.0f, 30.0f, 40.0f, 40.0f);
        s.Root.RemoveChild(inner);
        s.Target.AddChild(inner);
        _ = s.Root.UpdateLayout();
        s.Target.DropTypes = "card chip";
        int enters = 0;
        int leaves = 0;
        int overs = 0;
        _ = s.Target.AddEventListener(EventType.DragEnter, _ => enters++);
        _ = s.Target.AddEventListener(EventType.DragLeave, _ => leaves++);
        _ = s.Target.AddEventListener(EventType.DragOver, _ => overs++);

        // Over nothing that takes it.
        s.DragTo(new Float2(100.0f, 200.0f));
        Assert.Null(s.D.DropTarget);
        Assert.Equal(DropEffect.None, s.D.DropEffect);
        Assert.Equal(Cursor.NoDrop, s.D.Cursor);

        // Over the inner box, inside the target: the target (its ancestor) takes it.
        Rect area = inner.ScreenBounds;
        _ = s.D.InjectMouseMove(new Float2(area.X + 10.0f, area.Y + 10.0f));
        Assert.Same(s.Target, s.D.DropTarget);

        // `:drop-target`.
        Assert.True(s.Target.IsDropTarget);
        Assert.Equal(1, enters);
        Assert.Equal(1, overs);
        Assert.Equal(DropEffect.Move, s.D.DropEffect);
        Assert.Equal(Cursor.Move, s.D.Cursor);
        _ = s.D.InjectMouseMove(new Float2(area.X + 12.0f, area.Y + 10.0f));
        Assert.Equal(2, overs);
        Assert.Equal(1, enters);

        // Off it: left.
        _ = s.D.InjectMouseMove(new Float2(100.0f, 200.0f));
        Assert.Equal(1, leaves);
        Assert.False(s.Target.IsDropTarget);
        _ = s.D.InjectMouseUp(new Float2(100.0f, 200.0f), MouseButton.Left);
    }

    [Fact]
    public void TheModifiersChooseTheEffectAmongThoseTheSourceAllowsAskedAgainAsTheyChange()
    {
        Scene s = new Scene();
        s.Target.DropTypes = "card";
        s.DragTo(new Float2(250.0f, 50.0f));
        Assert.Equal(DropEffect.Move, s.D.DropEffect);

        // Ctrl held.
        _ = s.D.InjectKeyDown((uint)KeyCode.Unknown, Events.KeyModCtrl);
        Assert.Equal(DropEffect.Copy, s.D.DropEffect);
        Assert.Equal(Cursor.Copy, s.D.Cursor);
        _ = s.D.InjectMouseMove(
            new Float2(252.0f, 50.0f), Events.KeyModCtrl | Events.KeyModShift);

        Assert.Equal(DropEffect.Link, s.D.DropEffect);
        Assert.Equal(Cursor.Alias, s.D.Cursor);
        _ = s.D.InjectKeyUp((uint)KeyCode.Unknown, 0);
        Assert.Equal(DropEffect.Move, s.D.DropEffect);
        s.D.CancelDrag();
        _ = s.D.InjectMouseUp(new Float2(252.0f, 50.0f), MouseButton.Left);

        // A source allowing copy alone: Shift asks for a move, gets a copy.
        s.Source.SetDragSource(request =>
        {
            request.Payload.Type = "card";
            request.Payload.Allowed = Events.DropEffectsCopy;
            return true;
        });

        s.DragTo(new Float2(250.0f, 50.0f), Events.KeyModShift);
        Assert.Equal(DropEffect.Copy, s.D.DropEffect);
        s.D.CancelDrag();
        _ = s.D.InjectMouseUp(new Float2(250.0f, 50.0f), MouseButton.Left);
    }

    [Fact]
    public void ATargetSaysWhatADropWouldDoOrRefusesWithAReasonThatEndsTheWalkTheHintShowsIt()
    {
        Scene s = new Scene();

        // Would take it, but a child refuses first.
        s.Target.DropTypes = "card";
        Panel picky = Box(s.Root, 0.0f, 0.0f, 50.0f, 50.0f);
        s.Root.RemoveChild(picky);
        s.Target.AddChild(picky);
        picky.SetOnDragQuery(query =>
        {
            if ((query.Modifiers & Events.KeyModShift) != 0)
            {
                query.Refuse("The discard pile takes no aces");
            }
            else
            {
                query.Accept(DropEffect.Copy);
                query.Reason = "Copy to the discard pile";
                query.Place = 3;
            }
        });

        _ = s.Root.UpdateLayout();
        Rect p = picky.ScreenBounds;
        s.DragTo(new Float2(p.X + 10.0f, p.Y + 10.0f));
        Assert.Same(picky, s.D.DropTarget);
        Assert.Equal(DropEffect.Copy, s.D.DropEffect);
        Assert.Equal("Copy to the discard pile", s.D.DropReason);
        Assert.NotNull(s.D.DropHintNode);
        Assert.False(((UIWidget)s.D.DropHintNode!).HasClass("refused"));

        _ = s.D.InjectMouseMove(new Float2(p.X + 11.0f, p.Y + 10.0f), Events.KeyModShift);

        // Refused: not passed on to the target above.
        Assert.Null(s.D.DropTarget);
        Assert.Equal(DropEffect.None, s.D.DropEffect);
        Assert.Equal("The discard pile takes no aces", s.D.DropReason);
        Assert.NotNull(s.D.DropHintNode);
        Assert.True(((UIWidget)s.D.DropHintNode!).HasClass("refused"));

        // Dropped with the place the target gave.
        int place = -1;
        DropEffect effect = DropEffect.None;
        _ = picky.AddEventListener(EventType.Drop, e =>
        {
            place = ((DragEvent)e).Place;
            effect = ((DragEvent)e).Effect;
        });

        _ = s.D.InjectMouseMove(new Float2(p.X + 12.0f, p.Y + 10.0f), 0);
        _ = s.D.InjectMouseUp(new Float2(p.X + 12.0f, p.Y + 10.0f), MouseButton.Left);
        Assert.Equal(3, place);
        Assert.Equal(DropEffect.Copy, effect);

        // The source told.
        Assert.Equal(DropEffect.Copy, s.Ended.Effect);
        Assert.Same(picky, s.Ended.Target);
        Assert.False(s.Ended.Cancelled);
        Assert.Null(s.D.DropHintNode);
    }

    [Fact]
    public void ThePreviewFollowsThePointerHeldWhereThePressWasAndShowsTheEffect()
    {
        Scene s = new Scene();
        s.Target.DropTypes = "card";
        s.DragTo(new Float2(120.0f, 150.0f));
        DragPreview? preview = s.D.DragPreview as DragPreview;
        Assert.NotNull(preview);
        Assert.Equal("Ace of spades", preview.Text);
        Assert.Equal(DropEffect.None, preview.Effect);
        _ = s.Root.UpdateLayout();

        // Beside the pointer.
        Assert.True(Near(preview.ScreenBounds.X, 120.0f + 14.0f));
        _ = s.D.InjectMouseMove(new Float2(250.0f, 50.0f));
        Assert.Equal(DropEffect.Move, preview.Effect);

        // It takes no hits: the target under it is still what is asked.
        Assert.Same(s.Target, s.D.DropTarget);
        s.D.CancelDrag();
        _ = s.D.InjectMouseUp(new Float2(250.0f, 50.0f), MouseButton.Left);
        Assert.Null(s.D.DragPreview);

        // A preview of the source's own keeps the grab point.
        s.Source.SetDragSource(request =>
        {
            request.Payload.Type = "card";
            Panel own = new Panel();
            own.EditLayoutStyle(st =>
            {
                st.Width = LayoutLength.Px(80.0f);
                st.Height = LayoutLength.Px(40.0f);
            });

            request.Preview = own;
            return true;
        });

        s.DragTo(new Float2(150.0f, 150.0f));
        _ = s.Root.UpdateLayout();

        // Pressed at (30, 30), 20 in from the source's corner (10, 10): the preview's corner 20
        // back.
        Assert.True(Near(s.D.DragPreview!.ScreenBounds.X, 130.0f));
        Assert.True(Near(s.D.DragPreview!.ScreenBounds.Y, 130.0f));
        s.D.CancelDrag();
        _ = s.D.InjectMouseUp(new Float2(150.0f, 150.0f), MouseButton.Left);
    }

    [Fact]
    public void ASourceThatFollowsTheDragItselfHasNoPreviewItMovesFirstAndWhatItLeavesIsAsked()
    {
        Scene s = new Scene();
        s.Target.DropTypes = "card";
        List<Float2> followed = [];
        Panel source = s.Source;
        s.Source.SetDragSource(request =>
        {
            request.Payload.Type = "card";
            request.Follow = pointer =>
            {
                followed.Add(pointer);

                // What a following source does: the drop is asked of what is below.
                source.HitTestVisible = false;

                // The source under the pointer.
                source.Position = new Float2(pointer.X - 20.0f, pointer.Y - 20.0f);
            };

            return true;
        });

        s.DragTo(new Float2(250.0f, 50.0f));
        Assert.True(s.D.IsDragging);
        Assert.Null(s.D.DragPreview);
        Assert.True(followed.Count >= 2);
        Assert.True(Near(followed[followed.Count - 1].X, 250.0f));
        Assert.True(Near(s.Source.Position.X, 230.0f));

        // Under the source, the target answered.
        Assert.Same(s.Target, s.D.DropTarget);
        _ = s.D.InjectMouseUp(new Float2(250.0f, 50.0f), MouseButton.Left);
        Assert.False(s.D.IsDragging);
        int calls = followed.Count;

        // Over: no more calls.
        _ = s.D.InjectMouseMove(new Float2(260.0f, 50.0f));
        Assert.Equal(calls, followed.Count);
    }

    [Fact]
    public void EscapeARightPressAndTheSourceLeavingTheTreeCancelTheSourceHearsItCancelled()
    {
        Scene s = new Scene();
        s.Target.DropTypes = "card";
        s.DragTo(new Float2(250.0f, 50.0f));
        _ = s.D.InjectKeyDown((uint)KeyCode.Escape);
        Assert.False(s.D.IsDragging);
        Assert.True(s.Ended.Cancelled);
        Assert.Equal(DropEffect.None, s.Ended.Effect);
        Assert.False(s.Target.IsDropTarget);
        int drops = 0;
        _ = s.Target.AddEventListener(EventType.Drop, _ => drops++);
        _ = s.D.InjectMouseUp(new Float2(250.0f, 50.0f), MouseButton.Left);

        // The release after a cancel drops nothing.
        Assert.Equal(0, drops);

        s.DragTo(new Float2(250.0f, 50.0f));
        _ = s.D.InjectMouseDown(new Float2(250.0f, 50.0f), MouseButton.Right);
        Assert.False(s.D.IsDragging);
        Assert.Equal(2, s.Ends);
        _ = s.D.InjectMouseUp(new Float2(250.0f, 50.0f), MouseButton.Right);
        _ = s.D.InjectMouseUp(new Float2(250.0f, 50.0f), MouseButton.Left);
        Assert.Equal(0, drops);

        s.DragTo(new Float2(250.0f, 50.0f));
        s.Source.RemoveFromParent();
        Assert.False(s.D.IsDragging);

        // A source gone hears nothing.
        Assert.Equal(2, s.Ends);
    }

    [Fact]
    public void AFingerDragsAfterALongPressOverASourceAndOpensNoContextMenu()
    {
        Scene s = new Scene();
        s.Target.DropTypes = "card";
        int menus = 0;
        _ = s.Source.AddEventListener(EventType.ContextMenu, _ => menus++);

        // A quick move is no drag (a finger's move pans first).
        _ = s.D.InjectTouchDown(1, new Float2(30.0f, 30.0f));
        _ = s.D.InjectTouchMove(1, new Float2(50.0f, 30.0f));
        Assert.False(s.D.IsDragging);
        _ = s.D.InjectTouchUp(1, new Float2(50.0f, 30.0f));

        _ = s.D.InjectTouchDown(1, new Float2(30.0f, 30.0f));

        // Held still.
        s.D.Tick(0.6f);
        Assert.Equal(0, menus);
        _ = s.D.InjectTouchMove(1, new Float2(60.0f, 30.0f));
        Assert.True(s.D.IsDragging);
        _ = s.D.InjectTouchMove(1, new Float2(250.0f, 50.0f));
        Assert.Same(s.Target, s.D.DropTarget);
        _ = s.D.InjectTouchUp(1, new Float2(250.0f, 50.0f));
        Assert.Equal(DropEffect.Move, s.Ended.Effect);
    }

    [Fact]
    public void CodeCanStartADragNoPressOfItsOwnAndRequeryDragAsksAgain()
    {
        Scene s = new Scene();
        bool open = false;
        s.Target.SetOnDragQuery(query =>
        {
            if (open)
            {
                query.Accept();
            }
        });

        _ = s.D.InjectMouseMove(new Float2(250.0f, 50.0f));
        DragRequest request = new DragRequest();
        request.Payload.Type = "card";
        s.D.StartDrag(s.Source, request);
        Assert.True(s.D.IsDragging);
        Assert.Null(s.D.DropTarget);

        // What is under the pointer changed with the pointer still.
        open = true;
        s.D.RequeryDrag();
        Assert.Same(s.Target, s.D.DropTarget);
        _ = s.D.InjectMouseUp(new Float2(250.0f, 50.0f), MouseButton.Left);
        Assert.Equal(DropEffect.Move, s.Ended.Effect);
    }

    [Fact]
    public void ADragNearAScrollersEdgeScrollsItFasterDeeperInAndAsksTheDropAgain()
    {
        Scene s = new Scene();
        Panel list = Box(s.Root, 200.0f, 120.0f, 150.0f, 100.0f);
        list.EditLayoutStyle(st => st.OverflowY = Overflow.Auto);
        for (int i = 0; i < 20; ++i)
        {
            Panel row = new Panel();
            row.EditLayoutStyle(st =>
            {
                st.Height = LayoutLength.Px(30.0f);
                st.Shrink = 0.0f;
            });

            list.AddChild(row);
        }

        int queries = 0;
        list.SetOnDragQuery(query =>
        {
            ++queries;
            query.Accept();
        });

        _ = s.Root.UpdateLayout();

        // The middle: no scroll.
        s.DragTo(new Float2(270.0f, 170.0f));
        s.D.Tick(0.1f);
        Assert.True(Near(list.ScrollOffset.Y, 0.0f));
        int before = queries;

        // 10 into the bottom band of 24.
        _ = s.D.InjectMouseMove(new Float2(270.0f, 210.0f));
        s.D.Tick(0.1f);
        float slow = list.ScrollOffset.Y;
        Assert.True(slow > 0.0f);

        // Asked again as the content moved.
        Assert.True(queries > before + 1);

        // At the edge.
        _ = s.D.InjectMouseMove(new Float2(270.0f, 219.0f));
        s.D.Tick(0.1f);
        Assert.True(list.ScrollOffset.Y - slow > slow);
        s.D.CancelDrag();
        _ = s.D.InjectMouseUp(new Float2(270.0f, 219.0f), MouseButton.Left);
    }

    [Fact]
    public void ADragThatCannotLandInAScrollerPassesItsEdgeWithoutScrollingIt()
    {
        // A panel dragged to dock: the list under the way takes nothing of it.
        Scene s = new Scene();
        Panel list = Box(s.Root, 200.0f, 120.0f, 150.0f, 100.0f);
        list.EditLayoutStyle(st => st.OverflowY = Overflow.Auto);
        for (int i = 0; i < 20; ++i)
        {
            Panel row = new Panel();
            row.EditLayoutStyle(st =>
            {
                st.Height = LayoutLength.Px(30.0f);
                st.Shrink = 0.0f;
            });

            list.AddChild(row);
        }

        _ = s.Root.UpdateLayout();
        s.DragTo(new Float2(270.0f, 170.0f));

        // At its bottom edge.
        _ = s.D.InjectMouseMove(new Float2(270.0f, 219.0f));
        s.D.Tick(0.1f);
        s.D.Tick(0.1f);
        Assert.Null(s.D.DropTarget);
        Assert.True(Near(list.ScrollOffset.Y, 0.0f));
        s.D.CancelDrag();
        _ = s.D.InjectMouseUp(new Float2(270.0f, 219.0f), MouseButton.Left);
    }

    [Fact]
    public void FilesTheOSDropsGoThroughTheSamePathAsACopyOfTheirPathsNoneTakingThemTheGUIsHandlerHasThem()
    {
        Scene s = new Scene();
        s.Target.DropTypes = "files";
        List<string> got = [];
        DropEffect effect = DropEffect.None;
        _ = s.Target.AddEventListener(EventType.Drop, e =>
        {
            got.Clear();
            Events.DroppedPaths(((DragEvent)e).Payload, got);
            effect = ((DragEvent)e).Effect;
        });

        List<string> leftover = [];
        s.D.SetOnFileDrop((paths, at) =>
        {
            leftover.Clear();
            foreach (string path in paths)
            {
                leftover.Add(path);
            }

            return true;
        });

        string[] paths = ["/tmp/a.png", "/tmp/b.png"];
        Assert.True(s.D.InjectFileDrop(new Float2(250.0f, 50.0f), paths));
        Assert.Equal(2, got.Count);
        Assert.Equal("/tmp/b.png", got[1]);
        Assert.Equal(DropEffect.Copy, effect);
        Assert.False(s.D.IsDragging);
        Assert.Empty(leftover);

        // Over nothing that takes files.
        Assert.True(s.D.InjectFileDrop(new Float2(100.0f, 250.0f), paths));
        Assert.Equal(2, leftover.Count);
        Assert.False(s.Target.IsDropTarget);
    }

    /// A drop listener that ends the drag (as a dock moving the dragged tab does) leaves the payload
    /// the later listeners read alive, emptied, as a moved-from payload is.
    [Fact]
    public void ADragEndedByOneDropListenerLeavesThePayloadTheNextReadsAlive()
    {
        Scene s = new Scene();
        s.Source.TabFocusable = true;
        s.Target.TabFocusable = true;
        s.Target.DropTypes = "card";
        bool firstSawCard = false;
        bool laterRead = false;
        _ = s.Target.AddEventListener(EventType.Drop, e =>
        {
            firstSawCard = ((DragEvent)e).Payload.Type == "card";
            s.D.CancelDrag();
        });

        _ = s.Target.AddEventListener(EventType.Drop, e =>
            laterRead = ((DragEvent)e).Payload.Type.Length == 0);

        s.Source.RequestFocus();
        Assert.True(s.D.PickDrag());
        _ = s.D.InjectKeyDown((uint)KeyCode.Tab);
        Assert.Same(s.Target, s.D.DropTarget);
        _ = s.D.InjectKeyDown((uint)KeyCode.Return);
        Assert.True(firstSawCard);
        Assert.True(laterRead);
        Assert.False(s.D.IsDragging);
    }

    [Fact]
    public void FromTheKeysDragPickPicksUpAtTheFocusTheFocusMovingIsAskedReturnDropsEscapeCancels()
    {
        Scene s = new Scene();
        s.Source.TabFocusable = true;
        s.Target.TabFocusable = true;
        s.Target.DropTypes = "card";
        s.Source.RequestFocus();
        Assert.True(s.D.PickDrag());
        Assert.True(s.D.IsKeyboardDrag);

        // The source itself takes no cards.
        Assert.Null(s.D.DropTarget);

        // The focus moves on.
        _ = s.D.InjectKeyDown((uint)KeyCode.Tab);
        Assert.True(s.Target.IsFocused);
        Assert.Same(s.Target, s.D.DropTarget);
        Assert.NotNull(s.D.DragPreview);
        _ = s.D.InjectKeyDown((uint)KeyCode.Return);
        Assert.False(s.D.IsDragging);
        Assert.Equal(DropEffect.Move, s.Ended.Effect);
        Assert.Same(s.Target, s.Ended.Target);

        // Ctrl+Shift+D (drag.pick in every GUI), then Escape.
        s.Source.RequestFocus();
        _ = s.D.InjectKeyDown((uint)KeyCode.D, Events.KeyModCtrl | Events.KeyModShift);
        Assert.True(s.D.IsKeyboardDrag);
        _ = s.D.InjectKeyDown((uint)KeyCode.Escape);
        Assert.False(s.D.IsDragging);
        Assert.True(s.Ended.Cancelled);

        // The pad: North picks up, South drops.
        s.Source.RequestFocus();
        s.D.InjectPadButton(PadButton.North);
        Assert.True(s.D.IsKeyboardDrag);
        s.Target.RequestFocus();
        s.D.InjectPadButton(PadButton.South);
        Assert.False(s.D.IsDragging);
        Assert.Equal(DropEffect.Move, s.Ended.Effect);
    }

    [Fact]
    public void ADragQueryListenerThatTakesTheEventTakesTheDrop()
    {
        Scene s = new Scene();
        int asked = 0;
        _ = s.Target.AddEventListener(EventType.DragQuery, e =>
        {
            ++asked;
            DragEvent drag = (DragEvent)e;
            if (drag.Payload.Type == "card")
            {
                e.Handled = true;
            }
        });

        s.DragTo(new Float2(250.0f, 50.0f));
        Assert.True(asked >= 1);
        Assert.Same(s.Target, s.D.DropTarget);
        _ = s.D.InjectMouseUp(new Float2(250.0f, 50.0f), MouseButton.Left);
        Assert.Equal(DropEffect.Move, s.Ended.Effect);
    }

    [Fact]
    public void ADragRestingAMomentOpensAClosedTreeNodeAndSelectsATab()
    {
        TreeModel model = new TreeModel();
        Scene s = new Scene();
        int a = model.AddNode(TreeModel.Root, "A");
        _ = model.AddNode(a, "A1");
        TreeView tree = new TreeView();
        tree.EditLayoutStyle(st =>
        {
            st.Placement = Position.Absolute;
            st.Left = LayoutLength.Px(200.0f);
            st.Top = LayoutLength.Px(150.0f);
            st.Width = LayoutLength.Px(150.0f);
            st.Height = LayoutLength.Px(100.0f);
        });

        tree.RowHeight = 20.0f;
        s.Root.AddChild(tree);
        tree.Model = model;
        _ = s.Root.UpdateLayout();

        // Over row 0, A (closed).
        s.DragTo(new Float2(260.0f, 160.0f));
        s.D.Tick(0.3f);
        Assert.False(tree.IsItemExpanded(0));
        s.D.Tick(0.4f);
        Assert.True(tree.IsItemExpanded(0));
        s.D.CancelDrag();
        _ = s.D.InjectMouseUp(new Float2(260.0f, 160.0f), MouseButton.Left);

        TabBar bar = new TabBar();
        bar.EditLayoutStyle(st =>
        {
            st.Placement = Position.Absolute;
            st.Left = LayoutLength.Px(10.0f);
            st.Top = LayoutLength.Px(250.0f);
        });

        s.Root.AddChild(bar);
        string[] names = ["One", "Two"];
        foreach (string name in names)
        {
            bar.AddTab(name).EditLayoutStyle(st =>
            {
                st.Width = LayoutLength.Px(60.0f);
                st.Height = LayoutLength.Px(24.0f);
            });
        }

        _ = s.Root.UpdateLayout();
        Rect two = bar.GetTab(1)!.ScreenBounds;
        s.DragTo(new Float2(two.X + 20.0f, two.Y + 10.0f));
        s.D.Tick(0.7f);
        Assert.Equal(1, bar.SelectedIndex);
        s.D.CancelDrag();
        _ = s.D.InjectMouseUp(new Float2(two.X + 20.0f, two.Y + 10.0f), MouseButton.Left);
    }

    /// Two lists side by side in a root 500 by 300, their rows dragging as `row`: A to E on the
    /// left, X on the right.
    private sealed class Lists
    {
        public Lists()
        {
            Root = SceneFixtures.NewScene(500.0f, 300.0f);
            string[] letters = ["A", "B", "C", "D", "E"];
            foreach (string l in letters)
            {
                Left.AddItem(l);
            }

            Right.AddItem("X");
            A = View(10.0f, Left);
            B = View(250.0f, Right);
            _ = Root.UpdateLayout();
        }

        public StringListModel Left { get; } = new StringListModel();

        public StringListModel Right { get; } = new StringListModel();

        public SceneRoot Root { get; }

        public ListView A { get; }

        public ListView B { get; }

        public EventDispatcher D => Root.EventDispatcher;

        /// A point `frac` down row `item` of view `v`.
        public static Float2 Row(ListView v, int item, float frac = 0.5f)
        {
            Rect r = v.ScreenBounds;
            return new Float2(r.X + 50.0f, r.Y + (20.0f * (item + frac)));
        }

        /// A model's rows run together.
        public static bool Items(StringListModel m, string expected) =>
            ItemViewFixtures.Items(m) == expected;

        public void Drag(ListView from, int item, Float2 to, uint modifiers = 0)
        {
            Float2 at = Row(from, item);
            _ = D.InjectMouseDown(at, MouseButton.Left, modifiers);
            _ = D.InjectMouseMove(new Float2(at.X + 10.0f, at.Y), modifiers);
            _ = D.InjectMouseMove(to, modifiers);
        }

        private ListView View(float x, StringListModel model)
        {
            ListView view = new ListView();
            view.EditLayoutStyle(st =>
            {
                st.Placement = Position.Absolute;
                st.Left = LayoutLength.Px(x);
                st.Top = LayoutLength.Px(10.0f);
                st.Width = LayoutLength.Px(200.0f);
                st.Height = LayoutLength.Px(200.0f);
            });

            view.RowHeight = 20.0f;
            view.DragType = "row";
            Root.AddChild(view);
            view.Model = model;
            return view;
        }
    }

    [Fact]
    public void AListsRowsDragADropBetweenRowsReordersThemTheLineShowingWhere()
    {
        Lists l = new Lists();

        // A, past C's middle: after C.
        l.Drag(l.A, 0, Lists.Row(l.A, 2, 0.9f));
        Assert.Same(l.A, l.D.DropTarget);
        Assert.True(l.A.IsDropOver);
        Assert.Equal(2, l.A.DropItem);
        Assert.Equal(DropPlace.After, l.A.DropPlace);
        Assert.Equal("A", l.D.DragPayload.Label);

        // The middle of a row: a list takes nothing onto a row, so the halves decide.
        _ = l.D.InjectMouseMove(Lists.Row(l.A, 3, 0.4f));
        Assert.Equal(3, l.A.DropItem);
        Assert.Equal(DropPlace.Before, l.A.DropPlace);
        _ = l.D.InjectMouseUp(Lists.Row(l.A, 3, 0.4f), MouseButton.Left);
        Assert.True(Lists.Items(l.Left, "BCADE"));
        Assert.False(l.A.IsDropOver);

        // The moved row keeps its id, and its selection.
        Assert.Equal(2, l.A.SelectedItem);
    }

    [Fact]
    public void AMultiSelectionDragsAsOneInOrderAPlainPressOnItAloneSelectsItOnTheClick()
    {
        Lists l = new Lists();
        l.A.SelectionMode = SelectionMode.Multi;
        SceneFixtures.Click(l.D, Lists.Row(l.A, 0));
        _ = l.D.InjectMouseDown(Lists.Row(l.A, 2), MouseButton.Left, Events.KeyModCtrl);
        _ = l.D.InjectMouseUp(Lists.Row(l.A, 2), MouseButton.Left, Events.KeyModCtrl);
        Assert.Equal(2, l.A.SelectionCount);

        // A and C, after E.
        l.Drag(l.A, 2, Lists.Row(l.A, 4, 0.9f));

        // The press kept them.
        Assert.Equal(2, l.A.SelectionCount);
        Assert.Equal("2 items", l.D.DragPayload.Label);
        _ = l.D.InjectMouseUp(Lists.Row(l.A, 4, 0.9f), MouseButton.Left);
        Assert.True(Lists.Items(l.Left, "BDEAC"));

        // A plain click on one of a multi-selection: that row alone.
        SceneFixtures.Click(l.D, Lists.Row(l.A, 3));
        Assert.Equal(1, l.A.SelectionCount);
        Assert.Equal(3, l.A.SelectedItem);
    }

    [Fact]
    public void AListsOwnerSaysWhatADragOfItsRowsCarriesToldTheirIdsInOrder()
    {
        List<ulong> told = [];
        Lists l = new Lists();
        l.A.SelectionMode = SelectionMode.Multi;
        l.A.SetOnDragPayload((payload, ids) =>
        {
            foreach (ulong id in ids)
            {
                told.Add(id);
            }

            payload.Type = "asset/instance";

            // Its own, not the view's.
            payload.Value = "the assets";
            payload.Label = $"{ids.Count} assets";
        });

        SceneFixtures.Click(l.D, Lists.Row(l.A, 1));
        _ = l.D.InjectMouseDown(Lists.Row(l.A, 3), MouseButton.Left, Events.KeyModCtrl);
        _ = l.D.InjectMouseUp(Lists.Row(l.A, 3), MouseButton.Left, Events.KeyModCtrl);
        l.Drag(l.A, 3, Lists.Row(l.B, 0, 0.9f));
        Assert.Equal("asset/instance", l.D.DragPayload.Type);
        Assert.Equal("2 assets", l.D.DragPayload.Label);
        Assert.Equal(2, told.Count);
        Assert.Equal(l.Left.IdOf(ModelIndex.Make(1)), told[0]);
        Assert.Equal(l.Left.IdOf(ModelIndex.Make(3)), told[1]);

        // The other list takes no such payload.
        _ = l.D.InjectMouseUp(Lists.Row(l.B, 0, 0.9f), MouseButton.Left);
        Assert.True(Lists.Items(l.Right, "X"));
    }

    [Fact]
    public void RowsMovedToAnotherListLeaveTheSourceCopiedCtrlTheyStay()
    {
        Lists l = new Lists();

        // B after X.
        l.Drag(l.A, 1, Lists.Row(l.B, 0, 0.9f));
        Assert.Same(l.B, l.D.DropTarget);
        Assert.Equal(DropEffect.Move, l.D.DropEffect);
        _ = l.D.InjectMouseUp(Lists.Row(l.B, 0, 0.9f), MouseButton.Left);
        Assert.True(Lists.Items(l.Right, "XB"));
        Assert.True(Lists.Items(l.Left, "ACDE"));

        // A before X, copied.
        l.Drag(l.A, 0, Lists.Row(l.B, 0, 0.1f), Events.KeyModCtrl);
        Assert.Equal(DropEffect.Copy, l.D.DropEffect);

        // Released with Ctrl held.
        _ = l.D.InjectMouseUp(Lists.Row(l.B, 0, 0.1f), MouseButton.Left, Events.KeyModCtrl);
        Assert.True(Lists.Items(l.Right, "AXB"));
        Assert.True(Lists.Items(l.Left, "ACDE"));

        // Below the last row: the end.
        l.Drag(l.A, 3, new Float2(300.0f, 180.0f));
        Assert.Equal(-1, l.B.DropItem);
        _ = l.D.InjectMouseUp(new Float2(300.0f, 180.0f), MouseButton.Left);
        Assert.True(Lists.Items(l.Right, "AXBE"));
    }

    [Fact]
    public void ATreeTakesANodeOntoAnotherItsChildOrBesideItAndRefusesOneInsideItself()
    {
        TreeModel model = new TreeModel();
        int a = model.AddNode(TreeModel.Root, "A");
        int a1 = model.AddNode(a, "A1");
        int b = model.AddNode(TreeModel.Root, "B");
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        TreeView tree = new TreeView
        {
            Size = new Float2(300.0f, 200.0f),
            RowHeight = 20.0f,
            DragType = "node",
        };

        root.AddChild(tree);
        tree.Model = model;

        // A, A1, B.
        tree.ExpandItem(0);
        _ = root.UpdateLayout();
        EventDispatcher d = root.EventDispatcher;
        static Float2 Row(int item, float frac) => new Float2(100.0f, 20.0f * (item + frac));

        // A onto A1 (its own child): refused, with the reason.
        _ = d.InjectMouseDown(Row(0, 0.5f), MouseButton.Left);
        _ = d.InjectMouseMove(Row(0, 0.8f));
        _ = d.InjectMouseMove(Row(1, 0.5f));
        Assert.Null(d.DropTarget);
        Assert.Equal("A node cannot go inside itself", d.DropReason);
        d.CancelDrag();
        _ = d.InjectMouseUp(Row(1, 0.5f), MouseButton.Left);

        // B onto A: B becomes A's last child.
        _ = d.InjectMouseDown(Row(2, 0.5f), MouseButton.Left);
        _ = d.InjectMouseMove(Row(2, 0.2f));
        _ = d.InjectMouseMove(Row(0, 0.5f));
        Assert.Equal(DropPlace.On, tree.DropPlace);
        _ = d.InjectMouseUp(Row(0, 0.5f), MouseButton.Left);

        // A alone at the top.
        Assert.Equal(1, model.RowCount());
        Assert.Equal(2, model.RowCount(model.IndexOfNode(a)));
        Assert.Equal((ulong)b, model.IdOf(model.Index(1, 0, model.IndexOfNode(a))));

        // A1 before A: back to the top level, first.
        _ = root.UpdateLayout();
        _ = d.InjectMouseDown(Row(1, 0.5f), MouseButton.Left);
        _ = d.InjectMouseMove(Row(1, 0.8f));
        _ = d.InjectMouseMove(Row(0, 0.1f));
        Assert.Equal(DropPlace.Before, tree.DropPlace);
        _ = d.InjectMouseUp(Row(0, 0.1f), MouseButton.Left);
        Assert.Equal(2, model.RowCount());
        Assert.Equal((ulong)a1, model.IdOf(model.Index(0)));
    }

    [Fact]
    public void FromTheKeysAListsRowsMoveTheArrowsMoveTheKeyboardsRowNotTheSelection()
    {
        Lists l = new Lists();
        l.A.RequestFocus();

        // A.
        l.A.SelectedItem = 0;
        Assert.True(l.D.PickDrag());
        Assert.Equal("A", l.D.DragPayload.Label);
        _ = l.D.InjectKeyDown((uint)KeyCode.Down);

        // The keyboard on C.
        _ = l.D.InjectKeyDown((uint)KeyCode.Down);

        // The keyboard moved; A stays selected, not current.
        Assert.Equal(-1, l.A.SelectedItem);
        Assert.True(l.A.IsItemSelected(0));
        Assert.Equal(2, l.A.DropItem);

        // A list takes nothing onto a row.
        Assert.Equal(DropPlace.After, l.A.DropPlace);
        _ = l.D.InjectKeyDown((uint)KeyCode.Return);
        Assert.True(Lists.Items(l.Left, "BCADE"));
    }

    /// Two roots of one GUI side by side on a screen: the scene's at 0,0 (400 by 300) and another at
    /// 500,0 (300 by 300), as a host that places its windows would tell.
    private sealed class TwoPlaces : IRootPlaces
    {
        public EventDispatcher? First { get; set; }

        public EventDispatcher? Second { get; set; }

        public EventDispatcher? DispatcherAt(Float2 screen, out Float2 local)
        {
            local = screen;
            if ((screen.Y < 0.0f) || (screen.Y >= 300.0f))
            {
                return null;
            }

            if ((screen.X >= 0.0f) && (screen.X < 400.0f))
            {
                return First;
            }

            if ((Second != null) && (screen.X >= 500.0f) && (screen.X < 800.0f))
            {
                local = new Float2(screen.X - 500.0f, screen.Y);
                return Second;
            }

            return null;
        }

        public bool ToScreen(EventDispatcher dispatcher, Float2 local, out Float2 screen)
        {
            screen = local;
            if (dispatcher == First)
            {
                screen = local;
            }
            else if ((Second != null) && (dispatcher == Second))
            {
                screen = new Float2(local.X + 500.0f, local.Y);
            }
            else
            {
                return false;
            }

            return true;
        }
    }

    [Fact]
    public void AcrossRootsOfOneGUIADragGoesOnOverAnotherRootLetGoOverNoneItEndsOutsideWhereSaid()
    {
        Scene s = new Scene();
        SceneRoot other = new SceneRoot(s.Root.Context)
        {
            Size = new Float2(300.0f, 300.0f),
        };

        Panel far = Box(other, 50.0f, 20.0f, 100.0f, 100.0f);
        far.DropTypes = "card";
        int enters = 0;
        int drops = 0;
        _ = far.AddEventListener(EventType.DragEnter, _ => enters++);
        _ = far.AddEventListener(EventType.Drop, _ => drops++);
        _ = other.UpdateLayout();
        TwoPlaces places = new TwoPlaces
        {
            First = s.D,
            Second = other.EventDispatcher,
        };

        s.Root.Context.RootPlaces = places;
        Assert.NotNull(other.EventDispatcher);

        // Over the other root (its 100,50: the screen's 600,50, past this root's edge).
        s.DragTo(new Float2(600.0f, 50.0f));
        Assert.True(s.D.IsDragging);
        Assert.Same(other.EventDispatcher, s.D.DragOver);
        Assert.Same(far, s.D.DropTarget);
        Assert.Equal(1, enters);
        _ = s.D.InjectMouseUp(new Float2(600.0f, 50.0f), MouseButton.Left);
        Assert.Equal(1, drops);
        Assert.Equal(1, s.Ends);
        Assert.Same(far, s.Ended.Target);
        Assert.False(s.Ended.Outside);

        // Between the two: over no root, outside, at the screen's 450,50.
        s.DragTo(new Float2(450.0f, 50.0f));
        Assert.Null(s.D.DragOver);
        Assert.Null(s.D.DropTarget);
        _ = s.D.InjectMouseUp(new Float2(450.0f, 50.0f), MouseButton.Left);
        Assert.Equal(2, s.Ends);
        Assert.Null(s.Ended.Target);
        Assert.True(s.Ended.Outside);
        Assert.True(s.Ended.ScreenKnown);
        Assert.True(Near(s.Ended.Screen.X, 450.0f));

        // The other root goes while the drag is over it: forgotten, and let go it is outside. THE
        // BEEF DROPPED ITS LAST REFERENCE, and the root's destructor told the other dispatchers;
        // here a root goes by leaving its GUI, which is what calls ForgetRoot.
        s.DragTo(new Float2(600.0f, 50.0f));
        Assert.Same(far, s.D.DropTarget);
        places.Second = null;
        s.Root.Context.RemoveRoot(other);
        Assert.Null(s.D.DropTarget);
        _ = s.D.InjectMouseUp(new Float2(600.0f, 50.0f), MouseButton.Left);
        Assert.Equal(3, s.Ends);
        Assert.True(s.Ended.Outside);
        s.Root.Context.RootPlaces = null;
    }

    /// The target in another root removed under a drag is let go of, not used after it is gone: only
    /// the node's own root's dispatcher hears of a removal, and the dragging root's dispatcher kept
    /// a raw reference to it and touched it on the next move.
    [Fact]
    public void TheTargetInAnotherRootRemovedUnderADragIsNotUsedAfterItIsGone()
    {
        Scene s = new Scene();
        SceneRoot other = new SceneRoot(s.Root.Context)
        {
            Size = new Float2(300.0f, 300.0f),
        };

        Panel far = Box(other, 50.0f, 20.0f, 100.0f, 100.0f);
        far.DropTypes = "card";
        _ = other.UpdateLayout();
        TwoPlaces places = new TwoPlaces
        {
            First = s.D,
            Second = other.EventDispatcher,
        };

        s.Root.Context.RootPlaces = places;

        s.DragTo(new Float2(600.0f, 50.0f));
        Assert.Same(far, s.D.DropTarget);

        // The other root takes it away.
        other.RemoveChild(far);
        _ = other.UpdateLayout();

        // The drag goes on over where it was.
        _ = s.D.InjectMouseMove(new Float2(610.0f, 60.0f));
        _ = s.D.InjectMouseUp(new Float2(610.0f, 60.0f), MouseButton.Left);
        Assert.Equal(1, s.Ends);
        Assert.Null(s.Ended.Target);
        s.Root.Context.RootPlaces = null;
    }

    [Fact]
    public void WhereNoHostTellsTheRootsPlacesADragLetGoPastItsRootsEdgeEndsOutsideNowhereSaid()
    {
        Scene s = new Scene();
        s.DragTo(new Float2(-30.0f, 20.0f));
        _ = s.D.InjectMouseUp(new Float2(-30.0f, 20.0f), MouseButton.Left);
        Assert.Equal(1, s.Ends);
        Assert.True(s.Ended.Outside);
        Assert.False(s.Ended.ScreenKnown);

        // Let go over its own root where nothing takes it: not outside.
        s.DragTo(new Float2(150.0f, 200.0f));
        _ = s.D.InjectMouseUp(new Float2(150.0f, 200.0f), MouseButton.Left);
        Assert.Equal(2, s.Ends);
        Assert.False(s.Ended.Outside);
    }

    [Fact]
    public void ADragRestingOnAClosedExpandersHeaderOpensIt()
    {
        Scene s = new Scene();
        Expander expander = new Expander
        {
            Title = "More",
        };

        expander.EditLayoutStyle(st =>
        {
            st.Placement = Position.Absolute;
            st.Left = LayoutLength.Px(10.0f);
            st.Top = LayoutLength.Px(150.0f);
            st.Width = LayoutLength.Px(150.0f);
        });

        s.Root.AddChild(expander);
        _ = s.Root.UpdateLayout();
        Rect header = expander.Header.ScreenBounds;
        s.DragTo(new Float2(header.X + 40.0f, header.Y + (header.Height * 0.5f)));
        s.D.Tick(0.7f);
        Assert.True(expander.Open);
        s.D.CancelDrag();
        _ = s.D.InjectMouseUp(
            new Float2(header.X + 40.0f, header.Y + 5.0f), MouseButton.Left);
    }

    [Fact]
    public void InMarkupDragTypeDragValueAndDragLabelMakeASourceDropTypesAndDropReasonATarget()
    {
        ElementTypes.RegisterGuiElements();
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        MarkupLoader loader = new MarkupLoader(root.ElementSet!);
        Node? page = loader.LoadFromString(
            "<Panel width=\"400\" height=\"300\" flex-direction=\"row\" align-items=\"start\">\n"
            + "    <Panel id=\"swatch\" width=\"80\" height=\"40\" drag-type=\"color\""
            + " drag-value=\"red\" drag-label=\"Red\">\n"
            + "        <Label id=\"grip\" text=\"grip\" width=\"30\" height=\"20\""
            + " drag=\"block\"/>\n"
            + "        <Label id=\"quiet\" text=\"quiet\" width=\"30\" height=\"20\""
            + " drag=\"none\" drag-type=\"other\"/>\n"
            + "    </Panel>\n"
            + "    <Panel id=\"canvas\" width=\"200\" height=\"200\" drop-types=\"color\""
            + " drop-reason=\"Paint it\"/>\n"
            + "</Panel>");

        Assert.NotNull(page);
        root.AddChild(page);
        _ = root.UpdateLayout();
        Node swatch = page.GetChildAt(0)!;
        Node canvas = page.GetChildAt(1)!;
        Node grip = swatch.GetChildAt(0)!;
        Node quiet = swatch.GetChildAt(1)!;
        string painted = string.Empty;
        _ = canvas.AddEventListener(EventType.Drop, e =>
            painted = ((DragEvent)e).Payload.Value as string ?? string.Empty);

        EventDispatcher d = root.EventDispatcher;
        void Drag(Node from, Float2 to)
        {
            Rect r = from.ScreenBounds;
            Float2 at = new Float2(r.X + 5.0f, r.Y + 5.0f);
            _ = d.InjectMouseDown(at, MouseButton.Left);
            _ = d.InjectMouseMove(new Float2(at.X + 10.0f, at.Y));
            _ = d.InjectMouseMove(to);
        }

        Rect c = canvas.ScreenBounds;
        Float2 onCanvas = new Float2(c.X + 50.0f, c.Y + 50.0f);

        // A press on the block child: the walk ends there, nothing drags.
        Drag(grip, onCanvas);
        Assert.False(d.IsDragging);
        _ = d.InjectMouseUp(onCanvas, MouseButton.Left);

        // A press on the none child (with a type of its own): it passes the press up to the swatch.
        Drag(quiet, onCanvas);
        Assert.True(d.IsDragging);
        Assert.Equal("color", d.DragPayload.Type);
        Assert.Equal("Red", d.DragPayload.Label);
        Assert.Same(canvas, d.DropTarget);
        Assert.Equal("Paint it", d.DropReason);
        _ = d.InjectMouseUp(onCanvas, MouseButton.Left);
        Assert.Equal("red", painted);
    }
}
