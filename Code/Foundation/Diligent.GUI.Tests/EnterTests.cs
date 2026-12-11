using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

// Entering: Node.Enter puts a node in `:entering` while the sheet's entrance plays (a keyframe
// animation, or values it starts from), then moves it to its own style and tells `entered` once
// that has settled; a Leave cuts it short from where it is; and the GUI's clock may be capped so a
// hitch slows motion rather than skipping it.

/// A GUI (400 x 300) with a sheet a style pass has run over, and a card of class "card" not yet in
/// it, counting the `entered` it hears.
internal sealed class EnterBed
{
    public EnterBed(string css)
    {
        Root = SceneFixtures.NewScene(400.0f, 300.0f);
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css, sheet);
        Styles = new StyleManager
        {
            StyleSheet = sheet,
        };

        // A style pass runs over this GUI.
        Styles.ApplyTree(Root);
        Card = new UIWidget
        {
            Size = new Float2(100.0f, 40.0f),
        };

        Card.AddClass("card");
        _ = Card.AddEventListener(EventType.Entered, e => Entered++);
    }

    public SceneRoot Root { get; }

    public UIWidget Card { get; }

    public StyleManager Styles { get; }

    public int Entered { get; set; }

    /// One frame as a host runs it: the GUI's update, then the style pass.
    public void Frame(double seconds)
    {
        Root.Context.Update(SceneFixtures.Seconds(seconds));
        Styles.ApplyTree(Root);
    }

    /// The card arrives: added and entering before its first style.
    public void Arrive()
    {
        Root.AddChild(Card);
        Card.Enter();
    }
}

