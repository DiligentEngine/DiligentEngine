using System;
using System.Globalization;
using Diligent.Audio;
using Diligent.Behavior;
using Diligent.Core;
using Diligent.Engine.Audio;
using Diligent.Engine.GUI;
using Diligent.Engine.Input;
using Diligent.Engine.Run;
using Diligent.GUI;
using Diligent.Settings;

/// PlatformerGame: the run's orchestrator (the reserved class Game). The title screen, the levels
/// in order with an intro and a clear tally each, the pause menu, the fades between them, the HUD,
/// and the stakes.
///
/// THE STAKES: a run has three lives. A fall or a hit costs one; a heart found in a level gives one
/// back, and so does every 50th coin. The last life lost is the game over, and trying again starts
/// the run over from the first level.
///
/// THE SCORE: a coin is 100, a stomped enemy 200, a level's gem 500, and a clear adds a bonus for
/// every second under the level's par time and 1000 for a level without a fall. Each clear earns up
/// to three stars: all the coins, no falls, under par. A level's best score, stars and time, and
/// the best run, are saved (RunSaves) and shown on the title.
///
/// The flow is ONE STATE MACHINE on the run's REAL clock (ApplicationRun.RealDeltaTime), because
/// the game sits at TimeScale 0 on every screen but play: the title, an intro, a pause, a clear.
///
/// A level's coins announce themselves ("CoinRegistered") and report pickups ("CoinCollected"),
/// enemies report stomps ("EnemyDefeated"), pickups report hearts and gems ("LifeCollected",
/// "GemCollected"), the player reports falls ("PlayerDied"), and the goal flag ends the level
/// ("GoalReached"). In a run the scene bus IS the run bus, so all of them reach this class.
public sealed class PlatformerGame : RunBehavior
{
    /// The screens, on the engine GUI (Tools/ui, imported by Tools/importui.py): their documents
    /// by asset id, as importui.py made them (a re-import keeps them).
    private const string HudDoc = "{35423ffd-3c43-44e3-bc02-95c51b8f5d1b}";
    private const string TitleDoc = "{dbd94338-4593-4f8b-a3e9-385cb17c368f}";
    private const string IntroDoc = "{e1647095-694c-4f80-9a4b-2894c3d743fc}";
    private const string PauseDoc = "{588f1265-0dd3-4127-acd1-f59e99a9f23b}";
    private const string ClearDoc = "{47f5302a-c749-4dae-ace8-1b360a9c3aa2}";
    private const string VictoryDoc = "{3bbd7c96-c3dd-4c8a-9bcd-bf8521b09e74}";
    private const string FadeDoc = "{7cbd0304-ba4f-4060-baac-972299df68d0}";
    private const string SettingsDoc = "{2faba737-8480-4387-964e-f0e7d7dd1888}";
    private const string GameOverDoc = "{90e4307f-bca1-4128-bf75-cda8082cba6b}";

    private static readonly Guid Level1 = new Guid("7ef17146-c211-4f23-b993-7ef6e218c4ee");
    private static readonly Guid Level2 = new Guid("f3fa2f6f-5e0e-4cf0-8b3f-ade2e15cbeb4");
    private static readonly Guid Level3 = new Guid("64a5b1e6-32a0-4285-9554-6a6d552b8165");
    private static readonly Guid Level4 = new Guid("4b23ed07-e0d0-4119-8d8f-47dfb7e9c3d3");
    private static readonly Guid Level5 = new Guid("c8bc4b37-cd10-43c6-adf7-cbde839a5b81");

    /// Music: CodeManu's Platformer Game Music Pack (CC-BY 3.0) and Juhani Junkala's Chiptune
    /// Adventures (CC0); see CREDITS.md.
    private static readonly Guid MenuMusic = new Guid("dbfda0b7-e93c-414d-8d23-1acf2d38d70b");
    private static readonly Guid Level1Music = new Guid("0c1e1bc7-3da2-431d-aa24-323d0494bc09");
    private static readonly Guid Level2Music = new Guid("e95ea8f0-6428-46b3-9a61-3ef7b0fd2bba");
    private static readonly Guid Level3Music = new Guid("6886608d-d090-47e0-b1db-ea78df317335");
    private static readonly Guid ButtonSound = new Guid("347fbdc5-01bd-4739-88da-205ed4fcd486");
    private static readonly Guid ClearJingle = new Guid("bd7ba120-9a8f-4d77-b316-d47a28ace07d");
    private static readonly Guid VictoryJingle = new Guid("578a5779-af2b-4987-af2c-3a34447e9d7a");

