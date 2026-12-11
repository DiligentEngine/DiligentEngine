using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// Tooltips: the GUI shows the nearest tooltip text up the parent chain from the hovered node after
/// a delay on its own clock, by the pointer, as a hint popup (a Tooltip, Node's default content);
/// just after one hid the next shows at once; a press or a key hides it until the pointer moves on;
/// the keys moving the focus show the focused control's; an interactive one holds while the pointer
/// crosses into it. A right release, Shift+F10 or a long press asks for a context menu (a
/// `contextmenu` event); a long press nobody takes shows the tooltip. A text field's offers cut,
/// copy, paste and select all.
///
/// ALL ELEVEN CASES OF THE BEEF SUITE.
public class TooltipTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    /// A panel with a tooltip holding a child with none, and another widget with one beside it.
    private sealed class Bed
    {
        public Bed()
        {
            Root = SceneFixtures.NewScene(300.0f, 300.0f);
            Panel = new UIWidget
            {
                Size = new Float2(100.0f, 100.0f),
                Tooltip = "The panel",
            };

            Root.AddChild(Panel);

            // No text of its own: the panel's shows.
            Child = new UIWidget
            {
                Size = new Float2(40.0f, 40.0f),
            };

            Panel.AddChild(Child);
            Other = new UIWidget
            {
                Position = new Float2(150.0f, 0.0f),
                Size = new Float2(100.0f, 100.0f),
                Tooltip = "Another",
            };

            Root.AddChild(Other);
        }

        public SceneRoot Root { get; }

        public UIWidget Panel { get; }

        public UIWidget Child { get; }

        public UIWidget Other { get; }

        public EventDispatcher D => Root.EventDispatcher;

        public string Shown
        {
            get
            {
                return (D.ShownTooltip is Tooltip tip) ? tip.Text : string.Empty;
            }
        }

        public void Frames(int n, double seconds = 0.1)
        {
            for (int i = 0; i < n; ++i)
            {
                Root.Context.Update(SceneFixtures.Seconds(seconds));
            }
        }
    }

    [Fact]
    public void TheNearestTextUpTheParentChainShowsAfterTheDelayByThePointer()
    {
        Bed bed = new Bed();

        // Over the child.
        _ = bed.D.InjectMouseMove(new Float2(20.0f, 20.0f));

        // 0.4 s.
        bed.Frames(4);
        Assert.Null(bed.D.ShownTooltip);
        bed.Frames(2);
        Assert.NotNull(bed.D.ShownTooltip);
        Assert.Equal("The panel", bed.Shown);
        Node tip = bed.D.ShownTooltip;

        // 12 right of the pointer, 18 below it.
        Assert.True(Near(tip.Position.X, 32.0f));
        Assert.True(Near(tip.Position.Y, 38.0f));
    }

    [Fact]
    public void MovingToAnotherHidesItAndTheNextShowsAtOnceWhileWarm()
    {
        Bed bed = new Bed();
        _ = bed.D.InjectMouseMove(new Float2(20.0f, 20.0f));
        bed.Frames(6);
        Assert.NotNull(bed.D.ShownTooltip);

        // Onto the other.
        _ = bed.D.InjectMouseMove(new Float2(160.0f, 20.0f));
        bed.Frames(1);

        // No second wait.
        Assert.Equal("Another", bed.Shown);

        // Nothing with a tooltip.
        _ = bed.D.InjectMouseMove(new Float2(280.0f, 280.0f));
        bed.Frames(1);
        Assert.Null(bed.D.ShownTooltip);

        // Cold again.
        bed.Frames(10);
        _ = bed.D.InjectMouseMove(new Float2(20.0f, 20.0f));
        bed.Frames(1);

        // The full delay again.
        Assert.Null(bed.D.ShownTooltip);
    }

    [Fact]
    public void ItsProvidersTextChangingUnderThePointerShowsTheNewTextAtOnce()
    {
        Bed bed = new Bed();
        _ = bed.D.InjectMouseMove(new Float2(20.0f, 20.0f));
        bed.Frames(6);
        Assert.Equal("The panel", bed.Shown);

        // As a code editor's word under the pointer.
        bed.Panel.Tooltip = "The panel, elsewhere";
        _ = bed.D.InjectMouseMove(new Float2(30.0f, 22.0f));
        bed.Frames(1);
        Assert.Equal("The panel, elsewhere", bed.Shown);

        // By the pointer now.
        Assert.True(Near(bed.D.ShownTooltip!.Position.X, 42.0f));
        bed.Frames(3);

        // The same text stays.
        Assert.Equal("The panel, elsewhere", bed.Shown);
    }

    [Fact]
    public void APressHidesItUntilThePointerMovesToAnotherNode()
    {
        Bed bed = new Bed();
        _ = bed.D.InjectMouseMove(new Float2(20.0f, 20.0f));
        bed.Frames(6);
        Assert.NotNull(bed.D.ShownTooltip);
        _ = bed.D.InjectMouseDown(new Float2(20.0f, 20.0f), MouseButton.Left);
        _ = bed.D.InjectMouseUp(new Float2(20.0f, 20.0f), MouseButton.Left);
        Assert.Null(bed.D.ShownTooltip);
        bed.Frames(10);

        // Not again under the same pointer.
        Assert.Null(bed.D.ShownTooltip);
    }

    [Fact]
    public void AKeyHidesItUntilThePointerMovesToAnotherNode()
    {
        Bed bed = new Bed();
        _ = bed.D.InjectMouseMove(new Float2(20.0f, 20.0f));
        bed.Frames(6);
        Assert.NotNull(bed.D.ShownTooltip);
        _ = bed.D.InjectKeyDown((uint)KeyCode.A);
        Assert.Null(bed.D.ShownTooltip);
        bed.Frames(10);

        // Not reopened at the next tick.
        Assert.Null(bed.D.ShownTooltip);
    }

    [Fact]
    public void SitsByThePointerAtADisplayScale()
    {
        Bed bed = new Bed();
        bed.Root.DisplayScale = 2.0f;
        bed.Root.Size = new Float2(300.0f, 300.0f);

        // Device pixels: (20, 20) in the root's units.
        _ = bed.D.InjectMouseMove(new Float2(40.0f, 40.0f));
        bed.Frames(6);
        Assert.NotNull(bed.D.ShownTooltip);
        Assert.True(Near(bed.D.ShownTooltip.Position.X, 32.0f));
        Assert.True(Near(bed.D.ShownTooltip.Position.Y, 38.0f));
    }

    [Fact]
    public void TheKeysMovingTheFocusShowTheFocusedControlsBelowIt()
    {
        Bed bed = new Bed();
        bed.Panel.TabFocusable = true;
        bed.Other.TabFocusable = true;

        // Focused from code at the start: no tooltip of its own accord.
        bed.Panel.RequestFocus();
        bed.Frames(10);
        Assert.Null(bed.D.ShownTooltip);

        // To the other.
        _ = bed.D.InjectKeyDown((uint)KeyCode.Tab);
        bed.Frames(4);

        // The delay.
        Assert.Null(bed.D.ShownTooltip);
        bed.Frames(2);
        Assert.NotNull(bed.D.ShownTooltip);
        Assert.Equal("Another", bed.Shown);
        Node tip = bed.D.ShownTooltip;

        // Below the control, at its start.
        Assert.True(Near(tip.Position.X, 150.0f));
        Assert.True(Near(tip.Position.Y, 104.0f));

        // On to the panel: its own, after the delay.
        _ = bed.D.InjectKeyDown((uint)KeyCode.Tab);
        bed.Frames(1);

        // Warm: at once.
        Assert.Equal("The panel", bed.Shown);

        // The pointer in use: the focus's tooltip waits for the keys again.
        _ = bed.D.InjectMouseDown(new Float2(280.0f, 280.0f), MouseButton.Left);
        _ = bed.D.InjectMouseUp(new Float2(280.0f, 280.0f), MouseButton.Left);
        bed.Frames(10);
        Assert.Null(bed.D.ShownTooltip);
        bed.D.KeyboardTooltips = false;
        _ = bed.D.InjectKeyDown((uint)KeyCode.Tab);
        bed.Frames(10);

        // Turned off.
        Assert.Null(bed.D.ShownTooltip);
    }

    [Fact]
    public void AnInteractiveOneHoldsWhileThePointerCrossesIntoItAndTakesAPress()
    {
        Bed bed = new Bed();
        bed.Other.TooltipInteractive = true;
        _ = bed.D.InjectMouseMove(new Float2(160.0f, 20.0f));
        bed.Frames(6);
        Node? tip = bed.D.ShownTooltip;
        Assert.NotNull(tip);
        _ = bed.Root.UpdateLayout();
        Float2 inside = tip.ConvertToWorldSpace(
            new Float2(tip.Size.X * 0.5f, tip.Size.Y * 0.5f));

        // Off the control, toward the tooltip: it holds a moment. Below the control, before the
        // tooltip.
        _ = bed.D.InjectMouseMove(new Float2(160.0f, 120.0f));
        bed.Frames(1);
        Assert.Same(tip, bed.D.ShownTooltip);

        // In it: it holds.
        _ = bed.D.InjectMouseMove(inside);
        bed.Frames(10);
        Assert.Same(tip, bed.D.ShownTooltip);

        // A press inside does not close it.
        _ = bed.D.InjectMouseDown(inside, MouseButton.Left);
        _ = bed.D.InjectMouseUp(inside, MouseButton.Left);
        Assert.Same(tip, bed.D.ShownTooltip);

        // Off both: gone after the grace.
        _ = bed.D.InjectMouseMove(new Float2(20.0f, 280.0f));

        // 0.2 s.
        bed.Frames(2);
        Assert.Same(tip, bed.D.ShownTooltip);
        bed.Frames(2);
        Assert.Null(bed.D.ShownTooltip);
    }

    [Fact]
    public void ARightReleaseAsksTheNodeThereAndUpShiftF10AsksTheFocusedOne()
    {
        Bed bed = new Bed();
        Button button = new Button
        {
            Size = new Float2(30.0f, 20.0f),
        };

        bed.Child.AddChild(button);
        int asked = 0;
        Float2 at = new Float2(0.0f, 0.0f);
        _ = bed.Panel.AddEventListener(EventType.ContextMenu, e =>
        {
            ++asked;
            at = ((MouseEvent)e).Position;
            e.Handled = true;
        });

        _ = bed.D.InjectMouseDown(new Float2(10.0f, 10.0f), MouseButton.Right);
        Assert.Equal(0, asked);
        _ = bed.D.InjectMouseUp(new Float2(10.0f, 10.0f), MouseButton.Right);
        Assert.Equal(1, asked);
        Assert.True(Near(at.X, 10.0f));
        button.RequestFocus();
        _ = bed.D.InjectKeyDown((uint)KeyCode.F10, Events.KeyModShift);
        Assert.Equal(2, asked);

        // The focused node's bottom-left.
        Assert.True(Near(at.Y, 20.0f));
    }

    [Fact]
    public void ALongPressAsksForOneUntakenItShowsTheTooltipAndNoClickFollows()
    {
        Bed bed = new Bed();
        Button button = new Button
        {
            Size = new Float2(30.0f, 20.0f),
        };

        bed.Child.AddChild(button);
        int clicks = 0;
        button.SetOnClick(() => ++clicks);
        _ = bed.D.InjectTouchDown(1, new Float2(10.0f, 10.0f));

        // 0.3 s.
        bed.Frames(3);
        Assert.Null(bed.D.ShownTooltip);
        bed.Frames(3);

        // Nobody opened a menu: the tooltip.
        Assert.NotNull(bed.D.ShownTooltip);
        Assert.Equal("The panel", bed.Shown);
        _ = bed.D.InjectTouchUp(1, new Float2(10.0f, 10.0f));
        Assert.Equal(0, clicks);

        // A finger that moves is a drag, not a long press.
        _ = bed.D.InjectTouchDown(1, new Float2(10.0f, 10.0f));
        _ = bed.D.InjectTouchMove(1, new Float2(60.0f, 60.0f));
        bed.Frames(8);
        Assert.Null(bed.D.ShownTooltip);
        _ = bed.D.InjectTouchUp(1, new Float2(60.0f, 60.0f));
    }

    [Fact]
    public void ATextFieldsContextMenuOffersCutCopyPasteAndSelectAllLitWhereTheyDoSomething()
    {
        Bed bed = new Bed();
        TextField field = new TextField
        {
            Position = new Float2(0.0f, 150.0f),
            Size = new Float2(200.0f, 24.0f),
        };

        bed.Root.AddChild(field);
        field.Text = "hello";
        _ = bed.D.InjectMouseDown(new Float2(20.0f, 160.0f), MouseButton.Right);
        _ = bed.D.InjectMouseUp(new Float2(20.0f, 160.0f), MouseButton.Right);
        Menu? menu = field.ContextMenu;
        Assert.NotNull(menu);
        Assert.True(menu.IsOpen);
        Assert.Same(field, menu.Parent);
        Assert.Equal(4, menu.ItemCount);

        // Nothing selected, no clipboard: only select all is lit. The menu's children are Cut, Copy,
        // Paste, a separator, then Select all.
        {
            MenuItem? ItemAt(int index) => menu.GetChildAt(index) as MenuItem;
            Assert.NotNull(ItemAt(0));
            Assert.NotNull(ItemAt(1));
            Assert.NotNull(ItemAt(2));
            Assert.NotNull(ItemAt(4));
            Assert.False(ItemAt(0)!.Enabled, "Cut");
            Assert.False(ItemAt(1)!.Enabled, "Copy");
            Assert.False(ItemAt(2)!.Enabled, "Paste");
            Assert.Equal("Select all", ItemAt(4)!.Text);
            Assert.True(ItemAt(4)!.Enabled);
        }

        menu.Close();
        field.SelectAll();
        _ = bed.D.InjectMouseDown(new Float2(20.0f, 160.0f), MouseButton.Right);
        _ = bed.D.InjectMouseUp(new Float2(20.0f, 160.0f), MouseButton.Right);
        Assert.True(menu.IsOpen);

        // Its Cut runs the field's command, and the menu closes, focus back on the field.
        MenuItem? cut = menu.GetChildAt(0) as MenuItem;
        Assert.NotNull(cut);
        Assert.Equal("Cut", cut.Text);
        Assert.True(cut.Enabled);
        _ = cut.HandleActivate();
        Assert.Equal(0, field.Text.Length);
        Assert.False(menu.IsOpen);
        Assert.True(field.IsFocused);
    }
}
