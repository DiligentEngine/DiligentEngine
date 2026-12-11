using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Gamekit.Tests;

/// The screen stack: push, pop, replace and clear; covering, blocking and pausing; focus per
/// screen; `back` from the keys and the pad; the lifecycle events; screens from markup and
/// documents.
///
/// SEVENTEEN OF THE BEEF SUITE'S EIGHTEEN CASES. The eighteenth lets go of a stack's last
/// reference and reads its screens off it, which the collector has no answer for: the Beef's
/// destructor cleared each screen's stack, and this port retired reference counting. PORT_STATUS
/// records it with the other element-lifetime cases.
public class ScreenStackTests
{
    private static bool Near(float a, float b) => GamekitFixtures.Near(a, b);

    [Fact]
    public void APushShowsOnTopAndTakesTheFocusABlockingTopMakesThoseUnderItInert()
    {
        Bed bed = new Bed();
        Screen title = Bed.MakeScreen("play");
        Screen pause = Bed.MakeScreen("resume", 200.0f);
        Assert.Same(title, bed.Stack.Push(title));
        Assert.Equal("play", bed.Focused);
        Assert.Same(pause, bed.Stack.Push(pause));
        Assert.Equal(2, bed.Stack.Count);
        Assert.Same(pause, bed.Stack.Top);
        Assert.Equal("resume", bed.Focused);
        Assert.True(title.IsInert);
        Assert.False(pause.IsInert);

        // Blocked, not covered: it still shows.
        Assert.True(title.Visible);

        bed.Layout();
        int clicks = 0;
        ((Button)title.GetChildAt(0)!).SetOnClick(() => clicks++);
        bed.D.InjectMouseDown(new Float2(20.0f, 20.0f), MouseButton.Left);
        bed.D.InjectMouseUp(new Float2(20.0f, 20.0f), MouseButton.Left);
        Assert.Equal(0, clicks);

        // On the stack already.
        Assert.Null(bed.Stack.Push(pause));
    }

    /// A hidden screen's handler that pops screens leaves the stack settled, not walked past its
    /// end: Settle walked the stack by index while a screenhidden handler popped three screens out
    /// from under it.
    [Fact]
    public void AHiddenScreensHandlerThatPopsScreensLeavesTheStackSettled()
    {
        Bed bed = new Bed();
        Screen a = Bed.MakeScreen("a");
        Screen b = Bed.MakeScreen("b");
        Screen c = Bed.MakeScreen("c");
        Screen d = Bed.MakeScreen("d");
        d.Covers = true;
        _ = bed.Stack.Push(a);
        _ = bed.Stack.Push(b);
        _ = bed.Stack.Push(c);

        bool popped = false;
        ScreenStack stack = bed.Stack;
        _ = c.AddNamedListener("screenhidden", e =>
        {
            if (popped)
            {
                return;
            }

            popped = true;
            _ = stack.Pop();
            _ = stack.Pop();
            _ = stack.Pop();
        });

        _ = bed.Stack.Push(d);
        Assert.True(popped);
        Assert.Same(a, bed.Stack.Top);
        Assert.True(a.Visible);
        Assert.False(a.IsCovered);
    }

    [Fact]
    public void APopRefocusesTheScreenUnderItWhereItsFocusWasACoveringScreenHidesThoseUnderIt()
    {
        Bed bed = new Bed();
        Screen menu = Bed.MakeScreen("first");
        Button second = new Button
        {
            Id = "second",
            Position = new Float2(10.0f, 60.0f),
            Size = new Float2(80.0f, 30.0f),
        };

        menu.AddChild(second);
        Log log = new Log();
        log.Watch(menu, "screenhidden", "screenrevealed");
        _ = bed.Stack.Push(menu);
        bed.Layout();
        _ = bed.D.MoveFocus(NavDirection.Down);
        Assert.Equal("second", bed.Focused);

        Screen options = Bed.MakeScreen("volume");
        options.Covers = true;
        _ = bed.Stack.Push(options);
        Assert.False(menu.Visible);
        Assert.True(menu.IsCovered);
        Assert.True(bed.Stack.Pop());
        Assert.True(menu.Visible);

        // Where it was, not its first.
        Assert.Equal("second", bed.Focused);
        Assert.Equal(2, log.Heard.Count);
        Assert.Equal("screenhidden", log.Heard[0]);
        Assert.Equal("screenrevealed", log.Heard[1]);
    }

