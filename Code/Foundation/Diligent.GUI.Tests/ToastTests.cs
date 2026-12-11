using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.VG;
using Xunit;

namespace Diligent.GUI.Tests;

/// A bridge that keeps what it is told to say, and how.
internal sealed class ToastNarrator : IAccessibilityBridge
{
    public List<string> Said { get; } = [];

    public List<AnnouncePriority> Priorities { get; } = [];

    public bool IsListening => true;

    public void Update(AccessTreeUpdate update)
    {
    }

    public void Announce(ReadOnlySpan<char> text, AnnouncePriority priority)
    {
        Said.Add(text.ToString());
        Priorities.Add(priority);
    }
}

/// A toast host over an 800 by 600 root, its announcements told to a narrator.
internal sealed class ToastBed
{
    public ToastBed()
    {
        Root = SceneFixtures.NewScene(800.0f, 600.0f);
        Host = new ToastHost();
        Narrator = new ToastNarrator();

        Root.AddChild(Host);
        Root.Context.AccessibilityBridge = Narrator;
        Frame(0.0f);
    }

    public SceneRoot Root { get; }

    public ToastHost Host { get; }

    public ToastNarrator Narrator { get; }

    public EventDispatcher D => Root.EventDispatcher;

    /// `request` as a text toast of `severity` (its title `title`).
    public static ToastRequest Text(ToastRequest request, string message,
        ToastSeverity severity = ToastSeverity.Info, string title = "")
    {
        request.Message = message;
        request.Title = title;
        request.Severity = severity;
        return request;
    }

    public static Float2 Middle(Node node)
    {
        Rect r = node.ScreenBounds;
        return new Float2(r.X + (r.Width * 0.5f), r.Y + (r.Height * 0.5f));
    }

    public void Frame(float seconds = 0.016f)
    {
        Root.Context.Update(SceneFixtures.Seconds(seconds));
        Root.UpdateLayout();
    }
}

/// Toasts: a host's cards, by severity, staying their time on the GUI's clock (an error until
/// closed), paused while hovered; a key replacing and counting; four shown and the rest waiting; a
/// widget's content, or bare; actions; posts from another thread waiting for the host's frame;
/// each shown toast announced.
///
/// ALL ELEVEN CASES OF THE BEEF SUITE.
public class ToastTests
{
    private static bool Near(float a, float b) => TextFixtures.Near(a, b);

    [Fact]
    public void AHostMarkupPlaces()
    {
        Node? made = MarkupFixtures.Load("<Panel><ToastHost/></Panel>");
        Assert.NotNull(made);
        Assert.Equal(1, made.ChildCount);
        Assert.IsType<ToastHost>(made.GetChildAt(0));
    }

