using System;
using System.Collections.Generic;
using System.Globalization;

namespace Diligent.GUI;

// Toasts: short notices that leave by themselves, one host for a game and an editor alike. A
// ToastHost is a widget the application places over a window: only its cards take the pointer, and
// a toast never takes the focus. A request is a message (and a title), or a widget for its content
// in the host's card, or `Bare`, the application's card alone; a severity (info, success, warning,
// error: colour and icon the sheet's), up to two actions, a duration and a key. Info and success
// stay 5 s, a warning 8 s, an error until closed, each the host's to change; hovering or focusing a
// toast pauses them all. A post with the key of one shown replaces it and counts it (a burst of one
// error, or a progress toast updated), four show at once and the rest wait. Posts may come from any
// thread: they wait in the host until its next frame, a widget made there by a function, since
// widgets do not cross threads. A card enters and leaves through the core's Enter and Leave
// (`:entering`, `:leaving`), so the sheet's transitions play and a dismissed card goes once its
// exit has ended; a request's classes choose how (the theme's slide, `pop`, `still`, a game's own;
// reduced motion only fades). Each shown toast is announced, an error interrupting. The host keeps
// no history: it tells the application each toast posted and gone, for a log or a bell. A request
// is a value (no callbacks in it), so a script fills one in as code does and posts it; an action's
// button sends `activate` with the action's id, as a menu item does, beside the callback code may
// pass with the post.
//
// TOASTHOSTDETAIL IS GONE WITH REFERENCE COUNTING. Its one member, Hold, swapped a reference in a
// field; here a field assignment is the whole of it, so the type has nothing left to hold.
//
// ITS TWO SCRIPT ENTRIES GO WITH SCRIPTING. The Beef had PostScript and PostContentScript, both
// [Scriptable] aliases that gave a script a way to post a request it could fill in and a Node it
// could make; Post takes both already, so with no scripting there is nothing left for them to do.
//
// TOASTREQUEST IS NOT COUNTED EITHER. The Beef's was IScriptCounted so a script could own one
// while code owned another plainly; the collector makes both the same object with no count to
// keep, which is also why its Content needs no reference of its own.

public enum ToastSeverity : byte
{
    Info,
    Success,
    Warning,
    Error,
}

/// ToastSeverity's name, which the Beef wrote as a free function.
public static class ToastSeverities
{
    public static string Name(this ToastSeverity severity) => severity switch
    {
        ToastSeverity.Success => "success",
        ToastSeverity.Warning => "warning",
        ToastSeverity.Error => "error",
        _ => "info",
    };
}

/// A button on a toast. Pressed, it closes the toast, runs its command (if it names one), calls
/// the post's callback with it, and sends `activate` with its id from its button (a script's). A
/// class: it owns its text; Set copies another.
public partial class ToastAction
{
    public ToastAction()
    {
    }

    public ToastAction(ReadOnlySpan<char> id, ReadOnlySpan<char> text, ReadOnlySpan<char> command)
    {
        Id = id.ToString();
        Text = text.ToString();
        Command = command.ToString();
    }

    public string Id { get; set; } = string.Empty;

    public string Text { get; set; } = string.Empty;

    public string Command { get; set; } = string.Empty;

    public void Set(ToastAction other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Id = other.Id;
        Text = other.Text;
        Command = other.Command;
    }
}

/// Told the action pressed on a toast.
public delegate void ToastActionCallback(ToastAction action);

/// Makes a toast's content, on the GUI's thread.
public delegate UIWidget? ToastContentMaker();

/// What a toast shows and how long. A class: it owns its text and its actions; Set copies another
/// deeply.
public partial class ToastRequest
{
    public string Title { get; set; } = string.Empty;

    public string Message { get; set; } = string.Empty;

    /// The message is the core's rich text.
    public bool Rich { get; set; }

    /// No card: the content alone, its lifetime and place still the host's (a game's banner).
    public bool Bare { get; set; }

    /// Said to a screen reader; empty: the title and message, else the content's name.
    public string Announcement { get; set; } = string.Empty;

    public ToastSeverity Severity { get; set; } = ToastSeverity.Info;