    [Fact]
    public void AHUDThatDoesNotBlockLeavesTheGameScreenUnderItLive()
    {
        Bed bed = new Bed();
        Screen game = Bed.MakeScreen("world");
        Screen hud = new Screen
        {
            Blocks = false,
        };

        _ = bed.Stack.Push(game);
        _ = bed.Stack.Push(hud);
        Assert.False(game.IsInert);
        Assert.True(bed.Stack.WantsGameInput(new Float2(350.0f, 250.0f)));

        Screen pause = Bed.MakeScreen("resume");
        _ = bed.Stack.Push(pause);
        Assert.True(game.IsInert);
        Assert.True(hud.IsInert);
        Assert.False(bed.Stack.WantsGameInput(new Float2(350.0f, 250.0f)));
    }

    [Fact]
    public void BackPopsTheTopNeverTheLastNotOneThatKeepsItNotInTheFrameThatPushedIt()
    {
        Bed bed = new Bed();
        Screen title = Bed.MakeScreen("play");
        Screen options = Bed.MakeScreen("volume");
        _ = bed.Stack.Push(title);
        bed.Frame();
        bed.Escape();

        // The last stays.
        Assert.Equal(1, bed.Stack.Count);

        // And nothing took the back it did not use: a key routed to it is not taken (a phone's
        // platform takes it then).
        Assert.False(bed.Root.RunCommand(Keys.BackCommand));

        _ = bed.Stack.Push(options);

        // The frame that pushed it.
        bed.Escape();
        Assert.Equal(2, bed.Stack.Count);

        bed.Frame();
        bed.D.InjectPadButton(PadButton.East);
        Assert.Equal(1, bed.Stack.Count);
        Assert.Equal("play", bed.Focused);

        Screen keeps = Bed.MakeScreen("stay");
        keeps.Back = "none";
        _ = bed.Stack.Push(keeps);
        bed.Frame();
        bed.Escape();
        Assert.Same(keeps, bed.Stack.Top);
    }

    [Fact]
    public void TheTopScreensOwnBackHandlerTakesItBeforeTheStack()
    {
        Bed bed = new Bed();
        Screen game = Bed.MakeScreen("world");
        Screen pause = Bed.MakeScreen("resume");
        _ = bed.Stack.Push(game);
        bed.Frame();

        // The game screen's Escape opens the pause screen, rather than popping anything.
        ScreenStack stack = bed.Stack;
        _ = game.OnCommand(Keys.BackCommand, (ref CommandEvent command) => stack.Push(pause));
        bed.Escape();
        Assert.Same(pause, bed.Stack.Top);
        Assert.Equal(2, bed.Stack.Count);
        bed.Frame();

        // The pause screen has no handler: the stack pops it.
        bed.Escape();
        Assert.Same(game, bed.Stack.Top);
    }

    [Fact]
    public void AScreenWithNothingFocusableTakesTheFocusItselfSoBackAndItsCommandsStartThere()
    {
        Bed bed = new Bed();
        Screen title = Bed.MakeScreen("play");

        // Nothing focusable on it.
        Screen hud = new Screen();
        _ = bed.Stack.Push(title);
        _ = bed.Stack.Push(hud);
        Assert.Same(hud, bed.D.FocusNode);

        int paused = 0;
        _ = hud.OnCommand(Keys.BackCommand, (ref CommandEvent command) => paused++);
        bed.Frame();
        bed.Escape();

        // The HUD's own back: it opens a pause screen in a game.
        Assert.Equal(1, paused);
        Assert.Same(hud, bed.Stack.Top);
    }