    [Fact]
    public void ACardWithItsTitleMessageAndSeverityAtTheBottomEndAnnouncedItsCloseButtonTakesItAway()
    {
        ToastBed bed = new ToastBed();
        List<ulong> posted = [];
        List<string> gone = [];
        bed.Host.SetOnPosted((id, card) => posted.Add(id));
        bed.Host.SetOnDismissed((id, byUser) => gone.Add(
            string.Create(CultureInfo.InvariantCulture,
                $"{id} {(byUser ? "user" : "time")}")));

        ulong shown = bed.Host.Post(ToastBed.Text(new ToastRequest(), "Saved the scene",
            ToastSeverity.Success, "Saved"));

        bed.Frame();
        ToastCard? card = bed.Host.GetCard(shown);
        Assert.NotNull(card);
        Assert.True(card.HasClass("success"));
        Assert.NotNull(card.TitlePart);
        Assert.Equal("Saved", card.TitlePart.Text);
        Assert.Equal("Saved the scene", card.MessagePart!.Text);
        Assert.Null(card.CountPart);
        Assert.Single(posted);
        Assert.Equal(shown, posted[0]);
        Assert.Single(bed.Narrator.Said);
        Assert.Equal("Saved: Saved the scene", bed.Narrator.Said[0]);
        Assert.Equal(AnnouncePriority.Polite, bed.Narrator.Priorities[0]);

        // At the bottom end, inside its padding; the host itself lets the pointer through.
        Rect at = card.ScreenBounds;
        Assert.True(Near(at.Right, 800.0f - 16.0f));
        Assert.True(Near(at.Bottom, 600.0f - 16.0f));
        Assert.False(bed.Host.HitTestVisible);

        Assert.NotNull(card.CloseButton);
        Float2 close = ToastBed.Middle(card.CloseButton);
        bed.D.InjectMouseMove(close);
        bed.D.InjectMouseDown(close, MouseButton.Left);
        bed.D.InjectMouseUp(close, MouseButton.Left);
        Assert.False(bed.Host.IsShown(shown));
        Assert.Single(gone);
        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"{shown} user"), gone[0]);

        // Still a child, never taken off inside the click that closed it.
        Assert.True(card.IsLeaving);
        Assert.Same(bed.Host, card.Parent);
        bed.Frame(0.2f);
        Assert.Null(card.Parent);
    }

    [Fact]
    public void EachSeverityStaysItsTimeOnTheGUIsClockAnErrorUntilClosedHoveringAToastPausesThem()
    {
        ToastBed bed = new ToastBed();
        ulong info = bed.Host.Post(ToastBed.Text(new ToastRequest(), "Info"));
        ulong warning = bed.Host.Post(ToastBed.Text(new ToastRequest(), "Careful",
            ToastSeverity.Warning));

        ulong error = bed.Host.Post(ToastBed.Text(new ToastRequest(), "Broken",
            ToastSeverity.Error));

        ToastRequest rich = ToastBed.Text(new ToastRequest(), "the [b]fur[/b] material",
            ToastSeverity.Info, "Missing");

        rich.Rich = true;
        ulong richId = bed.Host.Post(rich);

        // Said without its markup.
        Assert.Equal("Missing: the fur material", bed.Narrator.Said[^1]);
        Assert.True(bed.Host.GetCard(richId)!.MessagePart!.Rich);

        ToastRequest brief = ToastBed.Text(new ToastRequest(), "Brief");
        brief.Duration = 2.0f;
        ulong shortOne = bed.Host.Post(brief);
        Assert.Equal(AnnouncePriority.Polite, bed.Narrator.Priorities[^1]);

        // The error interrupts.
        Assert.Equal(AnnouncePriority.Assertive, bed.Narrator.Priorities[2]);

        bed.Frame(2.5f);
        Assert.False(bed.Host.IsShown(shortOne));

        // 5.1 s.
        bed.Frame(2.6f);
        Assert.False(bed.Host.IsShown(info));
        Assert.True(bed.Host.IsShown(warning));

        // 8.1 s.
        bed.Frame(3.0f);
        Assert.False(bed.Host.IsShown(warning));
        bed.Frame(100.0f);
        Assert.True(bed.Host.IsShown(error));
        Assert.Equal("Broken", bed.Narrator.Said[2]);

        // The pointer on a toast: none of them counts down.
        bed.Host.SetDefaultDuration(ToastSeverity.Info, 1.0f);
        Assert.True(Near(bed.Host.GetDefaultDuration(ToastSeverity.Info), 1.0f));
        ulong next = bed.Host.Post(ToastBed.Text(new ToastRequest(), "Next"));
        bed.Frame();
        bed.D.InjectMouseMove(ToastBed.Middle(bed.Host.GetCard(error)!));
        Assert.True(bed.Host.IsPaused);
        bed.Frame(5.0f);
        Assert.True(bed.Host.IsShown(next));
        bed.D.InjectMouseMove(new Float2(10.0f, 10.0f));
        Assert.False(bed.Host.IsPaused);
        bed.Frame(1.5f);
        Assert.False(bed.Host.IsShown(next));
    }

    [Fact]
    public void APostWithTheKeyOfOneShownReplacesItAndCountsItItsTimeAgain()
    {
        ToastBed bed = new ToastBed();
        ToastRequest first = ToastBed.Text(new ToastRequest(), "Cooking 10%");
        first.Key = "cook";
        ulong id = bed.Host.Post(first);
        bed.Frame(4.0f);

        ToastRequest again = ToastBed.Text(new ToastRequest(), "Cooking 60%");
        again.Key = "cook";
        ulong second = bed.Host.Post(again);
        Assert.NotEqual(id, second);
        bed.Frame();
        Assert.Equal(1, bed.Host.ShownCount);

        ToastCard? card = bed.Host.GetCard(id);
        Assert.NotNull(card);
        Assert.Equal(2u, card.Count);
        Assert.Equal("Cooking 60%", card.MessagePart!.Text);
        Assert.NotNull(card.CountPart);
        Assert.Equal("×2", card.CountPart.Text);

        // 4 s after the replacement: still there.
        bed.Frame(4.0f);
        Assert.True(bed.Host.IsShown(id));
    }

    [Fact]
    public void FourShownAtOnceTheRestWaitingTheirTurnAWaitingOneReplacedByItsKeyToo()
    {
        ToastBed bed = new ToastBed();
        bed.Host.MaxShown = 2;
        ulong a = bed.Host.Post(ToastBed.Text(new ToastRequest(), "a", ToastSeverity.Error));
        ulong b = bed.Host.Post(ToastBed.Text(new ToastRequest(), "b", ToastSeverity.Error));
        ToastRequest c1 = ToastBed.Text(new ToastRequest(), "c1", ToastSeverity.Error);
        c1.Key = "c";
        ulong c = bed.Host.Post(c1);
        ToastRequest c2 = ToastBed.Text(new ToastRequest(), "c2", ToastSeverity.Error);
        c2.Key = "c";
        _ = bed.Host.Post(c2);
        Assert.Equal(2, bed.Host.ShownCount);
        Assert.Equal(1, bed.Host.WaitingCount);
        Assert.True(bed.Host.IsWaiting(c));

        // The waiting one is said when it shows.
        Assert.Equal(2, bed.Narrator.Said.Count);

        Assert.True(bed.Host.Dismiss(a));
        bed.Frame();
        Assert.True(bed.Host.IsShown(b));
        ToastCard? card = bed.Host.GetCard(c);
        Assert.NotNull(card);
        Assert.Equal("c2", card.MessagePart!.Text);
        Assert.Equal(2u, card.Count);
        Assert.Equal(0, bed.Host.WaitingCount);

        // Newest at the bottom.
        Assert.True(card.ScreenBounds.Y > bed.Host.GetCard(b)!.ScreenBounds.Y);
        Assert.False(bed.Host.Dismiss(a));
        bed.Host.DismissAll();
        Assert.Equal(0, bed.Host.ShownCount);
    }

    [Fact]
    public void AWidgetForItsContentInTheCardOrBareActionsRunAndCloseItTwoAtMost()
    {
        ToastBed bed = new ToastBed();
        Label content = new Label
        {
            Text = "rich",
            AccessLabel = "Export finished",
        };

        ToastRequest rich = new ToastRequest
        {
            Content = content,
        };

        ulong withContent = bed.Host.Post(rich);
        ToastCard? card = bed.Host.GetCard(withContent);
        Assert.NotNull(card);
        Assert.Same(content, card.Content);
        Assert.Null(card.MessagePart);
        Assert.NotNull(card.CloseButton);
        Assert.Equal("Export finished", card.Announcement);

        Label banner = new Label();
        ToastRequest bare = new ToastRequest
        {
            Content = banner,
            Bare = true,
            Announcement = "Achievement: first steps",
        };

        ulong bareId = bed.Host.Post(bare);
        card = bed.Host.GetCard(bareId);
        Assert.NotNull(card);
        Assert.True(card.HasClass("bare"));
        Assert.Null(card.CloseButton);
        Assert.Equal(1, card.ChildCount);
        Assert.Equal("Achievement: first steps", bed.Narrator.Said[^1]);

        List<string> pressed = [];
        ToastRequest withActions = ToastBed.Text(new ToastRequest(), "Exported",
            ToastSeverity.Success);

        withActions.Actions.Add(new ToastAction("reveal", "Reveal", ""));
        withActions.Actions.Add(new ToastAction("open", "Open", ""));
        withActions.Actions.Add(new ToastAction("third", "Third", ""));
        ulong acted = bed.Host.Post(withActions, action => pressed.Add(action.Id));

        // A script's `activate`, bubbling from the action's button with its id.
        List<string> activated = [];
        _ = bed.Host.AddEventListener(EventType.ItemActivate, e =>
        {
            if (e.Target is UIWidget from)
            {
                activated.Add(from.Id);
            }
        });

        card = bed.Host.GetCard(acted);
        Assert.NotNull(card);
        Assert.Equal(2, card.ActionCount);
        Assert.Equal("Reveal", card.ActionAt(0).Text);
        bool byUser = false;
        bed.Host.SetOnDismissed((id, user) => byUser = user);
        Assert.Equal("reveal", card.ActionAt(0).Id);
        _ = card.ActionAt(0).HandleActivate();
        Assert.Single(pressed);
        Assert.Equal("reveal", pressed[0]);
        Assert.Single(activated);
        Assert.Equal("reveal", activated[0]);
        Assert.False(bed.Host.IsShown(acted));
        Assert.True(byUser);
    }

    [Fact]
    public void PostedFromAnotherThreadItWaitsForTheHostsFrameItsWidgetMadeOnTheGUIsThread()
    {
        ToastBed bed = new ToastBed();
        int gui = Environment.CurrentManagedThreadId;
        int madeOn = 0;
        ulong id = 0;
        Thread worker = new Thread(() =>
        {
            ToastRequest request = new ToastRequest
            {
                Severity = ToastSeverity.Warning,
                Announcement = "Cook finished with warnings",
            };

            id = bed.Host.PostFromAnyThread(request, () =>
            {
                madeOn = Environment.CurrentManagedThreadId;
                return new Label();
            });
        });

        worker.Start();
        worker.Join();
        Assert.NotEqual(0u, id);
        Assert.False(bed.Host.IsShown(id));
        Assert.Equal(0, madeOn);
        bed.Frame();
        ToastCard? card = bed.Host.GetCard(id);
        Assert.NotNull(card);
        Assert.NotNull(card.Content);
        Assert.Equal(gui, madeOn);
        Assert.True(card.HasClass("warning"));
    }

    [Fact]
    public void AnIdleHostAsksForNoFramesAPostAsksForOneFromAnotherThreadTooAndNoneOnceItHasGone()
    {
        ToastBed bed = new ToastBed();
        VGContext canvas = new VGContext();

        // A host's frame: tick, lay out, ask whether a frame is needed, draw.
        bool Frame(float seconds)
        {
            bed.Frame(seconds);
            bool needed = bed.Root.NeedsFrame();
            canvas.Clear();
            bed.Root.DrawFrame(new DrawContext(canvas));
            return needed;
        }

        for (int i = 0; i < 3; i++)
        {
            _ = Frame(0.016f);
        }

        // Its clock runs, but nothing shows, so nothing is drawn.
        Assert.False(Frame(0.016f));
        Assert.False(Frame(0.016f));

        ulong id = 0;
        Thread worker = new Thread(() =>
        {
            ToastRequest request = ToastBed.Text(new ToastRequest(), "Saved");
            request.Duration = 0.1f;

            // Leaves at once when its time is up.
            request.Classes = "still";
            id = bed.Host.PostFromAnyThread(request);
        });

        worker.Start();
        worker.Join();

        // The post shows at the next update and asks for the frame.
        Assert.True(Frame(0.016f));
        Assert.True(bed.Host.IsShown(id));
        for (int i = 0; (i < 20) && (bed.Host.ChildCount != 0); i++)
        {
            _ = Frame(0.05f);
        }

        Assert.False(bed.Host.IsShown(id));
        _ = Frame(0.016f);
        Assert.False(Frame(0.016f));
    }

    [Fact]
    public void UnderTheThemeItsTextWrapsAtTheCardsWidthAPathLongerThanALineBrokenInsideIt()
    {
        ToastBed bed = new ToastBed();
        CachedFont font = new CachedFont(new MockFont(), null!);
        ulong id = bed.Host.Post(ToastBed.Text(new ToastRequest(),
            "Content/Models/Characters/Fox/Hoooooooooooooooooooo is not in the asset tree, so the"
            + " bar stays where it was.",
            ToastSeverity.Warning, "No such folder"));

        ToastCard? card = bed.Host.GetCard(id);
        Assert.NotNull(card);

        // The theme says how a toast's text wraps.
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(styles, Theme.DefaultThemeCSS);
        styles.ApplyTree(bed.Root);
        card.EditLayoutStyle(s => s.Width = LayoutLength.Px(240.0f));
        card.MessagePart!.Font = font;
        card.TitlePart!.Font = font;
        bed.Frame();
        Label message = card.MessagePart;
        Assert.True(message.ScreenBounds.Right <= (card.ScreenBounds.Right + 0.5f));

        // Three lines and more, not one running past the card.
        Assert.True(message.Size.Y >= 36.0f);
        card.MessagePart.Font = null;
        card.TitlePart.Font = null;
    }

    [Fact]
    public void ItEntersEnteringAndFadesInThroughTheSheetsTransitionARequestsClassChoosesHow()
    {
        ToastBed bed = new ToastBed();
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(styles, Theme.DefaultThemeCSS);

        // A style pass runs over this GUI: a toast plays its entrance.
        styles.ApplyTree(bed.Root);
        ToastRequest request = ToastBed.Text(new ToastRequest(), "Hello");
        request.Classes = "pop celebrate";
        request.Key = "hello";
        ulong id = bed.Host.Post(request);
        ToastCard? card = bed.Host.GetCard(id);
        Assert.NotNull(card);
        Assert.True(card.HasClass("pop"));
        Assert.True(card.HasClass("celebrate"));
        Assert.True(card.IsEntering);

        // Styled so by the theme: unseen, its transition's start.
        styles.ApplyTree(bed.Root);
        Assert.True(Near(card.Alpha, 0.0f));

        // Its first style shown: :entering goes.
        bed.Root.Context.Update(TimeSpan.Zero);
        Assert.False(card.IsEntering);

        // Restyled, it fades in over the theme's 0.15 s, from where it was.
        styles.ApplyTree(bed.Root);
        Assert.True(Near(card.Alpha, 0.0f));
        bed.Root.Context.Update(SceneFixtures.Seconds(0.07));
        Assert.True(card.Alpha > 0.05f);
        Assert.True(card.Alpha < 0.95f);
        bed.Root.Context.Update(SceneFixtures.Seconds(0.2));
        Assert.True(Near(card.Alpha, 1.0f));

        // Replaced by its key with another class: the old ones go.
        ToastRequest again = ToastBed.Text(new ToastRequest(), "Hello again");
        again.Key = "hello";
        again.Classes = "still";
        _ = bed.Host.Post(again);
        Assert.True(card.HasClass("still"));
        Assert.False(card.HasClass("pop"));
        Assert.False(card.HasClass("celebrate"));
    }

    [Fact]
    public void DismissedItFadesOutThroughTheSheetsTransitionAndGoesWhenThatEndsAStillOneAtTheNextUpdate()
    {
        ToastBed bed = new ToastBed();
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(styles, Theme.DefaultThemeCSS);
        styles.ApplyTree(bed.Root);

        void Frame(double seconds)
        {
            bed.Root.Context.Update(SceneFixtures.Seconds(seconds));
            styles.ApplyTree(bed.Root);
        }

        ulong id = bed.Host.Post(ToastBed.Text(new ToastRequest(), "Fading"));
        ToastCard? card = bed.Host.GetCard(id);
        Assert.NotNull(card);

        // In, and settled.
        for (int i = 0; i < 4; i++)
        {
            Frame(0.1);
        }

        Assert.True(Near(card.Alpha, 1.0f));
        Assert.True(bed.Host.Dismiss(id));
        Assert.True(card.IsLeaving);
        Assert.Equal(0, bed.Host.ShownCount);

        // :leaving shown: the fade starts.
        Frame(0.0);
        Frame(0.07);

        // Still fading.
        Assert.Same(bed.Host, card.Parent);
        Assert.True(card.Alpha < 0.95f);
        Frame(0.2);
        Assert.Null(card.Parent);

        ToastRequest still = ToastBed.Text(new ToastRequest(), "Still");
        still.Classes = "still";
        ulong quiet = bed.Host.Post(still);
        ToastCard? quietCard = bed.Host.GetCard(quiet);
        Assert.NotNull(quietCard);
        Frame(0.0);
        Frame(0.0);
        Assert.True(bed.Host.Dismiss(quiet));

        // Nothing moves it: the style pass lets it go.
        Frame(0.0);
        Frame(0.0);
        Assert.Null(quietCard.Parent);
    }
}