    /// Audio/powerUp7 (Kenney, CC0): the tally's tick and a star landing, pitched up as they go.
    private static readonly Guid Chime = new Guid("35a2d742-1c8b-4f6e-9782-9a6cc528010b");

    private const float MusicVolume = 0.55f;
    private const int LevelCount = 5;
    private const int StartLives = 3;
    private const int MaxLives = 9;
    private const int CoinsPerLife = 50;
    private const int CoinPoints = 100;
    private const int StompPoints = 200;
    private const int GemPoints = 500;
    private const int SecondPoints = 20;
    private const int FlawlessPoints = 1000;
    private const float FadeSeconds = 0.45f;

    /// After the last life goes, the poof plays out before the game over card.
    private const float DyingSeconds = 1.1f;

    /// How long the clear card waits once its tally is done before the next level comes on its own.
    private const float ClearHoldSeconds = 4.0f;

    private enum Phase
    {
        Title,
        Settings,
        FadingOut,
        FadingIn,
        Intro,
        Playing,
        Paused,
        Dying,
        GameOver,
        Cleared,
        Victory,
    }

    private Phase m_phase = Phase.Title;

    /// Real seconds in the current phase.
    private float m_timer;

    /// Where a fade out lands: the title, or level m_nextLevel.
    private bool m_toTitle;
    private int m_nextLevel;

    /// The phase a fade in reveals.
    private Phase m_afterFade = Phase.Intro;
    private Node? m_fade;

    /// The track playing: 0 none, 1 the menu's, 2 + n level n's. A track asked for again keeps
    /// playing rather than restarting.
    private int m_track;

    // ---- the run ----
    private int m_lives = StartLives;

    /// Points banked by the levels cleared so far.
    private int m_score;

    /// Coins toward the next extra life.
    private int m_lifeCoins;
    private int m_runStars;
    private int m_allCoins;
    private int m_allCoinTotal;
    private int m_allFalls;
    private float m_allTime;

    /// The score the HUD shows, rolling up toward the real one.
    private float m_shownScore;

    // ---- this level ----
    private int m_level;
    private int m_coins;
    private int m_coinTotal;
    private int m_falls;
    private int m_stomps;
    private bool m_gem;
    private float m_time;

    // ---- the clear tally ----
    private int m_timeBonus;
    private int m_flawless;
    private int m_levelScore;
    private int m_stars;
    private bool m_newBest;

    /// The tally's steps done so far, and whether the player skipped to the end.
    private int m_tallyStep;
    private bool m_tallyDone;

    public PlatformerGame()
    {
        // A level's coins, enemies, pickups, the player and the goal all report here: in a run
        // the scene bus IS the run bus.
        Messages.Subscribe("CoinRegistered", v => CoinRegistered((int)v.AsInt()));
        Messages.Subscribe("CoinCollected", v => CoinCollected((int)v.AsInt()));
        Messages.Subscribe("EnemyDefeated", v => EnemyDefeated((int)v.AsInt()));
        Messages.Subscribe("GemCollected", _ => GemCollected());
        Messages.Subscribe("LifeCollected", _ => LifeCollected());
        Messages.Subscribe("PlayerDied", _ => PlayerDied());
        Messages.Subscribe("GoalReached", _ => GoalReached());
    }

    private RunGui? Gui => FindService<RunGui>();

    private RunAudio? Audio => FindService<RunAudio>();

    private RunInput? Input => FindService<RunInput>();

    private ApplicationRun? Run => FindService<ApplicationRun>();

    private SaveValues? Saves => FindService<RunSaves>()?.Global.Values;

    private ScreenStack? Screens => Gui?.Screens;

    /// The TOP SCREEN FIRST: one just cleared or popped away is still in the tree while its exit
    /// plays, with the same ids, and would be found first. Null when there is none: a level's
    /// coins and enemies report while the title is up, before there is a HUD.
    private Node? Find(string id)
    {
        Screen? top = Screens?.Top;
        Node? found = top?.FindElement(id);
        return found ?? Gui?.Find(id);
    }

    private void Wire(string id, EventType type, EventCallback handler) =>
        _ = Find(id)?.AddEventListener(type, handler);

    private void SetText(string id, string text)
    {
        if (Find(id) is Label label)
        {
            label.Text = text;
        }
    }

