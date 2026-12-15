using System;
using System.Globalization;
using Diligent.Audio;
using Diligent.Behavior;
using Diligent.Engine.Audio;
using Diligent.Engine.GUI;
using Diligent.Engine.Input;
using Diligent.Engine.Run;
using Diligent.GUI;
using Diligent.Settings;

/// Snowline: the game's orchestrator, the project's run behaviour. The title and its courses, and
/// in a run the clock, the gates and their penalties, the gems, the tricks, the HUD, and the
/// results.
///
/// The title lists the courses with the best medal and time won on each (from the save); a course
/// opens with a bronze on the one before it. Picking one loads its scene afresh. Pause in a run
/// holds it still under the pause menu: Resume (or Pause, or Grab) rides on, Restart run starts it
/// over, Courses goes back to the title. On the results, Pause goes back to the title.
///
/// The gates announce themselves and report each crossing (round the outside costs MissPenalty
/// seconds); the finish line holds the course's medal times and ends the run. The clock starts
/// when the rider does ("RunStarted"), not while the scene is still coming in. The gems announce
/// themselves and report being taken. The board announces each trick as it lands: a clean one
/// scores its air, its half turns and its grab, times the combo, which a clean landing or a near
/// miss raises and a crash or a missed gate ends. Clearing a crevasse scores too.
///
/// The results tally the run a row at a time, then land the final time with the medal it earned,
/// the score and the course's best. The best time and medal are kept in the save, and a run that
/// beats the best is announced ("NewBest") so the player's ghost keeps it.
public sealed class Snowline : RunBehavior
{
    /// The screens, on the engine GUI's screen stack: their documents by asset id.
    private const string HudDoc = "{974bac1e-7719-4ea1-aa0c-a64a4cef7e06}";

    private const string FinishDoc = "{84d16c81-1853-4e1f-8e23-8923b1e637fb}";

    private const string TitleDoc = "{2fc18ffc-bf81-4f38-9ce1-f60f547b8a8a}";

    private const string EndingDoc = "{4b60c71b-097d-4f82-9d60-32e2259143b4}";

    private const string PauseDoc = "{480aec6e-a3a7-4a6a-94f8-3caec5604f43}";

    /// The courses, in order: each unlocked by a bronze on the one before it.
    private const int CourseCount = 3;

    private static readonly Guid Meadow = new Guid("29154f15-f187-4627-997a-777bba136c96");

    private static readonly Guid Forest = new Guid("61ac204c-265e-435c-b7db-82cbcf7f35d7");

    private static readonly Guid Ridge = new Guid("a11c8f19-014a-4dca-8319-ffd8df209cc0");

    /// Audio/GemChime (sounds.py): the tally's tick, pitched up row by row.
    private static readonly Guid Chime = new Guid("7ec30d2b-5b73-4f96-a402-dc4df06f92c6");

    private static readonly Guid MusicTitle = new Guid("09f51154-3c85-4e9c-9cac-cdbfdff07405");

    private static readonly Guid MusicRun = new Guid("f4d027e3-1162-4167-b594-76d7a05ec1e2");

    private static readonly Guid GatePass = new Guid("d4065c52-4aa7-4a16-96b7-b096fdbbdd62");

    private static readonly Guid GateMiss = new Guid("d30f0b71-d48b-411a-9636-d46e4fea3141");

    private static readonly Guid Click = new Guid("603383ff-69ce-446d-b32f-d4b05486c39e");

    private static readonly Guid Back = new Guid("e3cbf0cb-b7a3-4c11-b3f1-d875a2c5d4f8");

    private static readonly Guid MedalSting = new Guid("804e6fe9-870f-4807-b9c5-5fcc79f60eae");

    private static readonly Guid NoMedalSting = new Guid("928ad8ad-2a74-4518-9336-262777ba24ed");

    private const float MusicVolume = 0.55f;

    private const float MissPenalty = 2.0f;

