using System;
using System.Globalization;
using Diligent.Core;
using Diligent.GUI;

namespace Diligent.Samples.GUISandbox;

// The pages' behaviour that their scripts held. Each page's markup came with a pages/<id>.as the
// Beef ran through the GUI's script surface; this port runs no scripts, so what those files did is
// here, one method a page, wired once when the pages load. The .as files stay in the data beside
// the markup, unread, as menu.as does (see ShowcaseMenu.cs, whose translation table covers these
// too). The translation, beyond that table:
//   node.On("click", f)               -> Button.SetOnClick, so a key and a repeat activate it too;
//                                        on anything else, AddEventListener(EventType.MouseClick)
//   node.On(name, f), f returning true -> AddEventListener of the name's EventType, Handled set
//   node.Bind("Text", f)              -> Node.Bind, an effect that runs again when what it read
//                                        changes (a range's Value, a field's Text, the data model)
//   node.Tween(p, to, s, easing)      -> Node.Animate
//   Gui.DefineCommand / OnCommand     -> GUIContext.DefineCommand / Node.OnCommand
public sealed partial class GUISandboxApp
{
    private void WirePageScripts()
    {
        Node shell = m_shellNode!;
        WireControlsPage(shell);
        WireInputPage(shell);
        WireMenusPage(shell);
        WireMotionPage(shell);
        WireTextPage(shell);
        WireBindingPage(shell);
        WireNavigationPage(shell);
    }

    private double DataNumber(string name)
    {
        _ = GuiValue.TryNumber(m_gui!.Data.Get(name), out double value);
        return value;
    }

    private void AddToData(string name, double by)
    {
        _ = GuiValue.TryNumber(m_gui!.Data.Peek(name), out double value);
        _ = m_gui.Data.Set(name, value + by);
    }

    private static void OnClick(Node root, string id, System.Action click)
    {
        if (root.FindElement(id) is ButtonBase button)
        {
            button.SetOnClick(click);
        }
    }

    private static void Listen(Node root, string id, EventType type, EventCallback callback)
    {
        _ = root.FindElement(id)?.AddEventListener(type, callback);
    }