    /// Shown or hidden at once (the sheet starts what waits for its moment at opacity 0).
    private void Show(string id, bool shown) =>
        // A tween of no length replaces the last.
        _ = Find(id)?.Animate("opacity", shown ? "1" : "0", 0.0f, "linear");

    /// Grows to `scale` and back over `seconds`: a counter that just changed.
    private void Pulse(string id, float scale, float seconds)
    {
        Node? node = Find(id);
        _ = node?.Animate("transform",
                string.Create(CultureInfo.InvariantCulture, $"scale({scale})"), seconds * 0.5f,
                "ease-out")
            .From("scale(1)").Repeat(2).PingPong();
    }

    private static Guid LevelScene(int index) => index switch
    {
        1 => Level2,
        2 => Level3,
        3 => Level4,
        4 => Level5,
        _ => Level1,
    };

    /// The later levels reuse the first ones' tracks.
    private static Guid LevelMusic(int index) => index switch
    {
        1 => Level2Music,
        2 => Level3Music,
        3 => Level1Music,
        4 => Level2Music,
        _ => Level1Music,
    };

    private static string LevelName(int index) => index switch
    {
        1 => "Crab Crossing",
        2 => "Sky Climb",
        3 => "Bee Meadow",
        4 => "Cloud Fortress",
        _ => "Grassy Hills",
    };

    /// A clear in this many seconds or fewer earns the time star, and every second under it
    /// scores.
    private static float LevelPar(int index) => index switch
    {
        1 => 50.0f,
        2 => 60.0f,
        3 => 70.0f,
        4 => 85.0f,
        _ => 40.0f,
    };

    public override void OnStart()
    {
        // The default scene is the title's backdrop, frozen behind the menu.
        SetTimeScale(0.0f);
        ShowTitle();
    }

    public override void OnStop() => Screens?.Clear();

    public override void OnUpdate(float deltaTime)
    {
        ApplicationRun? run = Run;
        RunInput? input = Input;
        float real = run?.RealDeltaTime ?? deltaTime;
        m_timer += real;

        switch (m_phase)
        {
            case Phase.FadingOut:
                if (m_timer >= FadeSeconds)
                {
                    Arrive();
                }

                break;

            case Phase.FadingIn:
                if (m_timer >= FadeSeconds)
                {
                    _ = Screens?.Pop(); // the fade layer, on top since the fade began
                    Enter(m_afterFade);
                    if (m_afterFade == Phase.Intro)
                    {
                        // The level's card drops in from above and settles with a bounce.
                        Node? card = Find("intro-card");
                        _ = card?.Animate("transform", "translateY(0px)", 0.55f, "ease-out-back")
                            .From("translateY(-260px)");
                        _ = card?.Animate("opacity", "1", 0.25f, "linear").From("0");
                    }
                }

                break;

            case Phase.Intro:
                // On the RELEASE: the press lands while the level is still frozen, so the player
                // never sees it and does not jump the moment play starts.
                if ((input != null) && input.WasReleased("Jump"))
                {
                    _ = Screens?.Pop(); // the intro banner
                    SetTimeScale(1.0f);
                    Enter(Phase.Playing);
                }

                break;

            case Phase.Playing:
                m_time += deltaTime;
                SetText("hud-time", Clock(m_time));
                RollScore(real, m_score + LevelPoints());
                if ((input != null) && input.WasPressed("Pause"))
                {
                    Pause();
                }

                break;

            case Phase.Dying:
                RollScore(real, m_score + LevelPoints());
                if (m_timer >= DyingSeconds)
                {
                    ShowGameOver();
                }

                break;

            case Phase.Settings:
                if ((input != null) && input.WasPressed("Pause"))
                {
                    SettingsBack();
                }

                break;

            case Phase.Paused:
                if ((input != null) && input.WasPressed("Pause"))
                {
                    Resume();
                }

                break;

            case Phase.Cleared:
                // The clear's points are banked: the HUD catches up under the card.
                RollScore(real, m_score);
                UpdateTally();
                break;

            default:
                break;
        }
    }

    // ---- run events ----
    private void CoinRegistered(int count)
    {
        m_coinTotal += count;
        RefreshHud();
    }

    private void CoinCollected(int value)
    {
        if (m_phase != Phase.Playing)
        {
            return;
        }

        m_coins += value;
        Popup("+" + Points(value * CoinPoints));
        Pulse("hud-coin", 1.35f, 0.25f);
        m_lifeCoins += value;
        if (m_lifeCoins >= CoinsPerLife)
        {
            m_lifeCoins -= CoinsPerLife;
            GainLife();
        }

        RefreshHud();
    }