    /// A gem's worth.
    private const int GemPoints = 100;

    /// Each second under the bronze time.
    private const int BonusPerSecond = 100;

    /// The five rows, then the final time and medal, then the score.
    private const int TallySteps = 7;

    /// A second in the air.
    private const int AirPoints = 200;

    /// A half turn.
    private const int SpinPoints = 250;

    /// A second holding a grab.
    private const int GrabPoints = 400;

    /// The highest combo multiplier.
    private const int ComboMost = 5;

    /// A trunk passed close, fast.
    private const int NearMissPoints = 100;

    /// A crevasse cleared.
    private const int GapPoints = 500;

    /// How long a landed trick shows (s).
    private const float TrickShown = 1.6f;

    /// The first row's moment after the finish (s).
    private const float TallyFirst = 0.5f;

    /// Between the rows (s).
    private const float TallyGap = 0.45f;

    /// How long the controls show as a course starts (s).
    private const float ControlsShown = 6.0f;

    /// The title is up: nothing runs behind it.
    private bool m_onTitle;

    private bool m_onEnding;

    /// This run won a better medal on the last course.
    private bool m_endingDue;

    /// The pause menu is up over the run.
    private bool m_paused;

    /// The track playing (nil for none).
    private Guid m_music;

    private bool m_running = true;

    /// The rider's first frame has come (the clock runs from it).
    private bool m_started;

    private float m_time;

    /// Seconds added for missed gates.
    private float m_penalty;

    private int m_gates;

    private int m_passed;

    private int m_missed;

    /// How long the "+2 s" shows yet.
    private float m_flash;

    private int m_gems;

    private int m_taken;

    private float m_trickAir;

    private int m_trickSpin;

    private float m_trickGrab;

    private int m_combo = 1;

    private int m_tricks;

    private float m_trickShow;

    private float m_controlsShow;

    /// The avalanche has just caught the rider (its crash follows).
    private bool m_caught;

    private float m_gold;

    private float m_silver;

    private float m_bronze;

    private int m_tallyStep;

    private float m_tallyTime;

    /// The course's best before this run (-1 for none).
    private float m_previousBest = -1.0f;

    public Snowline()
    {
        Messages.Subscribe("GateRegistered", _ => GateRegistered());
        Messages.Subscribe("GatePassed", _ => GatePassed());
        Messages.Subscribe("GateMissed", _ => GateMissed());
        Messages.Subscribe("GemRegistered", value => GemRegistered((int)value.AsInt()));
        Messages.Subscribe("GemCollected", value => GemCollected((int)value.AsInt()));
        Messages.Subscribe("TrickAir", value => m_trickAir = value.AsInt() / 100.0f);
        Messages.Subscribe("TrickSpin", value => m_trickSpin = (int)value.AsInt());
        Messages.Subscribe("TrickGrab", value => m_trickGrab = value.AsInt() / 100.0f);
        Messages.Subscribe("TrickLanded", value => TrickLanded((int)value.AsInt()));
        Messages.Subscribe("NearMiss", _ => NearMiss());
        Messages.Subscribe("AvalancheReleased", value => AvalancheReleased((int)value.AsInt()));
        Messages.Subscribe("AvalancheGap", value => AvalancheGap((int)value.AsInt()));
        Messages.Subscribe("AvalancheCaught", _ => AvalancheCaught());
        Messages.Subscribe("GapCleared", value => GapCleared((int)value.AsInt()));
        Messages.Subscribe("RiderCrashed", _ => RiderCrashed());
        Messages.Subscribe("MedalGold", value => m_gold = value.AsInt() / 100.0f);
        Messages.Subscribe("MedalSilver", value => m_silver = value.AsInt() / 100.0f);
        Messages.Subscribe("MedalBronze", value => m_bronze = value.AsInt() / 100.0f);
        Messages.Subscribe("RunStarted", _ => m_started = true);
        Messages.Subscribe("RunFinished", _ => RunFinished());
    }

