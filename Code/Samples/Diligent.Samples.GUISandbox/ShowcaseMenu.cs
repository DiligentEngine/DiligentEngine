using System;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.GUI;

namespace Diligent.Samples.GUISandbox;

// The showcase's behaviour: a game's main menu, its HUD and its pause menu on the gamekit's screen
// stack, played by mouse, keyboard or gamepad. The markup holds the widgets (menu.xml the frame,
// screens/ a document per screen) and menu.css their looks, entrances and exits; this pushes and
// pops the screens, wires each screen's buttons as it is pushed (fresh each time), runs the loading
// bar and, once loading is done, a stand-in game under the HUD: the score counting up, health
// draining and healing, the run's clock, and a pause screen on Escape, a pad's East or Start.
//
// WHERE THE BEEF RAN A SCRIPT, THIS IS C#. The Beef's menu.as did all of the below through the
// GUI's script surface, which this port leaves out with the rest of the scripting satellites. Every
// surface it used has a counterpart here, so the screens, the sheet, the gamekit, the prompts, the
// bindings, the data tween and the key capture are exercised exactly as they were; what is no
// longer exercised is the script surface itself. The translation, line for line:
//   Gui.SetText/SetNumber/GetNumber   -> the GUI's DataModel (the markup's {{values}})
//   Gui.Tr                            -> Localization.Text
//   Gui.KeyText                       -> Keys.ParseKeystroke then Keys.KeystrokeText
//   Gui.BindKey                       -> Keymap.Rebind, which replaces an action's old key in one
//                                        call where the script unbound it and bound the new one
//   Gui.CaptureKey                    -> EventDispatcher.CaptureNextKey
//   Gui.Tween(...).Whole(true)        -> GUIContext.AnimateData(...).Whole(true)
//   screen.Find(id).On("click", f)    -> FindElement(id) and SetOnClick
//   screen.On("screenleave", f)       -> AddNamedListener("screenleave", f)
//   screen.OnCommand("back", f)       -> Node.OnCommand, whose handler takes a ref CommandEvent
//   stack.Push("screens/x.xml")       -> ScreenStack.PushDocument, through the GUI's resources

/// The showcase's screens and its stand-in game, driven from the host rather than from a script.
public sealed class ShowcaseMenu
{
    private const string ScreensDir = "Samples/UI/showcase/screens/";

    /// The actions the Controls screen rebinds, and the key each one starts on.
    private static readonly string[] ActionNames = ["jump", "dash", "interact", "map"];

    private readonly string[] m_keys = ["space", "leftshift", "e", "m"];
    private readonly GUIContext m_gui;
    private readonly SceneRoot m_root;

    /// The menu's frame (#showcase), a layer of the sandbox's own root.
    private readonly Node m_frame;

    private ScreenStack? m_stack;

    /// The title over the menu's pages.
    private Node? m_stage;

    /// The game's HUD while a game runs (null otherwise).
    private Screen? m_hud;

    /// The Controls screen while it is up, for the listening button's class.
    private Screen? m_controls;

    private bool m_loadingNow;
    private double m_loadTime;

    /// Seconds from "Ready" to the HUD (-1: not waiting).
    private double m_untilGame = -1.0;
    private double m_gameTime;
    private double m_nextPoint;
    private int m_score;
    private bool m_popTurn;

    /// The action waiting for its key (-1: none).
    private int m_listening = -1;

    public ShowcaseMenu(GUIContext gui, SceneRoot root, Node frame)
    {
        ArgumentNullException.ThrowIfNull(gui);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(frame);

        m_gui = gui;
        m_root = root;
        m_frame = frame;
    }

    /// Whether a game is being played (the HUD is up).
    public bool InGame => m_hud != null;

    /// What the Beef's main() did: the stack and the stage found, Back in the game bound to pause,
    /// then the menu as it opens. False when the frame's markup has no stack.
    public bool Begin()
    {
        m_stack = m_frame.FindElement("screens") as ScreenStack;
        m_stage = m_frame.FindElement("stage");
        if (m_stack == null)
        {
            Console.Error.WriteLine("GUISandbox: the showcase has no screen stack");
            return false;
        }

        // Start pauses in the game. The handler is the menu's own: it is a modal layer of the
        // sandbox's root, and a command from inside it stops at its edge.
        _ = m_frame.OnCommand("pause", (ref CommandEvent command) => PauseCommand(ref command));
        _ = m_gui.Keymap.Bind("pad-start", "pause");
        Enter();
        return true;
    }