    private void EnemyDefeated(int count)
    {
        if (m_phase != Phase.Playing)
        {
            return;
        }

        m_stomps += count;
        Popup("+" + Points(count * StompPoints));
        RefreshHud();
    }

    private void GemCollected()
    {
        if (m_phase != Phase.Playing)
        {
            return;
        }

        m_gem = true;
        Popup("+" + Points(GemPoints));
        RefreshHud(); // shows it
        _ = Find("hud-gem")?.Animate("transform", "scale(1)", 0.45f, "ease-out-back")
            .From("scale(0)");
    }

    private void LifeCollected()
    {
        if (m_phase == Phase.Playing)
        {
            GainLife();
        }
    }

    private void PlayerDied()
    {
        if (m_phase != Phase.Playing)
        {
            return;
        }

        m_falls += 1;
        m_lives -= 1;
        Pulse("hud-heart", 0.6f, 0.35f); // the heart shrinks and comes back: a life gone
        RefreshHud();
        if (m_lives > 0)
        {
            return;
        }

        // The poof plays out, the pad gives a long low rumble, then the card.
        Input?.Rumble(0.9f, 0.2f, 0.6f);
        RunAudio? audio = Audio;
        if (audio != null)
        {
            audio.SetVoiceVolume(audio.MusicVoice(), 0.15f, 0.8f);
        }

        Enter(Phase.Dying);
    }

    private void GoalReached()
    {
        if (m_phase != Phase.Playing)
        {
            return;
        }

        // Time runs on under the card: the confetti flies and the player stands and watches.
        float par = LevelPar(m_level);
        m_timeBonus = (m_time < par) ? ((int)(par - m_time) * SecondPoints) : 0;
        m_flawless = (m_falls == 0) ? FlawlessPoints : 0;
        m_levelScore = LevelPoints() + m_timeBonus + m_flawless;
        m_stars = 0;
        if (m_coins >= m_coinTotal)
        {
            m_stars += 1;
        }

        if (m_falls == 0)
        {
            m_stars += 1;
        }

        if (m_time <= par)
        {
            m_stars += 1;
        }

        m_newBest = SaveLevel(m_level, m_levelScore, StarMask(), m_time);
        m_score += m_levelScore;
        m_runStars += m_stars;
        m_allCoins += m_coins;
        m_allCoinTotal += m_coinTotal;
        m_allFalls += m_falls;
        m_allTime += m_time;
        _ = Audio?.PlayOneShot(ClearJingle);
        _ = Screens?.PushDocument(ClearDoc);
        SetText("star-3-caption", "Under " + Clock(par));
        SetText("tally-total", "0");
        SetText("clear-best", string.Empty);
        SetText("clear-next", string.Empty);
        m_tallyStep = 0;
        m_tallyDone = false;
        Enter(Phase.Cleared);
    }

    // ---- buttons (a GUI event's handlers; what they do, the flow below runs too) ----
    private void OnPlay()
    {
        Click();
        StartRun();
    }

    /// The volumes, on the audio buses the player saves when it exits, and the graphics quality
    /// level, which the player keeps: a change made here is there next time without the game
    /// storing anything itself.
    private void OnSettings()
    {
        Click();
        _ = Screens?.PushDocument(SettingsDoc);
        BindVolume("master", AudioBus.Master);
        BindVolume("music", AudioBus.Music);
        BindVolume("effects", AudioBus.Effects);
        BindQuality();
        Wire("settings-back-btn", EventType.MouseClick, _ => SettingsBack());
        Enter(Phase.Settings);
    }

    // ---- the flow ----
    private void SettingsBack()
    {
        Click();
        _ = Screens?.Pop(); // the settings screen; the title is under it
        Enter(Phase.Title);
    }

    private void Resume()
    {
        Click();
        _ = Screens?.Pop(); // the pause menu
        SetTimeScale(1.0f);
        Enter(Phase.Playing);
    }

    private void Enter(Phase phase)
    {
        m_phase = phase;
        m_timer = 0.0f;
    }

    private void SetTimeScale(float scale)
    {
        ApplicationRun? run = Run;
        if (run != null)
        {
            run.InstanceTimeScale = scale;
        }
    }

    private void StartRun()
    {
        m_lives = StartLives;
        m_score = 0;
        m_shownScore = 0.0f;
        m_lifeCoins = 0;
        m_runStars = 0;
        m_allCoins = 0;
        m_allCoinTotal = 0;
        m_allFalls = 0;
        m_allTime = 0.0f;
        FadeToLevel(0);
    }