    private RunGui? Gui => FindService<RunGui>();

    private RunAudio? Audio => FindService<RunAudio>();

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

    /// These skip a node the screens up now do not have: a course's gates and gems announce
    /// themselves behind the title, before the HUD is up.
    private void SetText(string id, string text)
    {
        if (Find(id) is Label label)
        {
            label.Text = text;
        }
    }

    /// Shown at once, or hidden (a sheet's opacity 0 keeps its place in the layout).
    private void ShowNode(string id, bool shown) =>
        _ = Find(id)?.Animate("opacity", shown ? "1" : "0", 0.0f, "linear");

    /// In the layout, or out of it.
    private void Display(string id, bool shown)
    {
        if (Find(id) is Node node)
        {
            node.Visible = shown;
        }
    }

    /// The medal's disc: its colour by class, rank 0 (none) to 3 (gold).
    private void SetMedal(string id, int rank)
    {
        if (Find(id) is not UIWidget disc)
        {
            return;
        }

        disc.RemoveClass("medal-bronze");
        disc.RemoveClass("medal-silver");
        disc.RemoveClass("medal-gold");
        if (rank > 0)
        {
            disc.AddClass((rank == 3) ? "medal-gold" : ((rank == 2) ? "medal-silver"
                : "medal-bronze"));
        }
    }

    private static Guid CourseScene(int i) => (i == 2) ? Ridge : ((i == 1) ? Forest : Meadow);

    private static string CourseName(int i) => (i == 2) ? "Ridge" : ((i == 1) ? "Forest"
        : "Meadow");

    private void SetTimeScale(float scale)
    {
        ApplicationRun? run = Run;
        if (run != null)
        {
            run.InstanceTimeScale = scale;
        }
    }

    public override void OnStart() => ShowTitle();

    // ---- the title: a course to ride, each with the best won on it, or what unlocks it ----

    private void ShowTitle()
    {
        m_onTitle = true;
        Music(MusicTitle);
        SetTimeScale(0.0f); // the scene behind the title holds still
        Screens?.Clear();
        _ = Screens?.PushDocument(TitleDoc);
        Wire("course-0", _ => StartCourse(0));
        Wire("course-1", _ => StartCourse(1));
        Wire("course-2", _ => StartCourse(2));
        Wire("quit-btn", _ => Quit());
        for (int i = 0; i < CourseCount; ++i)
        {
            bool open = Unlocked(i);
            string id = "course-" + i.ToString(CultureInfo.InvariantCulture);
            if (Find(id) is Node node)
            {
                node.Enabled = open;
            }

            SetText(id + "-best",
                open ? BestLine(i) : ("Locked: " + CourseName(i - 1) + " bronze"));
        }
    }

    // ---- the pause menu: the run holds still under it ----

    private void Pause()
    {
        m_paused = true;
        _ = Audio?.PlayOneShot(Click, AudioBus.Effects, 0.7f);
        m_controlsShow = 0.0f;
        ShowNode("hud-controls", false); // the menu shows them itself
        SetTimeScale(0.0f);
        _ = Screens?.PushDocument(PauseDoc);
        Wire("resume-btn", _ => Resume());
        Wire("restart-btn", _ => RestartRun());
        Wire("courses-btn", _ => Courses());
    }

    private void Resume()
    {
        if (!m_paused)
        {
            return;
        }

        _ = Audio?.PlayOneShot(Back, AudioBus.Effects, 0.7f);
        m_paused = false;
        _ = Screens?.Pop(); // the pause menu
        SetTimeScale(1.0f);
    }

    private void RestartRun()
    {
        _ = Audio?.PlayOneShot(Click, AudioBus.Effects, 0.7f);
        Resume();
        Restart();
    }

    private void Courses()
    {
        _ = Audio?.PlayOneShot(Click, AudioBus.Effects, 0.7f);
        m_paused = false;
        ShowTitle();
    }