/// Entering: an entrance under `:entering`, then `entered` once it has settled.
///
/// ALL EIGHT CASES OF THE BEEF SUITE.
public class EnterTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    [Fact]
    public void AKeyframeEntrancePlaysUnderEnteringThenTheNodeHearsEntered()
    {
        EnterBed bed = new EnterBed(
            "@keyframes rise { from { opacity: 0; } to { opacity: 1; } }"
            + ".card:entering { animation: rise 0.4s linear; }");

        bed.Arrive();
        Assert.True(bed.Card.IsEntering);
        bed.Frame(0.0);
        Assert.True(Near(bed.Card.Alpha, 0.0f));
        bed.Frame(0.2);
        Assert.True(Near(bed.Card.Alpha, 0.5f));
        Assert.True(bed.Card.IsEntering);

        // It ends: :entering goes.
        bed.Frame(0.2);
        Assert.False(bed.Card.IsEntering);
        Assert.True(bed.Card.IsArriving);
        Assert.Equal(0, bed.Entered);

        // Its own style moved nothing: settled.
        bed.Frame(0.0);
        Assert.Equal(1, bed.Entered);
        Assert.False(bed.Card.IsArriving);
        Assert.True(Near(bed.Card.Alpha, 1.0f));
    }

    [Fact]
    public void ValuesEnteringStartsFromMoveToTheNodesOwnThroughItsTransitionAsStartingStyle()
    {
        EnterBed bed = new EnterBed(
            ".card { opacity: 1; transition: opacity 0.4s linear; }"
            + " .card:entering { opacity: 0; }");

        bed.Arrive();

        // Its first style: where it starts, with nothing to move from.
        bed.Frame(0.0);
        Assert.True(Near(bed.Card.Alpha, 0.0f));

        // :entering goes: toward its own.
        bed.Frame(0.0);
        Assert.False(bed.Card.IsEntering);
        bed.Frame(0.2);
        Assert.True(Near(bed.Card.Alpha, 0.5f));
        Assert.Equal(0, bed.Entered);
        bed.Frame(0.2);
        Assert.True(Near(bed.Card.Alpha, 1.0f));
        Assert.Equal(1, bed.Entered);
    }

    [Fact]
    public void WithNoEntranceInTheSheetItSettlesInACoupleOfUpdatesWithNoStylePassAtOnce()
    {
        EnterBed bed = new EnterBed(".card { opacity: 1; }");
        bed.Arrive();
        for (int i = 0; i < 3; i++)
        {
            bed.Frame(0.0);
        }

        Assert.Equal(1, bed.Entered);

        SceneRoot root = SceneFixtures.NewScene();
        UIWidget widget = new UIWidget();
        int heard = 0;
        _ = widget.AddEventListener(EventType.Entered, e => heard++);
        root.AddChild(widget);
        widget.Enter();
        Assert.Equal(1, heard);
        Assert.False(widget.IsArriving);
    }

    [Fact]
    public void ALeaveCutsTheEntranceShortAndLeavesFromWhereItIs()
    {
        EnterBed bed = new EnterBed(
            ".card { opacity: 1; transition: opacity 0.4s linear; }"
            + " .card:entering { opacity: 0; } .card:leaving { opacity: 0; }");

        bed.Arrive();
        bed.Frame(0.0);
        bed.Frame(0.0);

        // Half in.
        bed.Frame(0.2);
        Assert.True(Near(bed.Card.Alpha, 0.5f));
        bed.Card.Leave();
        Assert.False(bed.Card.IsArriving);
        bed.Frame(0.0);

        // From 0.5 toward 0, halfway.
        bed.Frame(0.2);
        Assert.True(Near(bed.Card.Alpha, 0.25f));
        bed.Frame(0.2);
        Assert.Null(bed.Card.Parent);
        Assert.Equal(0, bed.Entered);
    }

    [Fact]
    public void ACappedClockSlowsAHitchsMotionRatherThanSkippingIt()
    {
        EnterBed bed = new EnterBed(
            ".card { opacity: 1; transition: opacity 0.5s linear; } .card.dim { opacity: 0; }");

        bed.Root.AddChild(bed.Card);
        bed.Frame(0.0);
        bed.Root.Context.MaxClockStep = 0.1f;
        bed.Card.AddClass("dim");
        bed.Frame(0.0);

        // A one-second hitch moves it a tenth of a second.
        bed.Frame(1.0);
        Assert.True(Near(bed.Card.Alpha, 0.8f));
        Assert.True(Near(bed.Root.Context.MaxClockStep, 0.1f));
    }

    [Fact]
    public void APopupEntersEachTimeItOpens()
    {
        // A menu, a combo box's list, a tooltip or a dialog plays the sheet's entrance when it
        // opens, and again when it opens the next time (it left the tree between).
        EnterBed bed = new EnterBed(
            ".card { opacity: 1; transition: opacity 0.2s linear; }"
            + " .card:entering { opacity: 0; }");

        EventDispatcher d = bed.Root.EventDispatcher;
        for (int open = 0; open < 2; open++)
        {
            PopupOptions options = new PopupOptions
            {
                AnchorRect = new Rect(20.0f, 20.0f, 0.0f, 0.0f),
                HasAnchorRect = true,
            };

            d.OpenPopup(bed.Root, bed.Card, options);
            Assert.True(bed.Card.IsEntering);
            bed.Frame(0.0);
            Assert.True(Near(bed.Card.Alpha, 0.0f));
            bed.Frame(0.0);
            bed.Frame(0.1);
            Assert.True(Near(bed.Card.Alpha, 0.5f));
            bed.Frame(0.1);
            Assert.True(Near(bed.Card.Alpha, 1.0f));
            Assert.True(d.ClosePopup(bed.Card));
            bed.Frame(0.0);
        }

        Assert.Equal(2, bed.Entered);
    }

    [Fact]
    public void ADialogClosedPlaysItsExitOnTopThenGoesOpenedAgainMeanwhileItIsWhole()
    {
        // Closed, a modal window is out of the popups at once (input and IsOpen move on) and fades
        // on top, taking no input, until its exit ends; then it goes and hears it has. Menus close
        // at once.
        EnterBed bed = new EnterBed(
            ".card { opacity: 1; transition: opacity 0.2s linear; } .card:leaving { opacity: 0; }");

        Window dialog = new Window
        {
            Size = new Float2(120.0f, 80.0f),
        };

        dialog.AddClass("card");
        int closed = 0;
        dialog.SetOnClose(() => closed++);
        EventDispatcher d = bed.Root.EventDispatcher;

        dialog.OpenModal(bed.Root);
        bed.Frame(0.0);
        bed.Frame(0.0);
        Assert.True(dialog.IsOpen);
        dialog.Close();
        Assert.False(dialog.IsOpen);
        Assert.Equal(1, closed);
        Assert.Equal(0, d.PopupCount);

        // Still there, fading.
        Assert.Same(bed.Root, dialog.Parent);
        Assert.True(dialog.InTopLayer);
        Assert.True(dialog.IsTreeInert);
        bed.Frame(0.0);
        bed.Frame(0.1);
        Assert.True(Near(dialog.Alpha, 0.5f));
        bed.Frame(0.1);

        // The exit ended: it goes at the next drain.
        bed.Frame(0.0);
        bed.Frame(0.0);
        Assert.Null(dialog.Parent);
        Assert.False(dialog.InTopLayer);

        // Opened again halfway through its exit: whole and open, and it does not go.
        dialog.OpenModal(bed.Root);
        bed.Frame(0.0);
        bed.Frame(0.0);
        dialog.Close();
        bed.Frame(0.0);
        bed.Frame(0.1);
        dialog.OpenModal(bed.Root);
        Assert.True(dialog.IsOpen);
        Assert.False(dialog.IsLeaving);
        Assert.Equal(1, d.PopupCount);
        for (int i = 0; i < 4; i++)
        {
            bed.Frame(0.1);
        }

        Assert.Same(bed.Root, dialog.Parent);
        Assert.True(dialog.IsOpen);
        Assert.True(Near(dialog.Alpha, 1.0f));
    }

    [Fact]
    public void AMessageBoxShownFromAPageGoesBackThereOnceItsExitHasPlayed()
    {
        EnterBed bed = new EnterBed(
            "messagebox { opacity: 1; transition: opacity 0.2s linear; }"
            + " messagebox:leaving { opacity: 0; }");

        Panel page = new Panel();
        bed.Root.AddChild(page);
        MessageBox box = new MessageBox();
        page.AddChild(box);
        box.Configure("Delete?", "It goes to the trash.", MessageBox.Buttons.OkCancel);
        Assert.True(box.Show());
        bed.Frame(0.0);
        bed.Frame(0.0);

        // As Escape would.
        box.RequestClose();
        Assert.Equal("cancel", box.ResultName);

        // Fading over the root.
        Assert.Same(bed.Root, box.Parent);
        for (int i = 0; i < 5; i++)
        {
            bed.Frame(0.1);
        }

        // Home, unseen.
        Assert.Same(page, box.Parent);
        Assert.False(box.Displayed);
    }
}