    /// A bound volume row: its slider at the bus's level, its readout, and the handler.
    private void BindVolume(string row, AudioBus bus)
    {
        if (Find(row + "-slider") is not Slider slider)
        {
            return;
        }

        slider.Value = Audio?.BusVolume(bus) ?? 1.0f;
        ShowVolume(row, (float)slider.Value);

        // Each step as the slider moves. The effects row also clicks, to hear the level being
        // set; the music is heard anyway.
        Wire(row + "-slider", EventType.Input, _ =>
        {
            VolumeChanged(row, bus);
            if (bus == AudioBus.Effects)
            {
                Click();
            }
        });
    }

    private void VolumeChanged(string row, AudioBus bus)
    {
        if (Find(row + "-slider") is not Slider slider)
        {
            return;
        }

        float level = (float)slider.Value;
        Audio?.SetBusVolume(bus, level);
        ShowVolume(row, level);
    }

    private void ShowVolume(string row, float level) =>
        SetText(row + "-value",
            ((int)((level * 100.0f) + 0.5f)).ToString(CultureInfo.InvariantCulture) + "%");

    /// The graphics row: a step per quality level the game offers, at the one it plays at. A step
    /// switches at once, and the player keeps the choice for the next run.
    private void BindQuality()
    {
        QualityLevels? levels = FindService<QualityLevels>();
        if ((levels == null) || (Find("quality-slider") is not Slider slider))
        {
            return;
        }

        string current = levels.Current();
        int at = 0;
        for (int i = 0; i < levels.Count(); i++)
        {
            if (levels.Label(i) == current)
            {
                at = i;
            }
        }

        slider.Max = (levels.Count() > 0) ? (levels.Count() - 1) : 0.0;
        slider.Value = at;
        SetText("quality-value", current);
        Wire("quality-slider", EventType.Input, _ => QualityChanged());
    }

    private void QualityChanged()
    {
        QualityLevels? levels = FindService<QualityLevels>();
        if ((levels == null) || (Find("quality-slider") is not Slider slider))
        {
            return;
        }

        int index = (int)(slider.Value + 0.5);
        if ((index >= 0) && (index < levels.Count()) && levels.Set(levels.Label(index)))
        {
            SetText("quality-value", levels.Label(index));
        }
    }

    private void ShowTitle()
    {
        Music(1);
        Screens?.Clear();
        _ = Screens?.PushDocument(TitleDoc);
        Wire("play-btn", EventType.MouseClick, _ => OnPlay());
        Wire("settings-btn", EventType.MouseClick, _ => OnSettings());
        Wire("quit-btn", EventType.MouseClick, _ =>
        {
            Click();
            Run?.RequestExit(0);
        });

        SetText("title-stars", SavedStars().ToString(CultureInfo.InvariantCulture) + " / "
            + (LevelCount * 3).ToString(CultureInfo.InvariantCulture));
        int best = Saves?.GetInt("best.run", 0) ?? 0;
        SetText("title-best", (best > 0) ? ("Best " + Points(best)) : string.Empty);
        Enter(Phase.Title);
    }

    private void Pause()
    {
        SetTimeScale(0.0f);
        _ = Screens?.PushDocument(PauseDoc);
        Wire("resume-btn", EventType.MouseClick, _ => Resume());

        // From the pause menu: the level again from its start, with the score it started with
        // and the lives left now (a restart is no way to win lives back).
        Wire("restart-btn", EventType.MouseClick, _ =>
        {
            Click();
            FadeToLevel(m_level);
        });

        Wire("title-btn", EventType.MouseClick, _ =>
        {
            Click();
            FadeToTitle();
        });

        Enter(Phase.Paused);
    }

    private void ShowGameOver()
    {
        SetTimeScale(0.0f);
        int total = m_score + LevelPoints();
        bool best = SaveRun(total);
        _ = Screens?.PushDocument(GameOverDoc);
        SetText("gameover-reached", "Reached level "
            + (m_level + 1).ToString(CultureInfo.InvariantCulture) + ", " + LevelName(m_level));
        SetText("gameover-score", Points(total));
        SetText("gameover-best", best ? "New best run!"
            : ("Best " + Points(Saves?.GetInt("best.run", 0) ?? 0)));
        Wire("gameover-retry-btn", EventType.MouseClick, _ =>
        {
            Click();
            StartRun();
        });

        Wire("gameover-title-btn", EventType.MouseClick, _ =>
        {
            Click();
            FadeToTitle();
        });

        Enter(Phase.GameOver);
    }