    private void Quit()
    {
        _ = Audio?.PlayOneShot(Click, AudioBus.Effects, 0.7f);
        Run?.RequestExit(0);
    }

    /// A course opens with a bronze or better on the one before it; the first is always open.
    private bool Unlocked(int i) =>
        (i == 0) || ((Saves?.GetInt("medal." + CourseName(i - 1), 0) ?? 0) >= 1);

    /// The best medal and time won on a course, from the save.
    private string BestLine(int i)
    {
        float best = Saves?.GetFloat("best." + CourseName(i), -1.0f) ?? -1.0f;
        if (best < 0.0f)
        {
            return "Not ridden yet";
        }

        return MedalTitle(Saves?.GetInt("medal." + CourseName(i), 0) ?? 0) + "   best "
            + Clock(best);
    }

    /// A course from its top: everything the last run counted starts over, and the scene loads
    /// afresh (its gates, gems and finish announce themselves again).
    private void StartCourse(int i)
    {
        if (!Unlocked(i))
        {
            return;
        }

        _ = Audio?.PlayOneShot(Click, AudioBus.Effects, 0.7f);
        Music(MusicRun);
        m_onTitle = false;
        m_started = false;
        m_gates = 0;
        m_gems = 0;
        m_gold = 0.0f;
        m_silver = 0.0f;
        m_bronze = 0.0f;
        Screens?.Clear();
        _ = Screens?.PushDocument(HudDoc);
        ResetRun();

        // The controls, keyboard and pad, along the bottom for the first seconds of the course
        // (and always in the pause menu): faded in from the sheet's 0.
        _ = Find("hud-controls")?.Animate("opacity", "1", 0.3f, "ease");
        m_controlsShow = ControlsShown;
        SetTimeScale(1.0f);
        _ = Run?.LoadScene(CourseScene(i));
    }

    public override void OnUpdate(float deltaTime)
    {
        RunInput? input = Input;
        if (m_onTitle || (input == null))
        {
            return;
        }

        if (m_onEnding)
        {
            if (input.WasPressed("Jump") || input.WasPressed("Pause"))
            {
                m_onEnding = false;
                ShowTitle();
            }

            return;
        }

        if (m_paused)
        {
            // Back out of the menu the way it came in, or with B (the Grab button) on a pad.
            if (input.WasPressed("Pause") || input.WasPressed("Grab"))
            {
                Resume();
            }

            return;
        }

        if (input.WasPressed("Pause"))
        {
            if (m_running)
            {
                Pause();
            }
            else
            {
                ShowTitle(); // on the results: back to the courses
            }

            return;
        }

        if (!m_running)
        {
            UpdateResults(deltaTime);
            return;
        }

        if (!m_started)
        {
            return;
        }

        float real = Run?.RealDeltaTime ?? deltaTime;
        m_time += deltaTime;
        SetText("hud-time", Clock(m_time + m_penalty));

        if (m_flash > 0.0f)
        {
            m_flash -= real;
            if (m_flash <= 0.0f)
            {
                ShowNode("hud-penalty", false);
            }
        }

        if (m_controlsShow > 0.0f)
        {
            m_controlsShow -= real;
            if (m_controlsShow <= 0.0f)
            {
                _ = Find("hud-controls")?.Animate("opacity", "0", 0.6f, "ease");
            }
        }

        if (m_trickShow > 0.0f)
        {
            m_trickShow -= real;
            if (m_trickShow <= 0.0f)
            {
                ShowNode("hud-trick", false);
            }
        }
    }

    private void GateRegistered()
    {
        m_gates += 1;
        ShowGates();
    }

    private void GatePassed()
    {
        _ = Audio?.PlayOneShot(GatePass, AudioBus.Effects, 0.5f);
        m_passed += 1;
        ShowGates();
    }