    [Fact]
    public void APressOnAScreensEmptyAreaKeepsTheFocusSoBackStillReachesIt()
    {
        Bed bed = new Bed();
        Screen title = Bed.MakeScreen("play");
        Screen options = Bed.MakeScreen("volume");
        _ = bed.Stack.Push(title);
        _ = bed.Stack.Push(options);
        bed.Frame();
        bed.Layout();
        bed.D.InjectMouseDown(new Float2(300.0f, 250.0f), MouseButton.Left);
        bed.D.InjectMouseUp(new Float2(300.0f, 250.0f), MouseButton.Left);
        Assert.Equal("volume", bed.Focused);
        bed.Escape();
        Assert.Same(title, bed.Stack.Top);
    }

    [Fact]
    public void TheStackReportsThePauseTheGameDecidesWhatItMeans()
    {
        Bed bed = new Bed();
        List<bool> told = [];
        bed.Stack.SetOnPausedChanged(paused => told.Add(paused));
        Log log = new Log();
        log.Watch(bed.Stack, "pausechange");

        Screen game = Bed.MakeScreen("world");
        Screen pause = Bed.MakeScreen("resume");
        pause.Pauses = true;
        _ = bed.Stack.Push(game);
        Assert.False(bed.Stack.IsPaused);
        _ = bed.Stack.Push(pause);
        Assert.True(bed.Stack.IsPaused);
        _ = bed.Stack.Pop();
        Assert.False(bed.Stack.IsPaused);
        Assert.Equal(2, told.Count);
        Assert.True(told[0]);
        Assert.False(told[1]);
        Assert.Equal(2, log.Heard.Count);
        Assert.Equal("pausechange:paused", log.Heard[0]);
        Assert.Equal("pausechange:running", log.Heard[1]);
    }

    [Fact]
    public void LifecycleEventsReplaceAndClear()
    {
        Bed bed = new Bed();
        Screen a = Bed.MakeScreen("a");
        Screen b = Bed.MakeScreen("b");
        Screen c = Bed.MakeScreen("c");
        Log log = new Log();
        log.Watch(a, "screenenter", "screenshown", "screenleave");
        log.Watch(b, "screenenter", "screenleave");
        _ = bed.Stack.Push(a);
        _ = bed.Stack.Replace(b);
        Assert.Equal(1, bed.Stack.Count);
        Assert.Same(b, bed.Stack.Top);
        Assert.Null(a.Stack);

        // No style pass here: it goes at the next update.
        Assert.True(a.IsLeaving);
        bed.Frame();
        Assert.Null(a.Parent);

        _ = bed.Stack.Push(c);
        bed.Stack.Clear();
        Assert.Equal(0, bed.Stack.Count);
        Assert.Null(bed.Stack.Top);
        Assert.False(bed.Stack.Pop());
        Assert.Equal(5, log.Heard.Count);
        Assert.Equal("screenenter", log.Heard[0]);
        Assert.Equal("screenshown", log.Heard[1]);
        Assert.Equal("screenleave", log.Heard[2]);
        Assert.Equal("screenenter", log.Heard[3]);
        Assert.Equal("screenleave", log.Heard[4]);
    }

    [Fact]
    public void ContentThatIsNotAScreenIsPushedInOneAPoppedScreenWithAnExitStillDrawsOffTheStack()
    {
        Bed bed = new Bed();
        StyleManager styles = new StyleManager();
        GamekitFixtures.UseSheet(styles,
            "screen { opacity: 1; transition: opacity 0.5s linear; } screen:leaving { opacity: 0; }");

        styles.ApplyTree(bed.Root);
        Screen first = Bed.MakeScreen("first");
        _ = bed.Stack.Push(first);
        Label label = new Label();
        Screen? wrapped = bed.Stack.Push(label);
        Assert.NotNull(wrapped);
        Assert.Same(wrapped, label.Parent);
        styles.ApplyTree(bed.Root);
        Assert.True(bed.Stack.Pop());
        Assert.Equal(1, bed.Stack.Count);

        // Leaving: it still draws.
        Assert.Same(bed.Stack, wrapped.Parent);
        Assert.True(wrapped.IsLeaving);
        Assert.Equal("first", bed.Focused);
        styles.ApplyTree(bed.Root);
        for (int i = 0; i < 3; i++)
        {
            bed.Root.Context.Update(GamekitFixtures.Seconds(0.25));
            styles.ApplyTree(bed.Root);
        }

        Assert.Null(wrapped.Parent);
    }

