using System;
using System.Globalization;
using Diligent.Audio;
using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Audio;
using Diligent.Engine.GUI;
using Diligent.Engine.Input;
using Diligent.Engine.Run;
using Diligent.GUI;
using Diligent.Settings;
using static Diligent.Core.Math;

/// Masquerade: the game's orchestrator, the project's run behaviour. The title, a round at the
/// ball under its HUD, the pause menu, and the results.
///
/// The title offers play alone, host, join or quit; the first two choose a map (Maps), then play
/// it alone or host it (the server on `Port`, waiting for each joiner's ready, then the map); or
/// joins a host: the connection first, from the title, then the host's map (named in its welcome)
/// loads, and the joiner says it is ready, so the map's networked entities are in place for the
/// host's first snapshot. The round itself is the scene's (Ball): this hears it. "InReach" (someone
/// to tag in front of you, or no longer), "HunterNear" (the hunter whose mark you are, near, or no
/// longer), "Hud" (four times a second: your points, the seconds left, your target's costume, your
/// place), "Note" (something happened to you, or a mask flared), "RoundOver" (everyone's points)
/// and "RoundStart" (the host began another round). Pause (Escape or Start) shows the pause menu,
/// holding the round still when playing alone (a networked round goes on). The title picks the
/// map; the save keeps each map's best round ("best.Palace", "best.Canal", "best.Gardens").
public sealed class Masquerade : RunBehavior
{
    /// How long the controls show as a round starts (s).
    private const float ControlsShown = 7.0f;

    /// The screens, on the engine GUI's screen stack (pushed by their documents' ids).
    private const string TitleDoc = "{64d2290b-4a4a-4463-9664-4d26ff378fcb}";

    private const string MapsDoc = "{4feb6699-49b4-4084-81a8-dbd1ab6ed562}";

    private const string JoinDoc = "{5892ffa6-1880-4bc2-bf16-fa43de864d81}";

    private const string ControlsDoc = "{5980727c-1667-4fa4-a61e-b99822236918}";

    private const string HudDoc = "{e9d1e624-2d6a-440f-bb54-76d50da672da}";

    private const string PauseDoc = "{ccdb332d-6434-4e4f-a974-e5c5d16f7b80}";

    private const string ResultsDoc = "{9116b544-3b12-471f-9d7d-08b9928bc2d7}";

    /// Each costume's portrait (Tools/portraits.py), in the costumes' order (rose, teal and gold
    /// gowns, black, plum and ivory coats), as the HUD's Image takes a texture: "{id}".
    private static readonly string[] Portraits =
    [
        "{b3ae6727-cfe8-41d1-b36c-8d90604b5eb6}", "{5b5f2144-62d9-49c3-9338-fbd3bb98ae9c}",
        "{29eee19c-af6c-4f4e-84e6-2a8f659ca049}", "{37c86bb0-4162-481f-8b63-584489455443}",
        "{9a317386-b4d1-4ba0-9340-71dcba978c1d}", "{8ab25bd6-5934-4a24-ab92-da2f67822ec4}",
    ];

    /// The clock warms for the round's last half minute.
    private const float LateSeconds = 30.0f;

    private static readonly Guid Palace = new Guid("cb1a25df-616d-4e38-b040-5644009b4b05");

    private static readonly Guid Canal = new Guid("e8679b2b-8721-4028-b783-739a8c9304b9");

    private static readonly Guid Gardens = new Guid("4d370681-0be5-4e07-bf79-bc9d1828b2ed");

    // sounds.py's: what the round says to the player, and the buttons.

    private static readonly Guid TagSound = new Guid("aeae5f98-819f-4917-82f3-91bdda222ae4");

    private static readonly Guid MissSound = new Guid("d73aba34-19a0-404e-a01f-2338880336ad");

    private static readonly Guid FlareSound = new Guid("57558ea3-c4e6-48e0-bc3e-14bbb3c13f72");

    private static readonly Guid ChimeSound = new Guid("42354f22-3be7-413d-a773-5ee1cc6debea");

    private static readonly Guid Fanfare = new Guid("5085afc1-b833-43bf-9e19-3338d804a867");

    private static readonly Guid Click = new Guid("fdc054cf-c4b6-481e-844a-8feb93a5ba5a");

    // Ball's notes.

    private const int NoteGotTarget = 1;

    private const int NoteMissed = 2;