    private void GateMissed()
    {
        _ = Audio?.PlayOneShot(GateMiss, AudioBus.Effects, 0.6f);
        EndCombo();
        m_missed += 1;
        m_penalty += MissPenalty;
        m_flash = 1.2f;
        ShowNode("hud-penalty", true);
        ShowGates();
    }

    private void GemRegistered(int value)
    {
        m_gems += value;
        ShowGems();
    }

    private void GemCollected(int value)
    {
        m_taken += value;
        ShowGems();
    }

    /// A trick landed: clean, it scores and the combo grows; crashed, the combo is gone.
    private void TrickLanded(int clean)
    {
        if (!m_running || (clean == 0))
        {
            return; // the crash (RiderCrashed) ends the combo
        }

        int points = (int)(m_trickAir * AirPoints) + ((m_trickSpin / 180) * SpinPoints)
            + (int)(m_trickGrab * GrabPoints);
        points *= m_combo;
        m_tricks += points;
        ShowTrick(TrickName(), "+" + points.ToString(CultureInfo.InvariantCulture));
        RaiseCombo();
    }

    /// A trunk passed close and fast: points, and the combo grows, as a clean landing's does.
    private void NearMiss()
    {
        if (!m_running)
        {
            return;
        }

        int points = NearMissPoints * m_combo;
        m_tricks += points;
        ShowTrick("Near miss", "+" + points.ToString(CultureInfo.InvariantCulture));
        RaiseCombo();
    }

    /// The avalanche: its gap on the HUD, red and beating as it closes.
    private void AvalancheReleased(int metres)
    {
        if (!m_running)
        {
            return;
        }

        Display("hud-avalanche-panel", true);
        AvalancheGap(metres);
    }

    private void AvalancheGap(int metres)
    {
        if (!m_running || (Find("hud-avalanche") is not UIWidget gap))
        {
            return;
        }

        SetText("hud-avalanche", metres.ToString(CultureInfo.InvariantCulture) + " m");
        if (metres >= 15)
        {
            gap.RemoveClass("close");
            return;
        }

        gap.AddClass("close");
        if ((metres % 2) == 0)
        {
            // A beat: up and back down.
            _ = Find("hud-avalanche-panel")?.Animate("transform", "scale(1.12)", 0.09f, "ease-out")
                .From("scale(1)").Repeat(2).PingPong();
        }
    }

    /// Caught: the board crashes, and the avalanche, spent, rolls on past.
    private void AvalancheCaught()
    {
        if (!m_running)
        {
            return;
        }

        ShowTrick("Caught by the avalanche", string.Empty);
        Display("hud-avalanche-panel", false);
        m_caught = true;
    }

    /// Over a crevasse and down past it: points, and the combo grows.
    private void GapCleared(int centimetres)
    {
        if (!m_running)
        {
            return;
        }

        int points = GapPoints * m_combo;
        m_tricks += points;
        ShowTrick("Gap " + (centimetres / 100).ToString(CultureInfo.InvariantCulture) + " m",
            "+" + points.ToString(CultureInfo.InvariantCulture));
        RaiseCombo();
    }

    /// Down in the snow off a landing or into a tree: the combo is gone.
    private void RiderCrashed()
    {
        if (!m_running)
        {
            return;
        }

        EndCombo();
        if (!m_caught)
        {
            ShowTrick("Crash", string.Empty); // a catch's crash keeps its own message
        }

        m_caught = false;
    }

    private void RaiseCombo()
    {
        if (m_combo < ComboMost)
        {
            m_combo += 1;
        }

        SetText("hud-combo", "Combo x" + m_combo.ToString(CultureInfo.InvariantCulture));
        ShowNode("hud-combo", true);
    }