    private void ShowVictory()
    {
        _ = Screens?.Pop(); // the clear card
        _ = Audio?.PlayOneShot(VictoryJingle);
        bool best = SaveRun(m_score);
        _ = Screens?.PushDocument(VictoryDoc);
        SetText("victory-summary", string.Create(CultureInfo.InvariantCulture,
            $"Coins {m_allCoins} / {m_allCoinTotal}    Falls {m_allFalls}    Time {Clock(m_allTime)}"));
        SetText("victory-score", Points(m_score));
        SetText("victory-stars", m_runStars.ToString(CultureInfo.InvariantCulture) + " / "
            + (LevelCount * 3).ToString(CultureInfo.InvariantCulture));
        SetText("victory-best", best ? "New best run!"
            : ("Best " + Points(Saves?.GetInt("best.run", 0) ?? 0)));
        Wire("victory-title-btn", EventType.MouseClick, _ =>
        {
            Click();
            FadeToTitle();
        });

        Enter(Phase.Victory);
    }

    private void FadeToLevel(int index)
    {
        m_toTitle = false;
        m_nextLevel = index;
        FadeOut();
    }

    private void FadeToTitle()
    {
        m_toTitle = true;
        FadeOut();
    }

    /// Black over everything, then Arrive swaps what is under it.
    private void FadeOut()
    {
        if ((m_phase == Phase.FadingOut) || (m_phase == Phase.FadingIn))
        {
            return;
        }

        _ = Screens?.PushDocument(FadeDoc);
        m_fade = Find("fade");
        _ = m_fade?.Animate("opacity", "1", FadeSeconds, "linear").From("0");
        Enter(Phase.FadingOut);
    }

    /// Under the black: the new scene and its screens, then the black fades away.
    private void Arrive()
    {
        Screens?.Clear();
        SetTimeScale(0.0f);
        if (m_toTitle)
        {
            _ = Run?.LoadScene(Level1);
            ShowTitle();
            m_afterFade = Phase.Title;
        }
        else
        {
            m_level = m_nextLevel;
            m_coins = 0;
            m_coinTotal = 0; // the new level's coins register again
            m_falls = 0;
            m_stomps = 0;
            m_gem = false;
            m_time = 0.0f;
            _ = Run?.LoadScene(LevelScene(m_level));
            m_track = 0; // the level's music from its start, at full volume after a game over
            Music(2 + m_level);
            _ = Screens?.PushDocument(HudDoc);
            m_shownScore = m_score;
            RefreshHud();
            _ = Screens?.PushDocument(IntroDoc);
            SetText("intro-number", "Level "
                + (m_level + 1).ToString(CultureInfo.InvariantCulture));
            SetText("intro-name", LevelName(m_level));
            Show("intro-card", false); // waiting above for the fade to clear
            m_afterFade = Phase.Intro;
        }

        _ = Screens?.PushDocument(FadeDoc);
        m_fade = Find("fade");
        _ = m_fade?.Animate("opacity", "0", FadeSeconds, "linear").From("1");
        Enter(Phase.FadingIn);
    }

    // ---- the clear tally: one row at a time, each counting up with a tick ----
    private void UpdateTally()
    {
        RunInput? input = Input;
        bool skipped = (input != null) && input.WasPressed("Jump");
        if (!m_tallyDone && skipped)
        {
            // Skip to the end: every row, the total and the stars at once.
            while (m_tallyStep < 9)
            {
                TallyStep(m_tallyStep, true);
                m_tallyStep += 1;
            }

            FinishTally();
            return;
        }

        if (!m_tallyDone)
        {
            // Step n lands at 0.45 s, then every 0.4 s.
            while ((m_tallyStep < 9) && (m_timer >= (0.45f + (0.4f * m_tallyStep))))
            {
                TallyStep(m_tallyStep, false);
                m_tallyStep += 1;
            }

            if (m_tallyStep >= 9)
            {
                FinishTally();
            }

            return;
        }

        bool more = (m_level + 1) < LevelCount;
        int left = (int)((ClearHoldSeconds - m_timer) + 0.999f);
        SetText("clear-next", (more ? "Next level in " : "Results in ")
            + left.ToString(CultureInfo.InvariantCulture) + "    (Space or A to go on)");
        if ((m_timer < ClearHoldSeconds) && !skipped)
        {
            return;
        }

        if (more)
        {
            FadeToLevel(m_level + 1);
        }
        else
        {
            ShowVictory();
        }
    }