    private const int NoteTagged = 3;

    private const int NoteFlare = 4;

    private const int NoteFull = 6;

    private const int Port = 7777;

    private const int Alone = 0;

    private const int Hosting = 1;

    private const int Joining = 2;

    /// How long a joiner waits for the host's welcome.
    private const float JoinSeconds = 8.0f;

    private const int NoBest = -100000;

    private bool m_inRound;

    private bool m_paused;

    /// How long the HUD's word shows yet.
    private float m_note;

    /// How long the points' change shows yet.
    private float m_delta;

    /// The points the HUD shows.
    private int m_shownScore;

    /// The mark whose portrait the HUD shows.
    private int m_shownCostume = -1;

    /// The clock in the round's last half minute.
    private bool m_late;

    /// The round's length, as its first report gave the time.
    private float m_roundSeconds;

    /// The "Menu" set pushed (HoldInput).
    private bool m_inputHeld;

    /// How long the controls panel shows yet.
    private float m_controlsShow;

    /// The title (or a page over it) is up: the camera sweeps before the dais.
    private bool m_onTitle;

    /// 0 the Palace, 1 the Canal, 2 the Gardens.
    private int m_map;

    private int m_mode = Alone;

    private string m_address = "127.0.0.1";

    /// A joiner: until it tells the host it is ready, once the host's map has loaded.
    private float m_readyIn = -1.0f;

    /// A joiner on the title: how long until it gives up on the host.
    private float m_joinWait = -1.0f;

    /// The controls page is up, over the title or the pause menu.
    private bool m_controlsOpen;

    /// The map page's Start hosts (else it plays alone).
    private bool m_hostChosen;

    public Masquerade()
    {
        Messages.Subscribe("Hud", value => Hud(value.AsFloat4()));
        Messages.Subscribe("HunterNear", value => HunterNear(value.AsInt() != 0));
        Messages.Subscribe("InReach", value => InReach(value.AsInt() != 0));
        Messages.Subscribe("Note", value => Note((int)value.AsInt()));
        Messages.Subscribe("RoundOver", value => RoundOver(value.AsFloat4()));
        Messages.Subscribe("RoundStart", _ => RoundStart());
    }

    private RunGui? Gui => FindService<RunGui>();

    private RunInput? Input => FindService<RunInput>();

    private ApplicationRun? Run => FindService<ApplicationRun>();

    private NetworkController? Net => FindService<NetworkController>();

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

    private void SetText(string id, string text)
    {
        if (Find(id) is Label label)
        {
            label.Text = text;
        }
    }

    private void Tween(string id, string value, float seconds, string easing) =>
        _ = Find(id)?.Animate("opacity", value, seconds, easing);