    /// The menu as it opens (the host calls this each time it shows the menu): the title screen
    /// alone, nothing left over from the last visit.
    public void Enter()
    {
        m_loadingNow = false;
        m_untilGame = -1.0;
        m_hud = null;
        (m_frame as UIWidget)?.RemoveClass("closing");
        m_stack?.Clear();
        ShowTitle();
    }

    /// The loading bar fills over two and a half seconds, then the game runs while it is not
    /// paused; true while there is more to do.
    public bool Update(double deltaTime)
    {
        if (m_untilGame >= 0.0)
        {
            m_untilGame -= deltaTime;
            if (m_untilGame < 0.0)
            {
                StartGame();
            }
        }

        if ((m_hud != null) && (m_stack != null) && !m_stack.IsPaused)
        {
            Play(deltaTime);
        }

        if (m_loadingNow)
        {
            m_loadTime += deltaTime;
            double progress = m_loadTime / 2.5;
            if (progress >= 1.0)
            {
                progress = 1.0;
                m_loadingNow = false;
                SetText("status", Tr("loading.ready"));

                // A moment on "Ready", then the game.
                m_untilGame = 0.6;
            }

            SetNumber("progress", progress);
        }

        return m_loadingNow || (m_untilGame >= 0.0) || (m_hud != null);
    }

    /// One of the menu's own actions by name, as `--menu-call` asks for it (a screenshot of a
    /// panel): the Beef called the script function of that name.
    public bool Call(string name)
    {
        switch (name)
        {
            case "onPlay":
                OnPlay();
                return true;
            case "onSettings":
                OnSettings();
                return true;
            case "onControls":
                OnControls();
                return true;
            case "onQuit":
                OnQuit();
                return true;
            case "onLeave":
                OnLeave();
                return true;
            default:
                return false;
        }
    }

    /// A key's text as a player reads it ("Space", "Shift"), for a Controls row.
    private static string KeyText(string name)
    {
        Keystroke? stroke = Keys.ParseKeystroke(name);
        if (!stroke.HasValue)
        {
            return name;
        }

        StringBuilder text = new StringBuilder();
        Keys.KeystrokeText(stroke.Value, text);
        return text.ToString();
    }

    /// A keystroke as the keymap spells it ("space", "ctrl-shift-s"), which is what a rebinding
    /// stores.
    private static string KeyName(Keystroke stroke)
    {
        StringBuilder text = new StringBuilder();
        Keys.KeystrokeName(stroke, text);
        return text.ToString();
    }

    private static void OnClick(Node? node, System.Action handler)
    {
        if (node is Button button)
        {
            button.SetOnClick(handler);
            return;
        }

        _ = node?.AddNamedListener("click", e => handler());
    }

    private string Tr(string key) => m_gui.Localization?.Text(key) ?? key;

    private void SetText(string name, string text) => _ = m_gui.Data.Set(name, text);

    private void SetNumber(string name, double value) => _ = m_gui.Data.Set(name, value);

    private double Number(string name)
    {
        _ = GuiValue.TryNumber(m_gui.Data.Peek(name), out double value);
        return value;
    }

    private bool Flag(string name) => m_gui.Data.Peek(name) is bool flag && flag;

    private Screen? Push(string name) =>
        m_stack?.PushDocument(string.Create(
            CultureInfo.InvariantCulture, $"{ScreensDir}{name}.xml"));

    private void PopScreen() => _ = m_stack?.Pop();

    // === The menu ===

    private void ShowTitle()
    {
        if (m_stage != null)
        {
            m_stage.Displayed = true;
        }

        Screen? title = Push("title");
        if (title == null)
        {
            return;
        }

        OnClick(title.FindElement("play"), OnPlay);
        OnClick(title.FindElement("settings-btn"), OnSettings);
        OnClick(title.FindElement("controls-btn"), OnControls);
        OnClick(title.FindElement("quit"), OnQuit);
    }

    private string VolumeText() => string.Create(
        CultureInfo.InvariantCulture, $"{(int)((Number("volume") * 100.0) + 0.5)}%");