    /// Steps 0 to 4 are the rows, 5 the total, 6 to 8 the stars.
    private void TallyStep(int step, bool quiet)
    {
        if (step <= 4)
        {
            TallyRow(step, quiet);
            return;
        }

        if (step == 5)
        {
            SetText("tally-total", Points(m_levelScore));
            if (!quiet)
            {
                Pulse("tally-total", 1.4f, 0.35f);
            }

            return;
        }

        int star = step - 5; // 1 to 3
        if ((StarMask() & (1 << (star - 1))) == 0)
        {
            return;
        }

        string id = "star-" + star.ToString(CultureInfo.InvariantCulture);
        Show(id, true);
        Node? filled = Find(id);
        if (quiet || (filled == null))
        {
            return;
        }

        _ = filled.Animate("transform", "scale(1) rotate(0deg)", 0.4f, "ease-out-back")
            .From("scale(0) rotate(-40deg)");
        _ = Audio?.PlayOneShot(Chime, AudioBus.Effects, 0.7f, 1.0f + (0.15f * star));
        Input?.Rumble(0.0f, 0.3f, 0.06f);
    }

    private void TallyRow(int step, bool quiet)
    {
        string key;
        string value;
        switch (step)
        {
            case 0:
                key = "coins";
                value = string.Create(CultureInfo.InvariantCulture,
                    $"{m_coins} / {m_coinTotal}    +{Points(m_coins * CoinPoints)}");
                break;

            case 1:
                key = "stomps";
                value = string.Create(CultureInfo.InvariantCulture,
                    $"{m_stomps}    +{Points(m_stomps * StompPoints)}");
                break;

            case 2:
                key = "gem";
                value = m_gem ? ("Found    +" + Points(GemPoints)) : "Not found";
                break;

            case 3:
                key = "time";
                value = Clock(m_time) + "    +" + Points(m_timeBonus);
                break;

            default:
                key = "flawless";
                value = (m_flawless > 0) ? ("+" + Points(m_flawless)) : "-";
                break;
        }

        SetText("tally-" + key, value);
        string rowId = "tally-" + key + "-row";
        if (quiet)
        {
            Show(rowId, true);
            return;
        }

        Node? row = Find(rowId);
        if (row == null)
        {
            return;
        }

        _ = row.Animate("opacity", "1", 0.2f, "linear").From("0");
        _ = row.Animate("transform", "translateX(0px)", 0.25f, "ease-out")
            .From("translateX(-24px)");
        _ = Audio?.PlayOneShot(Chime, AudioBus.Effects, 0.35f, 0.9f + (0.08f * step));
    }

    private void FinishTally()
    {
        m_tallyDone = true;
        if (m_newBest)
        {
            SetText("clear-best", "New best!");
            _ = Find("clear-best")?.Animate("transform", "scale(1)", 0.4f, "ease-out-back")
                .From("scale(0)");
        }
        else
        {
            SetText("clear-best", "Best " + Points(Saves?.GetInt(
                "best.score." + m_level.ToString(CultureInfo.InvariantCulture), 0) ?? 0));
        }

        Enter(Phase.Cleared); // the hold before the next level starts now
    }

    // ---- the save: per level its best score, stars and time; the best run ----
    /// Bit 0 all coins, bit 1 no falls, bit 2 under par: the stars this clear earned.
    private int StarMask()
    {
        int mask = 0;
        if (m_coins >= m_coinTotal)
        {
            mask |= 1;
        }

        if (m_falls == 0)
        {
            mask |= 2;
        }

        if (m_time <= LevelPar(m_level))
        {
            mask |= 4;
        }

        return mask;
    }

    /// Keeps the level's best score, every star ever earned there and its best time; true when
    /// the score is a new best.
    private bool SaveLevel(int level, int score, int stars, float seconds)
    {
        SaveValues? saves = Saves;
        if (saves == null)
        {
            return false;
        }

        string suffix = "." + level.ToString(CultureInfo.InvariantCulture);
        bool best = score > saves.GetInt("best.score" + suffix, 0);
        if (best)
        {
            _ = saves.SetInt("best.score" + suffix, score);
        }

        _ = saves.SetInt("best.stars" + suffix, saves.GetInt("best.stars" + suffix, 0) | stars);
        float bestTime = saves.GetFloat("best.time" + suffix, 0.0f);
        if ((bestTime <= 0.0f) || (seconds < bestTime))
        {
            _ = saves.SetFloat("best.time" + suffix, seconds);
        }

        // A clear is a moment worth keeping, whatever happens next.
        Keep();
        return best;
    }