    /// "360 Grab", "180", "Air": the spin if any, then the grab if held a while, else just air.
    private string TrickName()
    {
        string name = (m_trickSpin > 0) ? m_trickSpin.ToString(CultureInfo.InvariantCulture)
            : string.Empty;
        if (m_trickGrab >= 0.2f)
        {
            name += ((name.Length == 0) ? string.Empty : " ") + "Grab";
        }

        return (name.Length == 0) ? "Air" : name;
    }

    private void ShowTrick(string name, string points)
    {
        Node? trick = Find("hud-trick");
        if (trick == null)
        {
            return;
        }

        SetText("hud-trick", (points.Length == 0) ? name : (name + "   " + points));
        _ = trick.Animate("opacity", "1", 0.15f, "ease").From("0");
        m_trickShow = TrickShown;
    }

    private void EndCombo()
    {
        m_combo = 1;
        ShowNode("hud-combo", false);
    }

    private void RunFinished()
    {
        m_running = false;
        Display("hud-avalanche-panel", false);
        m_tallyStep = 0;
        m_tallyTime = 0.0f;
        KeepBest(m_time + m_penalty);
        _ = Screens?.PushDocument(FinishDoc);
    }

    /// The course's best time and medal, kept in the save; a new best is announced at once, so the
    /// ghost keeps this run before the next one starts recording.
    private void KeepBest(float total)
    {
        SaveValues? saves = Saves;
        string course = Run?.CurrentScene?.Name ?? string.Empty;
        if (saves == null)
        {
            return;
        }

        m_previousBest = saves.GetFloat("best." + course, -1.0f);
        if ((m_previousBest < 0.0f) || (total < m_previousBest))
        {
            _ = saves.SetFloat("best." + course, total);
            Run?.Emit("NewBest", (int)((total * 100.0f) + 0.5f));
        }

        int rank = MedalRank(MedalName(total));
        if (rank > saves.GetInt("medal." + course, 0))
        {
            _ = saves.SetInt("medal." + course, rank);
            m_endingDue = course == CourseName(CourseCount - 1);
        }

        _ = FindService<RunSaves>()?.Flush();
    }

    /// 3 gold, 2 silver, 1 bronze, 0 none.
    private static int MedalRank(string medal) => medal switch
    {
        "gold" => 3,
        "silver" => 2,
        "bronze" => 1,
        _ => 0,
    };

    // ---- the results: one row at a time, then the final time and its medal, then the score ----

    private void UpdateResults(float deltaTime)
    {
        RunInput? input = Input;
        m_tallyTime += deltaTime;
        if (m_tallyStep < TallySteps)
        {
            if ((input != null) && input.WasPressed("Jump"))
            {
                // Skip to the end: everything at once, quietly.
                while (m_tallyStep < TallySteps)
                {
                    TallyStep(m_tallyStep, true);
                    m_tallyStep += 1;
                }

                return;
            }

            while ((m_tallyStep < TallySteps)
                && (m_tallyTime >= (TallyFirst + (TallyGap * m_tallyStep))))
            {
                TallyStep(m_tallyStep, false);
                m_tallyStep += 1;
            }

            return;
        }

        if ((input != null) && input.WasPressed("Jump"))
        {
            _ = Screens?.Pop(); // the results
            if (m_endingDue)
            {
                m_endingDue = false;
                ShowEnding();
                return;
            }

            Restart();
        }
    }

    // ---- the ending: every course's best, their total, the medals ----

