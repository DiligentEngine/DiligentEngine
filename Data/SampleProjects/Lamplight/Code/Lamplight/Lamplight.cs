using System;
using System.Globalization;
using Diligent.Behavior;
using Diligent.Engine.GUI;
using Diligent.Engine.Input;
using Diligent.Engine.Run;
using Diligent.GUI;
using Diligent.Settings;

/// Lamplight: the game's orchestrator, the project's run behaviour. The title and its levels, and
/// in a level the clock, the HUD's target and loot, the pause menu, and the results.
///
/// The title lists the levels with the best taken on each (from the save); a level opens once the
/// one before it is done. Picking one loads its scene afresh under the HUD. In a level the scene's
/// pieces report what happens: loot taken ("Loot", its value), the target taken ("Taken"), a guard
/// giving chase ("Spotted"), the thief caught ("Caught": he is back at his checkpoint, the level
/// goes on), and the thief at the exit ("Escaped"): with the target, the level is done; without
/// it, the HUD says what he is there for. Pause (Escape or Start) holds the level still under the
/// pause menu.
///
/// The results: the time, the loot, how often seen and caught, and the ghost medal for a level
/// done without a guard ever giving chase. The save keeps, per level, that it is done, the best
/// time, the most loot and whether it was ghosted ("done.<level>", "best.<level>",
/// "loot.<level>", "ghost.<level>").
public sealed class Lamplight : RunBehavior
{
    private const int LevelCount = 5;

    /// How long the controls show as a level starts (s).
    private const float ControlsShown = 6.0f;

    /// The screens, on the engine GUI's screen stack: their documents by asset id.
    private const string TitleDoc = "{84a8b7cc-9302-43b5-9937-acbc9d887e60}";

    private const string HudDoc = "{7ebfca46-99e6-4523-b767-3133dfaf0aab}";

    private const string PauseDoc = "{e8ce8ddb-bd71-409e-aa96-c3aa784f7e7d}";

    private const string ResultsDoc = "{cf21c42f-c60f-46b4-83e8-76bef4d5243a}";

    private static readonly Guid Gardens = new Guid("a7cff372-0057-46c7-95ce-6031a0953bb4");

    private static readonly Guid StableYard = new Guid("8c9b882d-7fe7-4b91-9b0f-5750e32aeeeb");

    private static readonly Guid GroundFloor = new Guid("37326acd-2699-4e2b-a32a-0f9e4e8bfc10");

    private static readonly Guid Cellars = new Guid("49e0544d-ce89-4072-9270-a91a4e071235");

    private static readonly Guid UpperFloor = new Guid("7ae67dea-4317-4ad4-addb-aff437c6c67f");

    /// A level is being played (not the title, not the results).
    private bool m_inLevel;

    private bool m_paused;

    private int m_level;

    private float m_time;

    private int m_loot;

    private bool m_haveTarget;

    private int m_seen;

    private int m_caught;

    /// How long the HUD's word shows yet.
    private float m_note;

    /// How long the controls panel shows yet.
    private float m_controlsShow;

    public Lamplight()
    {
        Messages.Subscribe("Loot", value => Loot((int)value.AsInt()));
        Messages.Subscribe("Taken", value => Taken((int)value.AsInt()));
        Messages.Subscribe("Spotted", _ => m_seen++);
        Messages.Subscribe("Alarm", _ => Note("The alarm! Every guard is coming"));
        Messages.Subscribe("Caught", _ => Caught());
        Messages.Subscribe("Escaped", _ => Escaped());
    }

    private RunGui? Gui => FindService<RunGui>();

    private RunInput? Input => FindService<RunInput>();

    private ApplicationRun? Run => FindService<ApplicationRun>();

    private SaveValues? Saves => FindService<RunSaves>()?.Global.Values;

    private ScreenStack? Screens => Gui?.Screens;

    /// The TOP SCREEN FIRST: one just cleared or popped away is still in the tree while its exit
    /// plays, with the same ids, and would be found first.
    private Node? Find(string id)
    {
        Screen? top = Screens?.Top;
        return top?.FindElement(id) ?? Gui?.Find(id);
    }

    private void Wire(string id, EventCallback handler) =>
        _ = Find(id)?.AddEventListener(EventType.MouseClick, handler);

    /// Skips a node the screens up now do not have (a level's pieces report while the title is up).
    private void SetText(string id, string text)
    {
        if (Find(id) is Label label)
        {
            label.Text = text;
        }
    }