    private void SetTimeScale(float scale)
    {
        ApplicationRun? run = Run;
        if (run != null)
        {
            run.InstanceTimeScale = scale;
        }
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    public override void OnStart()
    {
        // A joiner hears the host's map in its welcome (Ball's Joined), here rather than in a
        // scene's behaviour, as it arrives while the title's scene is the one loaded.
        Net?.OnText("map", (_, name) => HostMap(name));
        ShowTitle();
    }

    // ---- the title ----

    private void ShowTitle()
    {
        m_inRound = false;
        m_onTitle = true;
        m_paused = false;
        m_controlsOpen = false; // the stack is cleared below
        SetTimeScale(0.0f); // whatever is behind the title holds still
        HoldInput();
        Screens?.Clear();
        _ = Screens?.PushDocument(TitleDoc);
        Wire("solo-btn", _ => Solo());
        Wire("host-btn", _ => Host());
        if (!NetworkController.CanHost && (Find("host-btn") is UIWidget host))
        {
            host.AddClass("gone"); // a browser cannot host; it joins a host's ball
        }

        Wire("join-btn", _ => Join());
        Wire("controls-btn", _ => OpenControls());
        Wire("quit-btn", _ => Quit());
    }

    // ---- the controls page, over the title or the pause menu ----

    private void OpenControls()
    {
        Sound(Click);
        _ = Screens?.PushDocument(ControlsDoc);
        Wire("controls-back", _ => CloseControls());
        m_controlsOpen = true;
    }

    /// Its Back, or the game's Pause (Escape, Start): the screen stack's own back would also reach
    /// the pause menu under it, as Escape is the game's Pause too.
    private void CloseControls()
    {
        if (!m_controlsOpen)
        {
            return;
        }

        Sound(Click);
        m_controlsOpen = false;
        _ = Screens?.Pop();
    }

    // ---- the map, to play alone or to host: a card each, the chosen one lit, then Start ----

    private void ShowMaps(bool host)
    {
        m_hostChosen = host;
        _ = Screens?.PushDocument(MapsDoc);
        SetText("maps-heading", host ? "Host a ball" : "Play alone");
        if (Find("maps-start") is ButtonBase start)
        {
            start.Text = host ? "Host" : "Play";
        }

        Wire("map-0", _ => Choose(0, true));
        Wire("map-1", _ => Choose(1, true));
        Wire("map-2", _ => Choose(2, true));
        if (Find("map-1") is Node canal)
        {
            canal.Enabled = Canal != Guid.Empty;
        }

        if (Find("map-2") is Node gardens)
        {
            gardens.Enabled = Gardens != Guid.Empty;
        }

        for (int map = 0; map < 3; ++map)
        {
            SetText("map-best-" + Number(map), BestLine(map));
        }

        Wire("maps-start", _ => StartChosen());
        Wire("maps-back", _ => Back());
        SetText("net-status", string.Empty);
        Choose(m_map, false);
    }

    /// The chosen card lit; a click on it chooses, Start then plays or hosts it.
    private void Choose(int map, bool click)
    {
        if (click)
        {
            Sound(Click);
        }

        m_map = map;
        for (int i = 0; i < 3; ++i)
        {
            if (Find("map-" + Number(i)) is not UIWidget card)
            {
                continue;
            }

            if (i == map)
            {
                card.AddClass("chosen");
            }
            else
            {
                card.RemoveClass("chosen");
            }
        }
    }

    private void Back()
    {
        Sound(Click);
        _ = Screens?.Pop();
    }

    private static string MapTitle(int map) =>
        (map == 0) ? "the Palace" : ((map == 1) ? "the Canal" : "the Gardens");

    private void Solo()
    {
        Sound(Click);
        ShowMaps(false);
    }

    private void Host()
    {
        Sound(Click);
        ShowMaps(true);
    }

    /// The map page's Start: play the chosen map alone, or host it.
    private void StartChosen()
    {
        Sound(Click);
        if (!m_hostChosen)
        {
            m_mode = Alone;
            StartRound();
            return;
        }

        NetworkController? net = Net;
        if ((net == null) || !net.StartServer(Port))
        {
            SetText("net-status", "Could not host on port " + Number(Port));
            return;
        }

        m_mode = Hosting;
        net.WaitForReady(true); // a joiner hears no state until it has loaded this map
        StartRound();
    }

    // ---- joining: the address, then Join; the map is the host's ----

    private void Join()
    {
        Sound(Click);
        _ = Screens?.PushDocument(JoinDoc);
        if (Find("address") is TextField address)
        {
            address.Text = m_address;
        }

        Wire("join-go", _ => JoinGo());
        Wire("join-back", _ => Back());
        SetText("net-status", string.Empty);
    }

    private void JoinGo()
    {
        Sound(Click);
        if (m_joinWait >= 0.0f)
        {
            return; // already waiting for the host
        }

        string typed = (Find("address") as TextField)?.Text ?? string.Empty;
        m_address = (typed.Length > 0) ? typed : "127.0.0.1";

        // Connect from the title; the host's welcome names its map, which then loads (HostMap).
        if (!(Net?.Connect(m_address, Port) ?? false))
        {
            SetText("net-status", "Could not reach " + m_address);
            return;
        }

        m_mode = Joining;
        m_joinWait = JoinSeconds;
        SetText("net-status", "Joining " + m_address + "...");
    }

    /// A joiner: the host's map. It loads, and once it is ready the host's state begins.
    private void HostMap(string name)
    {
        if (!(Net?.IsClient ?? false) || (m_mode != Joining) || (m_joinWait < 0.0f))
        {
            return;
        }

        m_joinWait = -1.0f;
        m_map = (name == "Canal") ? 1 : ((name == "Gardens") ? 2 : 0);
        SetText("net-status", "Joining " + MapTitle(m_map) + "...");
        StartRound();
        m_readyIn = 0.2f; // once the map has loaded, a moment more for its first frame
    }

    private static string MapName(int map) =>
        (map == 0) ? "Palace" : ((map == 1) ? "Canal" : "Gardens");

    private string BestLine(int map)
    {
        int best = Saves?.GetInt("best." + MapName(map), NoBest) ?? NoBest;
        return (best == NoBest) ? "No round played yet" : ("Best round: " + Number(best) + " points");
    }

    private void Quit()
    {
        Sound(Click);
        Run?.RequestExit(0);
    }

    // ---- a round ----

    private void StartRound()
    {
        LeaveTitle();
        m_paused = false;
        m_inRound = true;
        m_note = 0.0f;
        Screens?.Clear();
        _ = Screens?.PushDocument(HudDoc);
        SetText("hud-target", string.Empty);
        SetText("hud-score", "0");
        m_shownScore = 0;
        m_shownCostume = -1;
        m_roundSeconds = 0.0f;
        m_late = false;
        Tween("hud-controls", "1", 0.3f, "ease"); // from the sheet's 0
        m_controlsShow = ControlsShown;
        LetGo(); // time again, and the player's input: a round may start from any menu
        _ = Run?.LoadScene((m_map == 0) ? Palace : ((m_map == 1) ? Canal : Gardens));
    }

    /// The camera back behind the player (CameraRig) as the title gives way to a round.
    private void LeaveTitle()
    {
        if (m_onTitle)
        {
            m_onTitle = false;
            Run?.Emit("TitleView", -1.0f);
        }
    }

    public override void OnUpdate(float deltaTime)
    {
        RunInput? input = Input;
        if (m_controlsOpen && (input != null) && input.WasPressed("Pause"))
        {
            CloseControls();
            return;
        }

        // A joiner on the title, waiting for the host's welcome.
        if (m_joinWait >= 0.0f)
        {
            m_joinWait -= deltaTime;
            if (m_joinWait < 0.0f)
            {
                Net?.Disconnect();
                m_mode = Alone;
                SetText("net-status", "Could not reach " + m_address);
            }
        }

        if (!m_inRound)
        {
            if (m_onTitle)
            {
                Run?.Emit("TitleView", deltaTime); // CameraRig sweeps before the dais
            }

            return;
        }

        if ((m_readyIn >= 0.0f) && (Run?.SceneReady ?? false))
        {
            m_readyIn -= deltaTime;
            if (m_readyIn < 0.0f)
            {
                Net?.Ready();
            }
        }

        if ((input != null) && input.WasPressed("Pause"))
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

        if (m_controlsShow > 0.0f)
        {
            m_controlsShow -= deltaTime;
            if (m_controlsShow <= 0.0f)
            {
                Tween("hud-controls", "0", 0.6f, "ease");
            }
        }

        if (m_note > 0.0f)
        {
            m_note -= deltaTime;
            if (m_note <= 0.0f)
            {
                Tween("hud-note", "0", 0.5f, "ease");
            }
        }

        if (m_delta > 0.0f)
        {
            m_delta -= deltaTime;
            if (m_delta <= 0.0f)
            {
                Tween("hud-delta", "0", 0.6f, "ease");
            }
        }
    }

    // ---- what the round reports ----

    private void Hud(Float4 hud)
    {
        if (!m_inRound)
        {
            return;
        }

        int costume = (int)hud.Z;
        SetText("hud-target", CostumeName(costume));

        // In its colour: the sheet's class for the costume.
        if (Find("hud-target") is UIWidget mark)
        {
            for (int c = 0; c < 6; ++c)
            {
                mark.RemoveClass("costume-" + Number(c));
            }

            mark.AddClass("costume-" + Number(costume));
        }

        // Only as the mark changes: setting the picture again would load it again, blank meanwhile.
        if ((costume != m_shownCostume) && (costume >= 0) && (costume < Portraits.Length))
        {
            m_shownCostume = costume;
            if (Find("hud-portrait") is Image portrait)
            {
                portrait.Source = Portraits[costume];
            }
        }

        // The points, and each change floating beside them a moment, gold up, red down.
        int score = (int)hud.X;
        if (score != m_shownScore)
        {
            int change = score - m_shownScore;
            m_shownScore = score;
            SetText("hud-score", Number(score));
            SetText("hud-delta", ((change > 0) ? "+" : string.Empty) + Number(change));
            if (Find("hud-delta") is UIWidget delta)
            {
                delta.RemoveClass((change > 0) ? "loss" : "gain");
                delta.AddClass((change > 0) ? "gain" : "loss");
            }

            Tween("hud-delta", "1", 0.15f, "ease");
            m_delta = 1.4f;
        }

        // The time over a bar of the round left (the round's length: the first time it reports).
        m_roundSeconds = Max(m_roundSeconds, hud.Y);
        SetText("hud-time", Clock(hud.Y));
        if (Find("hud-timebar") is ProgressBar bar)
        {
            bar.Value = (m_roundSeconds > 0.0f) ? (hud.Y / m_roundSeconds) : 0.0f;
        }

        // Only as it changes: the class set again each report would start its pulse over.
        bool late = (hud.Y <= LateSeconds) && (hud.Y > 0.0f);
        if (late != m_late)
        {
            m_late = late;
            if (Find("hud-clock") is UIWidget clockCard)
            {
                if (late)
                {
                    clockCard.AddClass("late");
                }
                else
                {
                    clockCard.RemoveClass("late");
                }
            }
        }

        SetText("hud-rank", Place((int)hud.W) + " of 4");
    }

    /// The hunter whose mark you are, near (Ball): a quiet line under your mark while it is.
    private void HunterNear(bool yes)
    {
        if (m_inRound)
        {
            Tween("hud-near", yes ? "1" : "0", yes ? 0.3f : 0.8f, "ease");
        }
    }

    /// Someone to tag in front of you (Ball): Tag's prompt shows by your hunter's line of sight.
    private void InReach(bool yes)
    {
        if (m_inRound)
        {
            Tween("hud-tag", yes ? "1" : "0", 0.15f, "ease");
        }
    }

    private void Note(int what)
    {
        if (!m_inRound)
        {
            return;
        }

        switch (what)
        {
            case NoteGotTarget:
                Sound(TagSound);
                ShowNote("Your mark is tagged. They will be back, dressed anew");
                break;

            case NoteMissed:
                Sound(MissSound);
                ShowNote("Wrong guest! Your mask flares");
                break;

            case NoteTagged:
                Sound(MissSound);
                ShowNote("Tagged! A new costume, somewhere else");
                break;

            case NoteFlare:
                Sound(FlareSound);
                ShowNote("A mask flares: a hunter, there");
                break;

            case NoteFull:
                Sound(ChimeSound);
                ShowNote("Every seat is taken: you are watching");
                break;
        }
    }

    private void RoundOver(Float4 scores)
    {
        if (!m_inRound)
        {
            return;
        }

        m_inRound = false;
        HoldStill();
        Sound(Fanfare);
        int you = (int)scores.X;
        string key = "best." + MapName(m_map);
        SaveValues? saves = Saves;
        int best = saves?.GetInt(key, NoBest) ?? NoBest;
        bool record = you > best;
        if (record && (saves != null))
        {
            _ = saves.SetInt(key, you);
            _ = FindService<RunSaves>()?.Flush();
        }

        int rank = 1;
        rank += (scores.Y > scores.X) ? 1 : 0;
        rank += (scores.Z > scores.X) ? 1 : 0;
        rank += (scores.W > scores.X) ? 1 : 0;
        _ = Screens?.PushDocument(ResultsDoc);
        SetText("res-title", (rank == 1) ? "The ball is yours" : "The music stops");
        SetText("res-you", "You came " + Place(rank) + " with " + Number(you) + " points");

        // Every hunter by points, the most first (yours first among equals), your row lit.
        string[] names = ["You", "Hunter 1", "Hunter 2", "Hunter 3"];
        int[] points = [you, (int)scores.Y, (int)scores.Z, (int)scores.W];
        int[] order = [0, 1, 2, 3];
        for (int i = 1; i < 4; ++i)
        {
            for (int j = i; (j > 0) && (points[order[j]] > points[order[j - 1]]); --j)
            {
                (order[j], order[j - 1]) = (order[j - 1], order[j]);
            }
        }

        for (int row = 0; row < 4; ++row)
        {
            int who = order[row];
            string at = Number(row);
            SetText("rank-place-" + at, Place(row + 1));
            SetText("rank-name-" + at, names[who]);
            SetText("rank-points-" + at, Number(points[who]));
            if (Find("rank-" + at) is UIWidget line)
            {
                if (who == 0)
                {
                    line.AddClass("you");
                }
                else
                {
                    line.RemoveClass("you");
                }
            }
        }

        SetText("res-best", record ? "Your best round yet" : ("Your best: " + Number(best) + " points"));
        Wire("again-btn", _ => Again());
        if (Find("again-btn") is Node again)
        {
            again.Visible = m_mode != Joining; // the host starts the next round
        }

        Wire("title-btn", _ => BackToTitle());
    }

    /// The host started another round in the same scene: a joiner leaves its results for it.
    private void RoundStart()
    {
        if (m_inRound || (m_mode != Joining))
        {
            return;
        }

        EnterRound();
    }

    // ---- the pause menu ----

    private void Pause()
    {
        m_paused = true;
        HoldStill();
        m_controlsShow = 0.0f;
        Tween("hud-controls", "0", 0.0f, "ease"); // the menu shows them itself
        _ = Screens?.PushDocument(PauseDoc);
        Wire("resume-btn", _ => Resume());
        Wire("restart-btn", _ => Again());
        if (Find("restart-btn") is Node restart)
        {
            restart.Visible = m_mode != Joining; // the host's to start over
        }

        Wire("title-btn", _ => BackToTitle());
        Wire("pause-controls-btn", _ => OpenControls());
    }

    private void Resume()
    {
        if (!m_paused)
        {
            return;
        }

        m_paused = false;
        _ = Screens?.Pop();
        Sound(Click);
        LetGo();
    }

    /// Another round: alone, the map afresh; hosting, the same scene goes on (the players' hunters
    /// with it) and the Ball starts over ("Restart").
    private void Again()
    {
        Sound(Click);
        if (m_mode == Hosting)
        {
            EnterRound();
            Run?.Emit("Restart", 0); // Ball starts over
            return;
        }

        StartRound();
    }

    /// Under any menu the player's actions read released: the input map's "Menu" set (Pause
    /// alone) is pushed as the only one in effect, and a press already held when it opens or
    /// closes stays latched until let go, so the press that works a menu's button is never a Tag.
    /// Once, however many menus ask.
    private void HoldInput()
    {
        if (!m_inputHeld)
        {
            Input?.PushSet("Menu");
            m_inputHeld = true;
        }
    }

    private void ReleaseInput()
    {
        if (m_inputHeld)
        {
            Input?.PopSet();
            m_inputHeld = false;
        }
    }

    /// Alone, the scene stops behind a menu too. In a networked round it goes on (the host runs
    /// the world for everyone, and a joiner's scene must keep hearing the host: a new round, say).
    private void HoldStill()
    {
        HoldInput();
        if (m_mode == Alone)
        {
            SetTimeScale(0.0f);
        }
    }

    private void LetGo()
    {
        SetTimeScale(1.0f);
        ReleaseInput();
    }

    /// The HUD over the scene that is already running.
    private void EnterRound()
    {
        LeaveTitle();
        Screens?.Clear();
        _ = Screens?.PushDocument(HudDoc);
        m_inRound = true;
        m_paused = false;
        m_note = 0.0f;
        LetGo();
    }

    private void BackToTitle()
    {
        Sound(Click);
        if (m_mode != Alone)
        {
            Net?.Disconnect();
            m_mode = Alone;
        }

        m_readyIn = -1.0f;
        m_joinWait = -1.0f;
        ShowTitle();
    }

    private void Sound(Guid clip) =>
        _ = FindService<RunAudio>()?.PlayOneShot(clip, AudioBus.Effects, 0.8f);

    private void ShowNote(string text)
    {
        SetText("hud-note", text);
        Tween("hud-note", "1", 0.15f, "ease"); // from the sheet's 0, or a fade going
        m_note = 3.0f;
    }

    /// In blender/guest.py's costume order, which the crowd and the looks follow.
    private static string CostumeName(int costume) => costume switch
    {
        0 => "a rose gown",
        1 => "a teal gown",
        2 => "a gold gown",
        3 => "a black coat",
        4 => "a plum coat",
        _ => "an ivory coat",
    };

    private static string Place(int p) =>
        (p == 1) ? "1st" : ((p == 2) ? "2nd" : ((p == 3) ? "3rd" : "4th"));

    /// m:ss
    private static string Clock(float seconds)
    {
        int s = (int)seconds;
        int m = s / 60;
        s %= 60;
        return Number(m) + ":" + ((s < 10) ? "0" : string.Empty) + Number(s);
    }
}