    private void ShowEnding()
    {
        SaveValues? saves = Saves;
        m_onEnding = true;
        _ = Audio?.PlayOneShot(MedalSting, AudioBus.Music, 0.9f);
        Music(MusicTitle);
        SetTimeScale(0.0f); // the course behind it holds still
        Screens?.Clear();
        _ = Screens?.PushDocument(EndingDoc);

        string last = CourseName(CourseCount - 1);
        SetText("end-headline",
            MedalTitle(saves?.GetInt("medal." + last, 0) ?? 0) + " on " + last);

        float total = 0.0f;
        bool allRidden = true;
        int golds = 0;
        int silvers = 0;
        int bronzes = 0;
        for (int i = 0; i < CourseCount; ++i)
        {
            float best = saves?.GetFloat("best." + CourseName(i), -1.0f) ?? -1.0f;
            int rank = saves?.GetInt("medal." + CourseName(i), 0) ?? 0;
            string id = "end-" + i.ToString(CultureInfo.InvariantCulture);
            SetMedal(id + "-medal", rank);
            SetText(id + "-best",
                (best < 0.0f) ? "not ridden" : (MedalTitle(rank) + "   " + Clock(best)));
            if (best < 0.0f)
            {
                allRidden = false;
            }
            else
            {
                total += best;
            }

            golds += (rank == 3) ? 1 : 0;
            silvers += (rank == 2) ? 1 : 0;
            bronzes += (rank == 1) ? 1 : 0;
        }

        SetText("end-total", allRidden ? Clock(total) : string.Empty);
        SetText("end-medals", golds.ToString(CultureInfo.InvariantCulture) + " gold   "
            + silvers.ToString(CultureInfo.InvariantCulture) + " silver   "
            + bronzes.ToString(CultureInfo.InvariantCulture) + " bronze");
        SetText("end-closing", (golds == CourseCount)
            ? "Gold on every course. Thanks for riding."
            : "Thanks for riding. There is gold still out there.");
    }

    /// The music: switched only when the track changes, so the title's keeps playing across menus.
    private void Music(Guid track)
    {
        if (m_music == track)
        {
            return;
        }

        m_music = track;
        _ = Audio?.PlayMusic(track, 1.0f, MusicVolume);
    }

    private static string MedalTitle(int rank) => rank switch
    {
        3 => "Gold",
        2 => "Silver",
        1 => "Bronze",
        _ => "No medal",
    };

    /// Steps 0 to 4 are the rows, 5 the final time with its medal, 6 the score and the best.
    private void TallyStep(int step, bool quiet)
    {
        float total = m_time + m_penalty;
        if (step <= 4)
        {
            TallyRow(step, quiet);
            return;
        }

        if (step == 5)
        {
            SetText("final-time", Clock(total));
            string medal = MedalName(total);
            SetText("final-medal", MedalLine(total));
            SetMedal("medal", MedalRank(medal));
            ShowNode("medal", true);
            if (quiet)
            {
                return;
            }

            if (medal.Length == 0)
            {
                _ = Audio?.PlayOneShot(NoMedalSting, AudioBus.Music, 0.8f);
                return;
            }

            _ = Find("medal")?.Animate("transform", "scale(1)", 0.3f, "ease-out")
                .From("scale(1.6)");
            _ = Audio?.PlayOneShot(MedalSting, AudioBus.Music, 0.9f);
            return;
        }

        ShowNode("row-score", true);
        SetText("final-score", ((m_taken * GemPoints) + m_tricks + TimeBonus(total))
            .ToString(CultureInfo.InvariantCulture));

        string best;
        if (m_previousBest < 0.0f)
        {
            best = "Your ghost will ride this run";
        }
        else if (total < m_previousBest)
        {
            best = "New best!  (was " + Clock(m_previousBest) + ")";
        }
        else
        {
            best = "Best " + Clock(m_previousBest);
        }

        SetText("final-best", best);
        SetText("final-prompt", "to ride again"); // after the prompt beside it
    }