    private void SetTimeScale(float scale)
    {
        ApplicationRun? run = Run;
        if (run != null)
        {
            run.InstanceTimeScale = scale;
        }
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    public override void OnStart() => ShowTitle();

    // ---- the levels: their scenes, names and what each is for ----

    private static Guid LevelScene(int i) => i switch
    {
        0 => Gardens,
        1 => StableYard,
        2 => GroundFloor,
        3 => Cellars,
        _ => UpperFloor,
    };

    private static string LevelName(int i) => i switch
    {
        0 => "Gardens",
        1 => "StableYard",
        2 => "GroundFloor",
        3 => "Cellars",
        _ => "UpperFloor",
    };

    private static string LevelTitle(int i) => i switch
    {
        0 => "The Gardens",
        1 => "The Stable Yard",
        2 => "The Ground Floor",
        3 => "The Cellars",
        _ => "The Upper Floor",
    };

    private static string TargetName(int i) => i switch
    {
        0 => "the gardener's key",
        1 => "the stable ledger",
        2 => "the butler's keys",
        3 => "the steward's letter",
        _ => "the family jewels",
    };

    /// A level opens once the one before it is done; the first is always open, one not built yet
    /// never.
    private bool Unlocked(int i)
    {
        if (LevelScene(i) == Guid.Empty)
        {
            return false;
        }

        return (i == 0) || ((Saves?.GetInt("done." + LevelName(i - 1), 0) ?? 0) == 1);
    }

    private string BestLine(int i)
    {
        if (LevelScene(i) == Guid.Empty)
        {
            return "Not open yet";
        }

        if (!Unlocked(i))
        {
            return "Locked: get away from " + LevelTitle(i - 1);
        }

        SaveValues? saves = Saves;
        float best = saves?.GetFloat("best." + LevelName(i), -1.0f) ?? -1.0f;
        if (best < 0.0f)
        {
            return "Not yet done";
        }

        string line = "best " + Clock(best) + "   loot "
            + Number(saves?.GetInt("loot." + LevelName(i), 0) ?? 0);
        return ((saves?.GetInt("ghost." + LevelName(i), 0) ?? 0) == 1) ? (line + "   ghost") : line;
    }

    // ---- the title ----

    private void ShowTitle()
    {
        m_inLevel = false;
        m_paused = false;
        SetTimeScale(0.0f); // whatever is behind the title holds still
        Screens?.Clear();
        _ = Screens?.PushDocument(TitleDoc);
        Wire("level-0", _ => StartLevel(0));
        Wire("level-1", _ => StartLevel(1));
        Wire("level-2", _ => StartLevel(2));
        Wire("level-3", _ => StartLevel(3));
        Wire("level-4", _ => StartLevel(4));
        Wire("quit-btn", _ => Run?.RequestExit(0));
        for (int i = 0; i < LevelCount; ++i)
        {
            string id = "level-" + Number(i);
            if (Find(id) is Node node)
            {
                node.Enabled = Unlocked(i);
            }

            SetText(id + "-best", BestLine(i));
        }
    }

    // ---- a level ----

    private void StartLevel(int i)
    {
        m_level = i;
        m_time = 0.0f;
        m_loot = 0;
        m_haveTarget = false;
        m_seen = 0;
        m_caught = 0;
        m_note = 0.0f;
        m_paused = false;
        m_inLevel = true;
        Screens?.Clear();
        _ = Screens?.PushDocument(HudDoc);
        if (Find("hud-prompt-panel") is Node prompt)
        {
            prompt.Visible = false; // until a lamp or a door is in reach
        }

        ShowHud();

        // The controls, keyboard and pad, for the first seconds of the level (the pause menu has
        // them too): faded in from the sheet's 0.
        _ = Find("hud-controls")?.Animate("opacity", "1", 0.3f, "ease");
        m_controlsShow = ControlsShown;
        SetTimeScale(1.0f);
        _ = Run?.LoadScene(LevelScene(i));
    }

    public override void OnUpdate(float deltaTime)
    {
        RunInput? input = Input;
        if (!m_inLevel || (input == null))
        {
            return;
        }

        if (input.WasPressed("Pause"))
        {
            if (m_paused)
            {
                Resume();
            }
            else
            {
                Pause();
            }

            return;
        }

        if (m_paused)
        {
            return;
        }

        m_time += deltaTime;
        if (m_controlsShow > 0.0f)
        {
            m_controlsShow -= deltaTime;
            if (m_controlsShow <= 0.0f)
            {
                _ = Find("hud-controls")?.Animate("opacity", "0", 0.6f, "ease");
            }
        }

        SetText("hud-time", Clock(m_time));
        if (m_note > 0.0f)
        {
            m_note -= deltaTime;
            if (m_note <= 0.0f)
            {
                _ = Find("hud-note")?.Animate("opacity", "0", 0.5f, "ease");
            }
        }
    }

    private void ShowHud()
    {
        SetText("hud-target", m_haveTarget ? ("Got " + TargetName(m_level) + ": get out")
            : ("Find " + TargetName(m_level)));
        SetText("hud-loot", "Loot " + Number(m_loot));
    }

    private void Note(string text)
    {
        Node? label = Find("hud-note");
        if (label == null)
        {
            return;
        }

        SetText("hud-note", text);
        _ = label.Animate("opacity", "1", 0.0f, "linear");
        m_note = 2.5f;
    }

    // ---- what the level's pieces report ----

    private void Loot(int value)
    {
        m_loot += value;
        ShowHud();
    }

    private void Taken(int value)
    {
        m_loot += value;
        m_haveTarget = true;
        ShowHud();
        Note("Got " + TargetName(m_level));
    }

    private void Caught()
    {
        m_caught++;
        Note("Caught: back to the checkpoint");
    }

    private void Escaped()
    {
        if (!m_inLevel)
        {
            return;
        }

        if (!m_haveTarget)
        {
            Note("Not without " + TargetName(m_level));
            return;
        }

        Finish();
    }

    // ---- the pause menu ----

    private void Pause()
    {
        m_paused = true;
        SetTimeScale(0.0f);
        m_controlsShow = 0.0f;
        _ = Find("hud-controls")?.Animate("opacity", "0", 0.0f, "linear"); // the menu shows them
        _ = Screens?.PushDocument(PauseDoc);
        Wire("resume-btn", _ => Resume());
        Wire("restart-btn", _ => StartLevel(m_level));
        Wire("title-btn", _ => ShowTitle());
    }

    private void Resume()
    {
        if (!m_paused)
        {
            return;
        }

        m_paused = false;
        _ = Screens?.Pop();
        SetTimeScale(1.0f);
    }

    // ---- the results ----

    private void Finish()
    {
        m_inLevel = false;
        SetTimeScale(0.0f);
        string level = LevelName(m_level);
        bool ghost = m_seen == 0;
        SaveValues? saves = Saves;
        if (saves != null)
        {
            float previous = saves.GetFloat("best." + level, -1.0f);
            _ = saves.SetInt("done." + level, 1);
            if ((previous < 0.0f) || (m_time < previous))
            {
                _ = saves.SetFloat("best." + level, m_time);
            }

            if (m_loot > saves.GetInt("loot." + level, 0))
            {
                _ = saves.SetInt("loot." + level, m_loot);
            }

            if (ghost)
            {
                _ = saves.SetInt("ghost." + level, 1);
            }

            _ = FindService<RunSaves>()?.Flush();
        }

        _ = Screens?.PushDocument(ResultsDoc);
        bool last = (m_level + 1) >= LevelCount;
        string title = ghost ? "Away like a ghost" : ((m_caught == 0) ? "Away clean" : "Away");
        SetText("res-title", last ? ("The jewels are yours. " + title) : title);
        SetText("res-time", "Time   " + Clock(m_time));
        SetText("res-loot", "Loot   " + Number(m_loot));
        SetText("res-seen", "Seen " + Number(m_seen) + ((m_seen == 1) ? " time" : " times")
            + ", caught " + Number(m_caught));
        SetText("res-medal", last
            ? ("The Lamplight heist is done" + (ghost ? ". Ghost: never seen" : string.Empty))
            : (ghost ? "Ghost: never seen" : string.Empty));
        SetText("res-best", "Best on " + LevelTitle(m_level) + ": "
            + Clock(saves?.GetFloat("best." + level, m_time) ?? m_time) + ", loot "
            + Number(saves?.GetInt("loot." + level, m_loot) ?? m_loot));
        bool next = ((m_level + 1) < LevelCount) && Unlocked(m_level + 1);
        if (Find("next-btn") is Node nextButton)
        {
            nextButton.Enabled = next;
        }

        Wire("next-btn", _ => StartLevel(m_level + 1));
        Wire("again-btn", _ => StartLevel(m_level));
        Wire("title-btn", _ => ShowTitle());
    }

    /// m:ss
    private static string Clock(float seconds)
    {
        int s = (int)seconds;
        int m = s / 60;
        s %= 60;
        return Number(m) + ":" + ((s < 10) ? "0" : string.Empty) + Number(s);
    }
}