    /// Two at most (the rest are not shown).
    public List<ToastAction> Actions { get; } = [];

    /// Seconds it stays; below 0: its severity's default; 0: until closed.
    public float Duration { get; set; } = -1.0f;

    /// A post with the key of one shown or waiting replaces it and counts it; empty: none.
    public string Key { get; set; } = string.Empty;

    /// Classes on its card (space-separated): how it comes and goes, as the sheet says (the
    /// theme's `pop` and `still`, a game's own), or any look the sheet gives them.
    public string Classes { get; set; } = string.Empty;

    /// Its content instead of the title and message, in the host's card (the GUI's thread only; a
    /// post from another thread passes a function that makes it).
    public UIWidget? Content { get; set; }

    /// Adds an action (a script's way: a list's element added there is a copy). An empty command:
    /// none.
    public void AddAction(ReadOnlySpan<char> id, ReadOnlySpan<char> text,
        ReadOnlySpan<char> command) => Actions.Add(new ToastAction(id, text, command));

    public void Set(ToastRequest other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Title = other.Title;
        Message = other.Message;
        Rich = other.Rich;
        Content = other.Content;
        Bare = other.Bare;
        Announcement = other.Announcement;
        Severity = other.Severity;
        Actions.Clear();
        foreach (ToastAction action in other.Actions)
        {
            ToastAction copy = new ToastAction();
            copy.Set(action);
            Actions.Add(copy);
        }

        Duration = other.Duration;
        Key = other.Key;
        Classes = other.Classes;
    }
}

/// One toast (`toast`, with its severity's class): a card holding its parts, or bare. Its host
/// fills it.
public partial class ToastCard : UIWidget
{
    internal readonly List<Button> ActionButtons = [];
    internal readonly List<ToastAction> ActionItems = [];

    internal ulong CardToastId;
    internal ToastSeverity CardSeverity = ToastSeverity.Info;
    internal string CardKey = string.Empty;
    internal string CardAnnouncement = string.Empty;
    internal uint CardCount = 1;
    internal float CardRemaining;

    // Taken off the stack: leaving (the core's Leave), gone once its exit ends.
    internal bool CardDismissed;

    // Its request's.
    internal string CardRequestClasses = string.Empty;

    internal UIWidget? CardBody;
    internal Label? CardTitle;
    internal Label? CardMessage;
    internal Label? CardCountPart;
    internal UIWidget? CardContent;
    internal UIWidget? CardActionRow;
    internal ToastActionCallback? CardOnAction;
    internal Button? CardClose;

    public ToastCard()
    {
        Tag = "toast";
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Row;
                s.AlignItems = Align.Start;
                s.ColumnGap = 8.0f;
                s.Shrink = 0.0f;
            });
        }
    }

    public ulong ToastId => CardToastId;

    public ToastSeverity Severity => CardSeverity;

    public string Key => CardKey;

    /// How many posts it stands for (1, then each one its key replaced).
    public uint Count => CardCount;

    /// Seconds left (0 or less with a duration: going; below 0 when it stays until closed).
    public float Remaining => CardRemaining;

    public Label? TitlePart => CardTitle;

    public Label? MessagePart => CardMessage;

    public Label? CountPart => CardCountPart;

    public UIWidget? Content => CardContent;

    public Button? CloseButton => CardClose;

    public int ActionCount => ActionButtons.Count;

    /// What it says to a screen reader.
    public string Announcement => CardAnnouncement;

    public Button ActionAt(int index) => ActionButtons[index];
}

[GuiReflect(true)]
public partial class ToastHost : UIWidget
{
    public const int MaxActions = 2;

    // Shown, oldest first (leaving ones among them).
    private readonly List<ToastCard> m_cards = [];
    private readonly List<Waiting> m_waiting = [];

    // Posted from other threads, under m_lock.
    private readonly List<Incoming> m_incoming = [];

    // Guards m_incoming and m_lastId.
    private readonly object m_lock = new object();

    private readonly float[] m_defaults = [5.0f, 5.0f, 8.0f, 0.0f];

    private ulong m_lastId;
    private int m_maxShown = 4;