    private void TallyRow(int step, bool quiet)
    {
        float total = m_time + m_penalty;
        string key;
        string value;
        switch (step)
        {
            case 0:
                key = "ride";
                value = Clock(m_time);
                break;

            case 1:
                key = "gates";
                value = m_passed.ToString(CultureInfo.InvariantCulture) + " / "
                    + m_gates.ToString(CultureInfo.InvariantCulture)
                    + ((m_missed == 0) ? string.Empty
                        : ("    +" + ((int)m_penalty).ToString(CultureInfo.InvariantCulture)
                            + " s"));
                break;

            case 2:
                key = "gems";
                value = m_taken.ToString(CultureInfo.InvariantCulture) + " / "
                    + m_gems.ToString(CultureInfo.InvariantCulture) + "    +"
                    + (m_taken * GemPoints).ToString(CultureInfo.InvariantCulture);
                break;

            case 3:
                key = "tricks";
                value = "+" + m_tricks.ToString(CultureInfo.InvariantCulture);
                break;

            default:
                key = "bonus";
                value = "+" + TimeBonus(total).ToString(CultureInfo.InvariantCulture);
                break;
        }

        Node? row = Find("row-" + key);
        SetText("value-" + key, value);
        if (quiet || (row == null))
        {
            ShowNode("row-" + key, true);
            return;
        }

        // In from the left as it fades in.
        _ = row.Animate("opacity", "1", 0.2f, "ease").From("0");
        _ = row.Animate("transform", "translateX(0px)", 0.25f, "ease-out")
            .From("translateX(-24px)");
        _ = Audio?.PlayOneShot(Chime, AudioBus.Effects, 0.3f, 0.8f + (0.08f * step));
    }

    /// "gold", "silver", "bronze", or "" for none.
    private string MedalName(float total)
    {
        if ((m_gold > 0.0f) && (total <= m_gold))
        {
            return "gold";
        }

        if ((m_silver > 0.0f) && (total <= m_silver))
        {
            return "silver";
        }

        return ((m_bronze > 0.0f) && (total <= m_bronze)) ? "bronze" : string.Empty;
    }

    /// The medal earned and the next one's time to beat.
    private string MedalLine(float total)
    {
        if (m_bronze <= 0.0f)
        {
            return string.Empty;
        }

        string medal = MedalName(total);
        return medal switch
        {
            "gold" => "Gold",
            "silver" => "Silver.  Gold at " + Clock(m_gold),
            "bronze" => "Bronze.  Silver at " + Clock(m_silver),
            _ => "No medal.  Bronze at " + Clock(m_bronze),
        };
    }

    /// Points for each second under the bronze time.
    private int TimeBonus(float total)
    {
        float under = m_bronze - total;
        return (under > 0.0f) ? (int)(under * BonusPerSecond) : 0;
    }

    private void Restart()
    {
        ResetRun();
        Run?.Emit("RunRestart", 0); // in a run the scene bus is the run bus
    }

    /// What a run counts, back to its start (the course's own counts stay: its gates and gems).
    private void ResetRun()
    {
        m_running = true;
        m_time = 0.0f;
        m_penalty = 0.0f;
        m_passed = 0;
        m_missed = 0;
        m_flash = 0.0f;
        m_taken = 0;
        m_tricks = 0;
        m_trickShow = 0.0f;
        EndCombo();
        ShowNode("hud-trick", false);
        ShowNode("hud-penalty", false);
        Display("hud-avalanche-panel", false);
        ShowGates();
        ShowGems();
    }

    private void ShowGates() =>
        SetText("hud-gates", m_passed.ToString(CultureInfo.InvariantCulture) + " / "
            + m_gates.ToString(CultureInfo.InvariantCulture));

    private void ShowGems() =>
        SetText("hud-gems", m_taken.ToString(CultureInfo.InvariantCulture) + " / "
            + m_gems.ToString(CultureInfo.InvariantCulture));

    /// m:ss.cc
    private static string Clock(float seconds)
    {
        int whole = (int)seconds;
        int hundredths = (int)((seconds - whole) * 100.0f);
        int s = whole % 60;
        return (whole / 60).ToString(CultureInfo.InvariantCulture) + ":"
            + ((s < 10) ? "0" : string.Empty) + s.ToString(CultureInfo.InvariantCulture) + "."
            + ((hundredths < 10) ? "0" : string.Empty)
            + hundredths.ToString(CultureInfo.InvariantCulture);
    }
}