    [Fact]
    public void FromMarkupTheScreensAStackHoldsArePushedInOrderADocumentIsLoadedFreshBoundToTheData()
    {
        ElementTypes.RegisterGuiElements();
        GamekitElements.Register();
        ElementSet elements = new ElementSet();
        MarkupLoader loader = new MarkupLoader(elements);
        Node? made = loader.LoadFromString(
            "<Screens><Screen id=\"game\" blocks=\"false\"/>"
            + "<Screen id=\"menu\" covers=\"true\" back=\"none\"/></Screens>");

        Assert.NotNull(made);
        ScreenStack? stack = made as ScreenStack;
        Assert.NotNull(stack);
        Assert.Equal(2, stack.Count);
        Assert.Equal("game", stack.At(0)!.Id);
        Assert.False(stack.At(0)!.Blocks);
        Assert.Equal("menu", stack.Top!.Id);
        Assert.True(stack.Top.Covers);
        Assert.False(stack.Top.PopsOnBack);
        Assert.True(stack.At(0)!.IsCovered);

        Bed bed = new Bed();
        Documents documents = new Documents();
        bed.Root.Context.ResourceProvider = documents;
        _ = bed.Root.Context.Data.Set("name", "Ada");
        Screen? first = bed.Stack.PushDocument("pause.xml");
        Screen? second = bed.Stack.PushDocument("pause.xml");
        Assert.NotNull(first);
        Assert.NotNull(second);

        // Fresh each time.
        Assert.NotSame(first, second);
        Assert.True(second.Pauses);
        Assert.True(bed.Stack.IsPaused);
        Assert.Equal("resume", bed.Focused);
        bed.Frame();
        Assert.Equal("Ada", ((Label)second.GetChildAt(1)!).Text);
        Assert.Null(bed.Stack.PushDocument("missing.xml"));
    }

    [Fact]
    public void APushedScreenIsEnteringWhileItsSheetsEntrancePlaysAndShownOnceItHas()
    {
        StyledBed bed = new StyledBed();
        Screen title = Bed.MakeScreen("play");
        Log log = new Log();
        log.Watch(title, "screenenter", "screenshown");
        _ = bed.Stack.Push(title);
        Assert.True(title.IsEntering);

        // It takes the focus at once, entrance or not.
        Assert.Equal("play", bed.Focused);

        bed.Frame(0.0);
        Assert.True(Near(title.Alpha, 0.0f));
        bed.Frame(0.0);
        bed.Frame(0.2);
        Assert.True(Near(title.Alpha, 0.5f));
        Assert.Single(log.Heard);
        bed.Frame(0.2);
        Assert.True(Near(title.Alpha, 1.0f));
        Assert.Equal(2, log.Heard.Count);
        Assert.Equal("screenshown", log.Heard[1]);
    }