    // Its clock's action runs.
    private bool m_ticking;

    private System.Action<ulong, ToastCard>? m_onPosted;
    private System.Action<ulong, bool>? m_onDismissed;

    public ToastHost()
    {
        Tag = "toasthost";

        // Only its cards take the pointer.
        HitTestVisible = false;

        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s =>
            {
                // Over what holds it, its toasts at the bottom end.
                s.Placement = Diligent.GUI.Position.Absolute;
                s.Left = LayoutLength.Px(0.0f);
                s.Top = LayoutLength.Px(0.0f);
                s.Right = LayoutLength.Px(0.0f);
                s.Bottom = LayoutLength.Px(0.0f);
                s.Direction = FlexDirection.Column;
                s.JustifyContent = Justify.End;
                s.AlignItems = Align.End;
                s.RowGap = 8.0f;
                s.ZIndex = 1000;
            });

            Padding = new Thickness(16.0f, 16.0f, 16.0f, 16.0f);
        }
    }

    /// The toasts shown now, oldest first (one leaving not among them).
    [GuiProperty]
    public int ShownCount
    {
        get
        {
            int count = 0;
            foreach (ToastCard card in m_cards)
            {
                count += !card.CardDismissed ? 1 : 0;
            }

            return count;
        }
    }

    /// The toasts waiting.
    [GuiProperty]
    public int WaitingCount => m_waiting.Count;

    /// Whether their timers stand still now (the pointer or the focus on a toast).
    public bool IsPaused
    {
        get
        {
            foreach (ToastCard card in m_cards)
            {
                if (card.Hovered || card.IsFocusWithin)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// How many it shows at once (4); the rest wait.
    [GuiProperty]
    public int MaxShown
    {
        get => m_maxShown;
        set => m_maxShown = Diligent.Core.Math.Max(1, value);
    }

    /// The toast host in `node`'s GUI (its root's subtree), else null.
    public static ToastHost? Nearest(Node? node)
    {
        Node? root = node?.RootNode;
        return (root != null) ? FindUnder(root) : null;
    }

    /// Shows a toast, or queues it while as many as it shows already do; the GUI's thread.
    /// `onAction` hears the action pressed. The host copies `request` (the caller keeps it).
    public ulong Post(ToastRequest request, ToastActionCallback? onAction = null)
    {
        ulong id;
        lock (m_lock)
        {
            id = ++m_lastId;
        }

        KeepTicking();
        Place(id, request, onAction);
        return id;
    }

    /// Posts from any thread: it waits until the host's next frame. Its content, if any, comes
    /// from `makeContent`, called then on the GUI's thread (the request's `Content` is not taken).
    /// The host copies `request`.
    public ulong PostFromAnyThread(ToastRequest request, ToastContentMaker? makeContent = null,
        ToastActionCallback? onAction = null)
    {
        Incoming post = new Incoming();
        post.Request.Set(request);
        post.Request.Content = null;
        post.MakeContent = makeContent;
        post.OnAction = onAction;
        lock (m_lock)
        {
            post.Id = ++m_lastId;
            m_incoming.Add(post);
            return post.Id;
        }
    }

    /// Takes a toast away (shown or waiting); false when it is not there.
    public bool Dismiss(ulong id) => Remove(id, false);

    /// Takes every toast away.
    public void DismissAll()
    {
        while (m_waiting.Count != 0)
        {
            _ = Remove(m_waiting[0].Id, false);
        }

        for (int i = m_cards.Count; i-- > 0;)
        {
            if (!m_cards[i].CardDismissed)
            {
                _ = Remove(m_cards[i].CardToastId, false);
            }
        }
    }

    /// A shown toast's card (null when it is not shown).
    public ToastCard? GetCard(ulong id)
    {
        foreach (ToastCard card in m_cards)
        {
            if ((card.CardToastId == id) && !card.CardDismissed)
            {
                return card;
            }
        }

        return null;
    }

    public bool IsShown(ulong id) => GetCard(id) != null;

    public bool IsWaiting(ulong id)
    {
        foreach (Waiting waiting in m_waiting)
        {
            if (waiting.Id == id)
            {
                return true;
            }
        }

        return false;
    }

    /// Seconds a severity's toasts stay when a request does not say (0: until closed).
    public void SetDefaultDuration(ToastSeverity severity, float seconds) =>
        m_defaults[(int)severity] = Diligent.Core.Math.Max(0.0f, seconds);

    public float GetDefaultDuration(ToastSeverity severity) => m_defaults[(int)severity];

    /// Told each toast posted (once shown or queued; a replacement too), for a log.
    public void SetOnPosted(System.Action<ulong, ToastCard>? callback) => m_onPosted = callback;

    /// Told each toast gone: closed by the user (its close button or an action), or not.
    public void SetOnDismissed(System.Action<ulong, bool>? callback) => m_onDismissed = callback;

    /// Advances its toasts by `seconds` (the host's frame: the GUI's clock calls it).
    public void Tick(float seconds)
    {
        // What other threads posted, here on the GUI's thread.
        List<Incoming> incoming = [];
        lock (m_lock)
        {
            incoming.AddRange(m_incoming);
            m_incoming.Clear();
        }

        foreach (Incoming post in incoming)
        {
            if (post.MakeContent != null)
            {
                post.Request.Content = post.MakeContent();
            }

            ToastActionCallback? onAction = post.OnAction;

            // It moves to the toast.
            post.OnAction = null;
            Place(post.Id, post.Request, onAction);
        }

        bool paused = IsPaused;
        for (int i = m_cards.Count; i-- > 0;)
        {
            ToastCard card = m_cards[i];
            if (card.CardDismissed)
            {
                // Its exit ended: the core's Leave took it off.
                if (!ReferenceEquals(card.Parent, this))
                {
                    m_cards.RemoveAt(i);
                }

                continue;
            }

            if (paused || (card.CardRemaining < 0.0f))
            {
                continue;
            }

            card.CardRemaining -= seconds;
            if (card.CardRemaining <= 0.0f)
            {
                _ = Remove(card.CardToastId, false);
            }
        }

        ShowWaiting();
    }

    // Laid out once it is in a GUI: its clock starts there (an action runs only under a root).
    public override void OnLayout()
    {
        base.OnLayout();
        KeepTicking();
    }

    private static ToastHost? FindUnder(Node node)
    {
        if (node is ToastHost host)
        {
            return host;
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? child = node.GetChildAt(i);
            if (child == null)
            {
                continue;
            }

            ToastHost? found = FindUnder(child);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    // Each class of a space-separated list.
    private static void EachClass(ReadOnlySpan<char> classes, System.Action<string> each)
    {
        ReadOnlySpan<char> rest = ParseUtil.Trim(classes);
        while (rest.Length != 0)
        {
            int end = 0;
            while ((end < rest.Length) && (rest[end] != ' '))
            {
                end++;
            }

            each(rest[..end].ToString());
            rest = ParseUtil.Trim(rest[end..]);
        }
    }

    private void KeepTicking()
    {
        if (m_ticking || (ActionManager == null))
        {
            return;
        }

        m_ticking = true;

        // The host's clock runs for as long as the host, so it asks for no frames itself, or its
        // window would draw every frame with nothing changed. What it does (a card shown or
        // removed) invalidates as any change does.
        RunAction(new TickAction(
            elapsed =>
            {
                Tick((float)elapsed.TotalSeconds);
                return true;
            },
            false));
    }

    private float DurationOf(ToastRequest request)
    {
        float seconds = (request.Duration < 0.0f)
            ? m_defaults[(int)request.Severity]
            : request.Duration;

        // Below 0: until closed.
        return (seconds > 0.0f) ? seconds : -1.0f;
    }

    // Shows it, replaces the one with its key, or queues it. `request` is read (the caller keeps
    // it).
    private void Place(ulong id, ToastRequest request, ToastActionCallback? onAction)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Key.Length != 0)
        {
            foreach (ToastCard card in m_cards)
            {
                if (!card.CardDismissed
                    && string.Equals(card.CardKey, request.Key, StringComparison.Ordinal))
                {
                    uint count = card.CardCount + 1;
                    Fill(card, card.CardToastId, request, count, onAction);
                    m_onPosted?.Invoke(card.CardToastId, card);
                    Announce(card);
                    return;
                }
            }

            foreach (Waiting waiting in m_waiting)
            {
                if (string.Equals(waiting.Request.Key, request.Key, StringComparison.Ordinal))
                {
                    waiting.Request.Set(request);
                    waiting.OnAction = onAction;
                    waiting.Count++;
                    return;
                }
            }
        }

        if (ShownCount >= m_maxShown)
        {
            Waiting waiting = new Waiting
            {
                Id = id,
                OnAction = onAction,
            };

            waiting.Request.Set(request);
            m_waiting.Add(waiting);
            return;
        }

        Show(id, request, 1, onAction);
    }

    private void Show(ulong id, ToastRequest request, uint count, ToastActionCallback? onAction)
    {
        ToastCard card = new ToastCard();
        Fill(card, id, request, count, onAction);
        AddChild(card);

        // `:entering` for the sheet's entrance.
        card.Enter();

        m_cards.Add(card);
        m_onPosted?.Invoke(id, card);
        Announce(card);
    }

    private void ShowWaiting()
    {
        while ((m_waiting.Count != 0) && (ShownCount < m_maxShown))
        {
            Waiting next = m_waiting[0];
            m_waiting.RemoveAt(0);
            ToastActionCallback? onAction = next.OnAction;

            // It moves to the toast.
            next.OnAction = null;
            Show(next.Id, next.Request, next.Count, onAction);
        }
    }

    // Its parts from the request (a replacement's too, counted).
    private void Fill(ToastCard card, ulong id, ToastRequest request, uint count,
        ToastActionCallback? onAction)
    {
        card.CardToastId = id;
        card.CardCount = count;
        card.CardKey = request.Key;
        card.CardRemaining = DurationOf(request);
        card.RemoveClass(card.CardSeverity.Name());
        card.CardSeverity = request.Severity;
        card.AddClass(card.CardSeverity.Name());
        EachClass(card.CardRequestClasses, name => card.RemoveClass(name));
        card.CardRequestClasses = request.Classes;
        EachClass(card.CardRequestClasses, name => card.AddClass(name));
        if (request.Bare)
        {
            card.AddClass("bare");
        }
        else
        {
            card.RemoveClass("bare");
        }

        while (card.ChildCount != 0)
        {
            card.RemoveChild(card.GetChildAt(card.ChildCount - 1)!);
        }

        card.CardTitle = null;
        card.CardMessage = null;
        card.CardCountPart = null;
        card.CardClose = null;
        card.ActionButtons.Clear();
        card.ActionItems.Clear();
        card.CardOnAction = onAction;
        card.CardContent = request.Content;
        if (request.Bare && (card.CardContent != null))
        {
            card.AddChild(card.CardContent);
            card.CardAnnouncement = (request.Announcement.Length == 0)
                ? card.CardContent.AccessLabel
                : request.Announcement;

            return;
        }

        // The card: its mark (the sheet's colour and icon), its body, its count and close.
        UIWidget mark = new UIWidget
        {
            Tag = "toastmark",
            HitTestVisible = false,
        };

        card.AddChild(mark);

        UIWidget body = new UIWidget();
        card.CardBody = body;
        body.AddClass("body");
        body.EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Column;
            s.RowGap = 4.0f;
            s.Grow = 1.0f;
            s.Shrink = 1.0f;
            s.MinWidth = LayoutLength.Px(0.0f);
        });

        card.AddChild(body);
        string said = string.Empty;
        if (card.CardContent != null)
        {
            body.AddChild(card.CardContent);
        }
        else
        {
            if (request.Title.Length != 0)
            {
                card.CardTitle = new Label
                {
                    Text = request.Title,
                };

                card.CardTitle.AddClass("title");
                body.AddChild(card.CardTitle);
                said = request.Title;
            }

            card.CardMessage = new Label
            {
                Rich = request.Rich,
                Text = request.Message,
            };

            card.CardMessage.AddClass("message");
            body.AddChild(card.CardMessage);
            if ((said.Length != 0) && (request.Message.Length != 0))
            {
                said += ": ";
            }

            // A rich message without its markup.
            said += card.CardMessage.GetTextLayout().PlainText;
        }

        if (request.Announcement.Length != 0)
        {
            card.CardAnnouncement = request.Announcement;
        }
        else if (card.CardContent != null)
        {
            card.CardAnnouncement = card.CardContent.AccessLabel;
        }
        else
        {
            card.CardAnnouncement = said;
        }

        int actions = Diligent.Core.Math.Min(request.Actions.Count, MaxActions);
        if (actions > 0)
        {
            UIWidget row = new UIWidget();
            card.CardActionRow = row;
            row.AddClass("actions");
            row.EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Row;
                s.ColumnGap = 6.0f;
            });

            body.AddChild(row);
            for (int i = 0; i < actions; i++)
            {
                ToastAction action = request.Actions[i];
                Button button = new Button
                {
                    Text = action.Text,

                    // What its `activate` says.
                    Id = action.Id,
                };

                button.AddClass("action");
                ToastAction item = new ToastAction();
                item.Set(action);
                card.ActionItems.Add(item);
                if (action.Command.Length != 0)
                {
                    button.Command = action.Command;
                }

                ToastCard held = card;
                int at = i;
                button.SetOnClick(() =>
                {
                    ulong toast = held.CardToastId;
                    if (at >= held.ActionItems.Count)
                    {
                        return;
                    }

                    ToastAction pressed = new ToastAction();
                    pressed.Set(held.ActionItems[at]);
                    Button from = held.ActionButtons[at];
                    held.CardOnAction?.Invoke(pressed);

                    // A script's `activate`, as a menu item's: it bubbles, its id the action's.
                    ItemEvent activated = new ItemEvent(EventType.ItemActivate, from, at,
                        new ModelIndex());

                    from.RouteEvent(activated);
                    _ = Remove(toast, true);
                });

                row.AddChild(button);
                card.ActionButtons.Add(button);
            }
        }

        if (count > 1)
        {
            card.CardCountPart = new Label
            {
                Text = string.Create(CultureInfo.InvariantCulture, $"×{count}"),
            };

            card.CardCountPart.AddClass("count");
            card.AddChild(card.CardCountPart);
        }

        card.CardClose = new Button
        {
            Text = "×",
            AccessLabel = "Close",
        };

        card.CardClose.AddClass("close");
        ToastCard closing = card;
        card.CardClose.SetOnClick(() => Remove(closing.CardToastId, true));
        card.AddChild(card.CardClose);
    }

    private void Announce(ToastCard card)
    {
        if (card.CardAnnouncement.Length == 0)
        {
            return;
        }

        SceneRoot? scene = SceneRoot;
        scene?.Context.Announce(card.CardAnnouncement,
            (card.CardSeverity == ToastSeverity.Error)
                ? AnnouncePriority.Assertive
                : AnnouncePriority.Polite);
    }

    // Off the stack: a shown one leaves through the core's Leave (out of the pointer at once, a
    // child until its exit has ended, never inside the event that closed it), a waiting one at
    // once.
    private bool Remove(ulong id, bool byUser)
    {
        for (int i = 0; i < m_waiting.Count; i++)
        {
            if (m_waiting[i].Id == id)
            {
                m_waiting.RemoveAt(i);
                m_onDismissed?.Invoke(id, byUser);
                return true;
            }
        }

        foreach (ToastCard card in m_cards)
        {
            if ((card.CardToastId == id) && !card.CardDismissed)
            {
                card.CardDismissed = true;
                card.Leave();
                m_onDismissed?.Invoke(id, byUser);
                return true;
            }
        }

        return false;
    }

    private sealed partial class Incoming
    {
        public ulong Id { get; set; }

        public ToastRequest Request { get; } = new ToastRequest();

        public ToastContentMaker? MakeContent { get; set; }

        public ToastActionCallback? OnAction { get; set; }
    }

    private sealed partial class Waiting
    {
        public ulong Id { get; set; }

        public ToastRequest Request { get; } = new ToastRequest();

        public uint Count { get; set; } = 1;

        public ToastActionCallback? OnAction { get; set; }
    }
}