    private string MusicText() => Tr(Flag("music") ? "settings.on" : "settings.off");

    private void OnSettings()
    {
        Screen? page = Push("settings");
        if (page == null)
        {
            return;
        }

        OnClick(page.FindElement("settings-back"), PopScreen);

        // Labels that follow the data through functions of it: no handler updates them. A Bind
        // body re-runs when a value it READ changes, which is why these read through Get.
        if (page.FindElement("volume-text") is Label volume)
        {
            _ = volume.Bind(() =>
            {
                _ = GuiValue.TryNumber(m_gui.Data.Get("volume"), out double level);
                volume.Text = string.Create(
                    CultureInfo.InvariantCulture, $"{(int)((level * 100.0) + 0.5)}%");
            });
        }

        if (page.FindElement("music-text") is Label music)
        {
            _ = music.Bind(() =>
            {
                bool on = m_gui.Data.Get("music") is bool flag && flag;
                music.Text = Tr(on ? "settings.on" : "settings.off");
            });
        }
    }

    // === Controls ===
    // Each action's key, bound to its command in the game's key context. Choosing one listens for
    // the next key or pad button (before the keymap and navigation see it); a key another action
    // had swaps over to it; Escape cancels.

    private void OnControls()
    {
        m_controls = Push("controls");
        if (m_controls == null)
        {
            return;
        }

        for (int i = 0; i < ActionNames.Length; i++)
        {
            int action = i;
            OnClick(
                m_controls.FindElement(
                    string.Create(CultureInfo.InvariantCulture, $"bind-{ActionNames[i]}")),
                () => Listen(action));
        }

        OnClick(m_controls.FindElement("controls-back"), PopScreen);
        SetText("controls-hint", Tr("controls.choose"));
        ShowKeys();
    }

    private void ShowKeys()
    {
        for (int i = 0; i < ActionNames.Length; i++)
        {
            SetText(
                string.Create(CultureInfo.InvariantCulture, $"key-{ActionNames[i]}"),
                KeyText(m_keys[i]));

            // Rebind, not Bind: it replaces whatever key ran this action in the game context,
            // which is what the script did in two calls (the old key unbound, the new one bound).
            _ = m_gui.Keymap.Rebind(
                m_keys[i],
                string.Create(CultureInfo.InvariantCulture, $"game.{ActionNames[i]}"),
                "game");
        }
    }

    private void Listen(int action)
    {
        if ((m_listening >= 0) || (m_controls == null))
        {
            return;
        }

        m_listening = action;
        (m_controls.FindElement(
            string.Create(CultureInfo.InvariantCulture, $"bind-{ActionNames[action]}"))
            as UIWidget)?.AddClass("listening");
        SetText(
            string.Create(CultureInfo.InvariantCulture, $"key-{ActionNames[action]}"),
            Tr("controls.press"));
        SetText("controls-hint", Tr("controls.keep") + KeyText(m_keys[action]));
        m_root.EventDispatcher?.CaptureNextKey(
            stroke => OnCapturedKey(KeyName(stroke)),
            () => OnCapturedKey(string.Empty));
    }

    private void OnCapturedKey(string pressed)
    {
        int action = m_listening;
        m_listening = -1;
        if ((action < 0) || (m_controls == null))
        {
            return;
        }

        (m_controls.FindElement(
            string.Create(CultureInfo.InvariantCulture, $"bind-{ActionNames[action]}"))
            as UIWidget)?.RemoveClass("listening");
        SetText("controls-hint", Tr("controls.choose"));
        if (pressed.Length != 0)
        {
            for (int i = 0; i < ActionNames.Length; i++)
            {
                if ((i != action) && (m_keys[i] == pressed))
                {
                    // Taken: the two swap.
                    m_keys[i] = m_keys[action];
                    SetText(
                        "controls-hint",
                        Tr("controls.swapped")
                            + Tr(string.Create(
                                CultureInfo.InvariantCulture, $"controls.{ActionNames[i]}")));
                }
            }

            m_keys[action] = pressed;
        }

        ShowKeys();
    }

    // === Loading ===