    [Fact]
    public void APopDuringAnEntranceLeavesFromWhereItIsTheScreenUnderItShowsAndTakesTheFocusAtOnce()
    {
        StyledBed bed = new StyledBed();
        Screen title = Bed.MakeScreen("play");
        _ = bed.Stack.Push(title);
        for (int i = 0; i < 4; i++)
        {
            bed.Frame(0.2);
        }

        Screen options = Bed.MakeScreen("volume");
        options.Covers = true;
        Log log = new Log();
        log.Watch(options, "screenshown");
        _ = bed.Stack.Push(options);
        Assert.False(title.Visible);
        bed.Frame(0.0);
        bed.Frame(0.0);

        // Half in.
        bed.Frame(0.2);
        Assert.True(Near(options.Alpha, 0.5f));
        Assert.True(bed.Stack.Pop());

        // Shown as the cover starts leaving.
        Assert.True(title.Visible);
        Assert.Equal("play", bed.Focused);
        bed.Frame(0.0);
        bed.Frame(0.2);

        // From 0.5, not from 1.
        Assert.True(Near(options.Alpha, 0.25f));
        bed.Frame(0.2);
        Assert.Null(options.Parent);
        Assert.Empty(log.Heard);
    }

    [Fact]
    public void AReplaceOnAnEmptyStackPushesAndAScreenOnAStackIsNotReplacedIn()
    {
        Bed bed = new Bed();
        Screen a = Bed.MakeScreen("a");
        Assert.Same(a, bed.Stack.Replace(a));
        Assert.Equal(1, bed.Stack.Count);

        // On the stack already: the top stays.
        Assert.Null(bed.Stack.Replace(a));
        Assert.Same(a, bed.Stack.Top);
        Assert.False(a.IsLeaving);
        Assert.Null(bed.Stack.At(1));
        Assert.Null(bed.Stack.At(-1));
    }

    [Fact]
    public void AScreensBackReadsPopOrNoneAndAnyOtherWordPops()
    {
        Screen screen = new Screen();
        Assert.Equal("pop", screen.Back);
        screen.Back = "none";
        Assert.Equal("none", screen.Back);
        Assert.False(screen.PopsOnBack);
        screen.Back = "anything";
        Assert.Equal("pop", screen.Back);
        Assert.True(screen.PopsOnBack);
    }

    [Fact]
    public void AScreenLeavingPushedAgainIsWholeAgainOnTop()
    {
        StyledBed bed = new StyledBed();
        Screen title = Bed.MakeScreen("play");
        Screen options = Bed.MakeScreen("volume");
        _ = bed.Stack.Push(title);
        _ = bed.Stack.Push(options);
        bed.Frame(0.0);
        Assert.True(bed.Stack.Pop());
        Assert.True(options.IsLeaving);

        // Back before its exit ended.
        Assert.Same(options, bed.Stack.Push(options));
        Assert.False(options.IsLeaving);
        Assert.Same(bed.Stack, options.Parent);
        Assert.Same(bed.Stack, options.Stack);
        Assert.Equal(2, bed.Stack.Count);
        Assert.Equal("volume", bed.Focused);
    }

    [Fact]
    public void TheGamekitsElementsRegisterOnceUnderTheirTags()
    {
        GamekitElements.Register();

        // Again: nothing.
        GamekitElements.Register();
        Assert.Same(ScreenStack.StaticGuiType, ElementTypes.Find("Screens"));
        Assert.Same(Screen.StaticGuiType, ElementTypes.Find("Screen"));
        Assert.Same(Prompt.StaticGuiType, ElementTypes.Find("Prompt"));

        // A screen's, not the stack's.
        Assert.Null(ScreenStack.StaticGuiType.FindCss("covers"));
        Assert.NotNull(Screen.StaticGuiType.FindCss("covers"));
    }

    [Fact]
    public void ContentPushedWithoutAScreenOfItsOwnFillsTheScreenMadeForItAsAMenusScrimMust()
    {
        Bed bed = new Bed();

        // A panel sized by nothing of its own.
        UIWidget scrim = new UIWidget();
        UIWidget card = new UIWidget();
        card.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(120.0f);
            s.Height = LayoutLength.Px(60.0f);
        });

        scrim.AddChild(card);
        Assert.NotNull(bed.Stack.Push(scrim));
        bed.Layout();
        Assert.True(Near(scrim.Size.X, 400.0f));
        Assert.True(Near(scrim.Size.Y, 300.0f));

        // What it holds keeps its own size.
        Assert.True(Near(card.Size.X, 120.0f));
    }
}