    private static string Whole(double value) =>
        ((int)System.Math.Round(value, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture);

    // === Controls ===

    // The buttons count into the GUI's data (a label shows {{clicks}}); the log and the tabs grow
    // when asked; the captions follow the sliders and the field.
    private void WireControlsPage(Node shell)
    {
        OnClick(shell, "controls-add", () => AddToData("clicks", 1));
        OnClick(shell, "controls-add5", () => AddToData("clicks", 5));
        OnClick(shell, "controls-reset", () => m_gui!.Data.Set("clicks", 0));
        OnClick(shell, "controls-repeat", () => AddToData("clicks", 1));
        OnClick(shell, "controls-press", () => AddToData("clicks", 1));

        int logLines = 0;
        Node? log = shell.FindElement("controls-log");
        OnClick(shell, "controls-log-add", () =>
        {
            ++logLines;
            Label line = new Label
            {
                Text = string.Create(CultureInfo.InvariantCulture, $"Line {logLines} arrived"),
            };

            line.AddClass("scroll-line");
            _ = log?.AddChild(line);
        });

        int addedTabs = 0;
        TabView? tabs = ById<TabView>(shell, "controls-tabs");
        OnClick(shell, "controls-tab-add", () =>
        {
            if (tabs == null)
            {
                return;
            }

            ++addedTabs;
            Node page = tabs.AddPage(string.Create(CultureInfo.InvariantCulture, $"Added {addedTabs}"));
            Label body = new Label
            {
                Text = "A page added by the code.",
            };

            body.AddClass("caption");
            _ = page.AddChild(body);
        });

        Slider? slider = ById<Slider>(shell, "controls-slider");
        Slider? vertical = ById<Slider>(shell, "controls-vertical");
        Slider? stepped = ById<Slider>(shell, "controls-stepped");
        Slider? freq = ById<Slider>(shell, "controls-freq");
        TextField? field = ById<TextField>(shell, "controls-field");

        if ((shell.FindElement("controls-ranges") is Label ranges)
            && (vertical != null) && (stepped != null) && (freq != null))
        {
            _ = ranges.Bind(() => ranges.Text = string.Create(CultureInfo.InvariantCulture,
                $"vertical {(int)vertical.Value}, stepped {(int)stepped.Value} of 10, exponential {(int)freq.Value} Hz"));
        }

        if (slider != null)
        {
            if (shell.FindElement("controls-progress") is ProgressBar progress)
            {
                _ = progress.Bind(() => progress.Value = slider.Value);
            }

            if (shell.FindElement("controls-slider-value") is Label sliderText)
            {
                _ = sliderText.Bind(() => sliderText.Text = Whole(slider.Value * 100) + "%");
            }
        }

        if ((field != null) && (shell.FindElement("controls-echo") is Label echo))
        {
            _ = echo.Bind(() =>
            {
                string text = field.Text;
                echo.Text = (text.Length == 0) ? "(the echo follows the field)" : "echo: " + text;
            });
        }
    }

    // === Input ===

    // The clickable card counts the clicks that reach it (the button's stop at the button); the
    // pad shows where it was pressed and how many presses of a run that was; the glass over a
    // button lets clicks through (pointer-events: none); the canvas says what was dropped on it;
    // the viewer turns two fingers' gestures into its picture's transform.
    private void WireInputPage(Node shell)
    {
        DataModel data = m_gui!.Data;
        foreach (string name in (string[])["cardClicks", "buttonClicks", "padX", "padY", "padClicks", "glassClicks"])
        {
            _ = data.Set(name, 0.0);
        }

        _ = data.Set("paint", "nothing yet");

        Listen(shell, "input-click-card", EventType.MouseClick, e => AddToData("cardClicks", 1));
        OnClick(shell, "input-card-button", () => AddToData("buttonClicks", 1));
        OnClick(shell, "input-under-glass", () => AddToData("glassClicks", 1));

        Node? pad = shell.FindElement("input-pad");
        _ = pad?.AddEventListener(EventType.MouseDown, e =>
        {
            MouseEvent press = (MouseEvent)e;
            Float2 local = pad.ConvertToNodeSpace(press.Position);
            _ = data.Set("padX", (double)(int)local.X);
            _ = data.Set("padY", (double)(int)local.Y);
            _ = data.Set("padClicks", (double)press.ClickCount);
            e.Handled = true;
        });

        Listen(shell, "input-canvas", EventType.Drop, e =>
        {
            DragEvent drop = (DragEvent)e;
            string what = (drop.Payload.Label.Length != 0)
                ? drop.Payload.Label
                : (drop.Payload.Value?.ToString() ?? string.Empty);
            _ = data.Set("paint", what + " (" + drop.Effect.ToString().ToLowerInvariant() + ")");
            e.Handled = true;
        });

        // Where the last gesture left the picture, and each gesture on top of it.
        Node? viewer = shell.FindElement("input-viewer");
        Node? photo = shell.FindElement("input-photo");
        double viewX = 0;
        double viewY = 0;
        double viewScale = 1;
        double viewTurn = 0; // degrees

        void ShowView(double x, double y, double scale, double turn)
        {
            _ = photo?.Animate("transform", string.Create(CultureInfo.InvariantCulture,
                $"translate({x}px, {y}px) rotate({turn}deg) scale({scale})"), 0.0f, "linear");
            _ = data.Set("viewer", string.Create(CultureInfo.InvariantCulture,
                $"Scale {Whole(scale * 100)}%, turned {(int)turn} degrees, moved {(int)x}, {(int)y}"));
        }

        const double Degrees = 57.29578;
        if (viewer != null)
        {
            _ = viewer.AddEventListener(EventType.GestureChange, e =>
            {
                GestureEvent g = (GestureEvent)e;
                ShowView(viewX + g.Translation.X, viewY + g.Translation.Y, viewScale * g.Scale,
                    viewTurn + (g.Rotation * Degrees));
                e.Handled = true;
            });

            _ = viewer.AddEventListener(EventType.GestureEnd, e =>
            {
                GestureEvent g = (GestureEvent)e;
                viewX += g.Translation.X;
                viewY += g.Translation.Y;
                viewScale *= g.Scale;
                viewTurn += g.Rotation * Degrees;
                ShowView(viewX, viewY, viewScale, viewTurn);
                e.Handled = true;
            });

            // Back where it was.
            _ = viewer.AddEventListener(EventType.GestureCancel, e =>
            {
                ShowView(viewX, viewY, viewScale, viewTurn);
                e.Handled = true;
            });
        }

        OnClick(shell, "input-viewer-reset", () =>
        {
            viewX = 0;
            viewY = 0;
            viewScale = 1;
            viewTurn = 0;
            ShowView(viewX, viewY, viewScale, viewTurn);
        });

        _ = data.Set("viewer", "Scale 100%, turned 0 degrees, moved 0, 0");
    }

    // === Menus and windows ===

    // The menus written in markup say what was picked: an item's `activate` bubbles, through its
    // menu to what opened it, so one listener on the section hears them all, the item's id naming
    // it. And what the code builds itself: a menu of sixty items, longer than the window, which
    // scrolls; a window of its own; and a toast it fills in and posts.
    private void WireMenusPage(Node shell)
    {
        static string IdOf(Event e) => (e.Target as UIWidget)?.Id ?? string.Empty;

        Label? markupSaid = ById<Label>(shell, "menus-markup-said");
        Listen(shell, "menus-markup", EventType.ItemActivate, e =>
        {
            if (markupSaid != null)
            {
                markupSaid.Text = "Picked from markup: " + IdOf(e);
            }

            e.Handled = true;
        });

        // A menu longer than the window: it scrolls.
        Node? longButton = shell.FindElement("menus-long");
        Label? longSaid = ById<Label>(shell, "menus-long-said");
        if (longButton is ButtonBase opener)
        {
            Menu longMenu = new Menu();
            for (int i = 1; i <= 60; ++i)
            {
                MenuItem item = new MenuItem
                {
                    Text = string.Create(CultureInfo.InvariantCulture, $"Item {i}"),
                    Id = string.Create(CultureInfo.InvariantCulture, $"item {i}"),
                };

                _ = longMenu.AddChild(item);
            }

            _ = longMenu.AddEventListener(EventType.ItemActivate, e =>
            {
                if (longSaid != null)
                {
                    longSaid.Text = "Picked from the long menu: " + IdOf(e);
                }

                e.Handled = true;
            });

            _ = opener.AddChild(longMenu);
            opener.SetOnClick(() => longMenu.OpenBelow(opener, opener));
        }

        // A window of the page's own, built when first asked; closed, it opens again.
        Window? pageWindow = null;
        OnClick(shell, "menus-script-window", () =>
        {
            if (pageWindow == null)
            {
                pageWindow = new Window
                {
                    Size = new Float2(320.0f, 160.0f),
                    Title = "From the page's code",
                    Font = m_font,
                };

                Label text = new Label
                {
                    Text = "The page's code built this window and its text.",
                    Font = m_font,
                    WhiteSpace = TextWhiteSpace.Normal,
                };

                text.AddClass("text");
                _ = pageWindow.Content.AddChild(text);
            }

            if (!pageWindow.IsOpen)
            {
                pageWindow.Open(m_root!);
            }
        });

        // A toast the code fills in and posts, its action heard as an `activate`.
        Label? toastSaid = ById<Label>(shell, "toast-said");
        OnClick(shell, "toast-script", () =>
        {
            ToastRequest request = new ToastRequest
            {
                Title = "From the page's code",
                Message = "The page's code filled in this request and posted it.",
                Severity = ToastSeverity.Success,
                Classes = "pop",
            };

            request.AddAction("again", "Again", string.Empty);
            _ = m_toasts!.Post(request);
        });

        _ = m_toasts!.AddEventListener(EventType.ItemActivate, e =>
        {
            if ((IdOf(e) == "again") && (toastSaid != null))
            {
                toastSaid.Text = "The code heard its toast's action: again.";
            }
        });
    }

    // === Motion ===

    // A level's end, played with tweens. The card fades in and springs from small to its size; a
    // sequence waits, pops each gem (a fade beside an ease-out-back scale, together), fills the
    // score bar while a label bound to it counts, then slides a toast in, waits and slides it out.
    // Every tween gives its start, so playing again starts over from the same place.
    private void WireMotionPage(Node shell)
    {
        Node? card = shell.FindElement("motion-card");
        Node? bar = shell.FindElement("motion-score-bar");
        Node? toast = shell.FindElement("motion-toast");
        Node?[] gems =
        [
            shell.FindElement("motion-gem-1"), shell.FindElement("motion-gem-2"), shell.FindElement("motion-gem-3"),
        ];

        if ((card == null) || (bar == null) || (toast == null) || (Array.IndexOf(gems, null) >= 0))
        {
            return;
        }

        static TweenGroup Pop(Node gem) => new TweenParallel()
            .Add(gem.CreateTween("opacity", "1", 0.2f, "linear").From("0"))
            .Add(gem.CreateTween("transform", "rotate(45deg) scale(1)", 0.35f, "ease-out-back")
                .From("rotate(45deg) scale(0.2)"));

        void Play()
        {
            _ = card.Animate("opacity", "1", 0.25f, "ease-out").From("0");
            _ = card.SpringTo("transform", "scale(1)", 260.0f, 14.0f, 1.0f).From("scale(0.6)");
            foreach (Node? gem in gems)
            {
                // Hidden until popped.
                _ = gem!.Animate("opacity", "0", 0.0f, "linear");
            }

            _ = bar.Animate("value", "0", 0.0f, "linear");
            _ = toast.Animate("opacity", "0", 0.0f, "linear");
            card.Play(new TweenSequence()
                .Wait(0.35f)
                .Add(Pop(gems[0]!))
                .Add(Pop(gems[1]!))
                .Add(Pop(gems[2]!))
                .Add(bar.CreateTween("value", "100", 1.2f, "ease-out-cubic").From("0"))
                .Add(new TweenParallel()
                    .Add(toast.CreateTween("opacity", "1", 0.25f, "linear").From("0"))
                    .Add(toast.CreateTween("transform", "translate(0, 0)", 0.4f, "ease-out-back")
                        .From("translate(120px, 0)")))
                .Wait(1.6f)
                .Add(new TweenParallel()
                    .Add(toast.CreateTween("opacity", "0", 0.3f, "linear"))
                    .Add(toast.CreateTween("transform", "translate(120px, 0)", 0.3f, "ease-in-cubic"))));
        }

        OnClick(shell, "motion-replay", Play);

        if ((bar is ProgressBar scoreBar) && (shell.FindElement("motion-score") is Label score))
        {
            _ = score.Bind(() => score.Text = "Score " + Whole(scoreBar.Value * 125));
        }
    }

    // === Text ===

    // The rich text's links and the field's events, shown through the GUI's data.
    private void WireTextPage(Node shell)
    {
        DataModel data = m_gui!.Data;
        int inputs = 0;
        int changes = 0;
        int submits = 0;

        void ShowEvents(string last)
        {
            _ = data.Set("fieldEvents", string.Create(CultureInfo.InvariantCulture,
                $"input {inputs}, change {changes}, submit {submits}{((last.Length == 0) ? string.Empty : ": " + last)}"));
        }

        _ = data.Set("linkText", "Click a link: it is reported as a link event with its id.");
        ShowEvents(string.Empty);

        Listen(shell, "text-rich", EventType.Link, e =>
        {
            _ = data.Set("linkText", "link: " + ((LinkEvent)e).Link);
            e.Handled = true;
        });

        Listen(shell, "text-field", EventType.Input, e =>
        {
            ++inputs;
            ShowEvents(string.Empty);
        });

        Listen(shell, "text-field", EventType.Changed, e =>
        {
            ++changes;
            ShowEvents("committed");
        });

        Listen(shell, "text-field", EventType.Submit, e =>
        {
            ++submits;
            ShowEvents("submitted");
        });
    }

    // === Data binding ===

    // The percentage label follows a function of the GUI's volume.
    private void WireBindingPage(Node shell)
    {
        if (shell.FindElement("binding-percent") is Label percent)
        {
            _ = percent.Bind(() => percent.Text = Whole(DataNumber("volume") * 100) + "%");
        }
    }

    // === Navigation and commands ===

    // The editor panel handles "demo.cut", so the Cut button (bound to the command) is lit only
    // while focus is inside it; Ctrl+X runs it there through a binding in the "editor" key context.
    private void WireNavigationPage(Node shell)
    {
        Command cut = m_gui!.DefineCommand("demo.cut");
        cut.Label = "Cut";
        _ = shell.FindElement("navigation-editor")?.OnCommand("demo.cut",
            (ref CommandEvent e) => AddToData("cuts", 1));
        _ = m_gui.Keymap.Bind("ctrl-x", "demo.cut", "editor");
    }
}