    private void OnPlay()
    {
        Screen? loading = Push("loading");
        if (loading == null)
        {
            return;
        }

        OnClick(loading.FindElement("loading-back"), PopScreen);

        // Back, or the game starting.
        _ = loading.AddNamedListener("screenleave", e => OnLoadingLeave());
        if (m_stage != null)
        {
            // The loading screen replaces the menu.
            m_stage.Displayed = false;
        }

        SetText("status", Tr("loading.loading"));
        SetNumber("progress", 0.0);
        m_loadTime = 0.0;
        m_loadingNow = true;
    }

    private void OnLoadingLeave()
    {
        m_loadingNow = false;
        m_untilGame = -1.0;
        if (m_stage != null)
        {
            // Back on the menu, unless the game took over.
            m_stage.Displayed = m_hud == null;
        }
    }

    // === Quit ===
    // The question opens over the menu, which stays where it is behind the dimmed glass; Stay and
    // Back pop it, the focus back on Quit.

    private void OnQuit()
    {
        Screen? question = Push("quit");
        if (question == null)
        {
            return;
        }

        OnClick(question.FindElement("confirm-yes"), OnLeave);
        OnClick(question.FindElement("confirm-no"), PopScreen);
    }

    private void OnLeave()
    {
        // The whole menu fades out; once `quit` is set and the fade has run, the host takes the
        // player back to where they came from (the sandbox).
        (m_frame as UIWidget)?.AddClass("closing");
        _ = m_gui.Data.Set("quit", true);
    }

    // === The game ===

    private void StartGame()
    {
        m_untilGame = -1.0;
        m_score = 0;
        m_gameTime = 0.0;
        m_nextPoint = 1.2;
        SetNumber("score", 0.0);
        SetNumber("health", 1.0);
        SetText("clock", "0:00");
        m_hud = null;

        // The menu and the loading screen leave as the HUD comes in.
        m_stack?.Clear();
        m_hud = Push("hud");
        if (m_stage != null)
        {
            m_stage.Displayed = false;
        }

        // In the game, Back pauses.
        _ = m_hud?.OnCommand("back", (ref CommandEvent command) => PauseCommand(ref command));
    }

    /// Pause (Back in the game, and Start): opens the pause screen over the HUD, or closes it.
    private void PauseCommand(ref CommandEvent command)
    {
        if ((m_hud == null) || (m_stack == null))
        {
            // Not in a game: someone else's, so it goes on past this handler.
            command.Propagate = true;
            return;
        }

        if (m_stack.IsPaused)
        {
            _ = m_stack.Pop();
            return;
        }

        Screen? pause = Push("pause");
        if (pause == null)
        {
            return;
        }

        OnClick(pause.FindElement("resume"), PopScreen);
        OnClick(pause.FindElement("to-menu"), Enter);
    }

    /// A second of the stand-in game: a point now and then (the number counts up and pops), health
    /// draining and, low, warning, then healed by a point.
    private void Play(double deltaTime)
    {
        if (m_hud == null)
        {
            return;
        }

        m_gameTime += deltaTime;
        int seconds = (int)m_gameTime;
        SetText(
            "clock",
            string.Create(
                CultureInfo.InvariantCulture,
                $"{seconds / 60}:{((seconds % 60) < 10 ? "0" : "")}{seconds % 60}"));
        double health = Number("health") - (deltaTime * 0.06);
        m_nextPoint -= deltaTime;
        if (m_nextPoint <= 0.0)
        {
            m_nextPoint = 1.4;
            m_score += 10;

            // The data counts up in whole numbers: no widget drives it.
            _ = m_gui.AnimateData("score", m_score, 0.35f, "ease-out").Whole(true);
            if (m_hud.FindElement("hud-score") is UIWidget number)
            {
                number.RemoveClass(m_popTurn ? "pop-a" : "pop-b");
                number.AddClass(m_popTurn ? "pop-b" : "pop-a");
            }

            m_popTurn = !m_popTurn;
            if (health < 0.3)
            {
                // A light gathered heals.
                health = 1.0;
            }
        }

        if (health < 0.0)
        {
            health = 0.0;
        }

        SetNumber("health", health);
        if (m_hud.FindElement("hud-health") is UIWidget bar)
        {
            if (health < 0.3)
            {
                bar.AddClass("hp-low");
            }
            else
            {
                bar.RemoveClass("hp-low");
            }
        }
    }
}