    private bool SaveRun(int score)
    {
        SaveValues? saves = Saves;
        if (saves == null)
        {
            return false;
        }

        bool best = score > saves.GetInt("best.run", 0);
        if (best)
        {
            _ = saves.SetInt("best.run", score);
            Keep();
        }

        return best;
    }

    /// Writes the global save out now. The Beef's Saves.Global().Flush() took no argument; this
    /// engine's SaveFile stamps what it writes, so the run's clock says when.
    private void Keep()
    {
        RunSaves? saves = FindService<RunSaves>();
        if (saves != null)
        {
            _ = saves.Global.Flush(saves.Now);
        }
    }

    /// Every star earned on every level, over all runs.
    private int SavedStars()
    {
        SaveValues? saves = Saves;
        if (saves == null)
        {
            return 0;
        }

        int total = 0;
        for (int level = 0; level < LevelCount; level++)
        {
            int mask = saves.GetInt(
                "best.stars." + level.ToString(CultureInfo.InvariantCulture), 0);
            for (int bit = 0; bit < 3; bit++)
            {
                if ((mask & (1 << bit)) != 0)
                {
                    total += 1;
                }
            }
        }

        return total;
    }

    // ---- the HUD ----
    private void Music(int track)
    {
        if (track == m_track)
        {
            return;
        }

        m_track = track;
        _ = Audio?.PlayMusic((track == 1) ? MenuMusic : LevelMusic(track - 2), 1.0f, MusicVolume);
    }

    private void Click() => _ = Audio?.PlayOneShot(ButtonSound);

    private void GainLife()
    {
        if (m_lives < MaxLives)
        {
            m_lives += 1;
        }

        Rise("hud-life-popup", 26.0f, 0.9f);
        Pulse("hud-heart", 1.5f, 0.4f);
        RefreshHud();
    }

    /// The points scored in the level so far, before its clear bonuses.
    private int LevelPoints() =>
        (m_coins * CoinPoints) + (m_stomps * StompPoints) + (m_gem ? GemPoints : 0);

    /// A gain floating up from the score.
    private void Popup(string text)
    {
        SetText("hud-popup", text);
        Rise("hud-popup", 22.0f, 0.7f);
    }

    /// A label rising `height` pixels from its place as it fades away.
    private void Rise(string id, float height, float seconds)
    {
        Node? node = Find(id);
        if (node == null)
        {
            return;
        }

        _ = node.Animate("transform", string.Create(CultureInfo.InvariantCulture,
                $"translateY({-height}px)"), seconds, "ease-out")
            .From("translateY(0px)");
        _ = node.Animate("opacity", "0", seconds, "ease-in").From("1");
    }

    /// The HUD's score rolls up toward `goal`, quickly for a big gain.
    private void RollScore(float real, int goal)
    {
        float target = goal;
        if (m_shownScore >= target)
        {
            return;
        }

        float step = ((target - m_shownScore) * 8.0f * real) + (40.0f * real);
        m_shownScore = ((m_shownScore + step) > target) ? target : (m_shownScore + step);
        SetText("hud-score", Points((int)m_shownScore));
        if (m_shownScore >= target)
        {
            Pulse("hud-score", 1.2f, 0.2f);
        }
    }

    private void RefreshHud()
    {
        SetText("hud-lives", "x " + m_lives.ToString(CultureInfo.InvariantCulture));
        SetText("hud-coins", string.Create(CultureInfo.InvariantCulture,
            $"{m_coins} / {m_coinTotal}"));
        SetText("hud-time", Clock(m_time));
        SetText("hud-level", (m_level + 1).ToString(CultureInfo.InvariantCulture) + "  "
            + LevelName(m_level));
        SetText("hud-score", Points((int)m_shownScore));
        Show("hud-gem", m_gem);
    }

    private static string Clock(float seconds)
    {
        int whole = (int)seconds;
        int s = whole % 60;
        return string.Create(CultureInfo.InvariantCulture, $"{whole / 60}:{s:00}");
    }

    /// A score with its thousands set apart: 12,400.
    private static string Points(int value) =>
        value.ToString("#,0", CultureInfo.InvariantCulture);
}
