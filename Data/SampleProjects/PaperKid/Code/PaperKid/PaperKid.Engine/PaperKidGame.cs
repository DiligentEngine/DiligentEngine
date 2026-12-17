using System;
using System.Globalization;
using Diligent.Audio;
using Diligent.Behavior;
using Diligent.Engine.Audio;
using Diligent.Engine.GUI;
using Diligent.Engine.Input;
using Diligent.Engine.Run;
using Diligent.GUI;

/// PaperKidGame: the run's orchestrator, the project's run behaviour. The screens, the levels, the
/// score and the lives.
///
/// The Level behaviour owns a block's rules and tells this one how it ended ("QuotaMet" with the
/// whole seconds left, or "LevelFailed" with 0 for time, 1 for papers); every delivery
/// ("Delivered", from a Subscriber) scores here. In a run the scene bus IS the run bus, so all of
/// them reach this class.
///
/// A run is the blocks in order. A cleared block banks its score (deliveries plus a time bonus); a
/// failed one spends a life and replays from the banked score; no lives left, or the last block
/// cleared, is the Game over screen. Pause (the Pause action) freezes the block under a menu;
/// Settings, from the title or the pause menu, sets the audio buses' volumes and goes back to
/// whichever opened it.
///
/// A cleared block is celebrated before its screen: the clock stops, a banner drops in, the world
/// eases into slow motion under a fanfare while the music fades, and only then does the Block
/// cleared screen come up and the block freeze. A failed block cuts straight to its screen.
public sealed class PaperKidGame : RunBehavior
{
    /// The screens, on the engine GUI's screen stack: their documents by asset id.
    private const string TitleDoc = "{61b52549-3a58-430e-bbe0-a55effd7d075}";

    private const string HudDoc = "{27d1dff8-4efb-4d9a-8542-9454adf0abad}";

    private const string ClearedDoc = "{c802c6e2-9f2e-4c82-8a9c-6db07f00eec6}";

    private const string FailedDoc = "{eb48e023-c44d-4953-ab90-6297cf975c1f}";

    private const string GameOverDoc = "{cefde425-6a07-4f89-b428-c01e8a3346dc}";

    private const string PauseDoc = "{da0f1911-6d48-409b-884f-5b582513176e}";

    private const string SettingsDoc = "{22727c3f-3b4f-4e0f-9b8d-40f1866f1972}";

    private static readonly Guid TitleMusic = new Guid("2d9984b6-9e18-4d10-993f-c1af3988af09");

    private static readonly Guid EndingMusic = new Guid("98905902-5457-4227-86bb-0ce271629d59");

    private static readonly Guid ClearedFanfare = new Guid("d7b6d5bc-255c-47aa-bf41-cf3974a6c275");

    private static readonly Guid FailedJingle = new Guid("8ceeb15b-cd06-44c6-b35a-1e8ca606ce61");

    private static readonly Guid Congratulations = new Guid("535f7ec4-ade9-41b6-958a-7f8b0040fc40");

    private static readonly Guid GameOverVoice = new Guid("71cbf58e-3798-4e10-bd8c-084b1aee0796");

    private static readonly Guid ClickSound = new Guid("03ad6cce-e4a5-412a-beb0-d9e6345b699a");

    private static readonly Guid SliderSound = new Guid("624ef90d-1cf6-44cf-ac81-afe6b5409538");

    /// The title's backdrop: the street goes about its day behind the menu.
    private static readonly Guid StartScene = new Guid("c0f9b466-52bf-4379-9c09-c1616b0b0f76");

    private static readonly Guid[] Levels =
    [
        new Guid("44f88266-c2b5-4a67-92ca-29690859933a"),
        new Guid("fa90c650-60ae-493f-93a5-a0e8fc985ff6"),
        new Guid("c09b168f-bf92-4f1d-9e81-8144a719db0c"),
        new Guid("30646c00-4454-44cd-8d25-7a76c8a81ffb"),
        new Guid("3d598ede-ca23-4410-a768-41957c8ed9f4"),
    ];

    private static readonly Guid[] BlockMusic =
    [
        new Guid("197f95e2-d098-4409-8285-15c2d068d963"),
        new Guid("2bac72e1-d2fc-424d-afea-e396373af649"),
        new Guid("7f0f9375-c136-4b39-97d8-f0006694584b"),
    ];

    private const float MusicVolume = 0.5f;

    private const float PopSeconds = 0.9f;

    /// Under the HUD's score.
    private const float PopX = 262.0f;

    private const float PopY = 96.0f;

    /// The celebration of a cleared block: the world slows to CelebrateSlowest of real time over
    /// CelebrateEase seconds (easing out), and the Block cleared screen comes up at
    /// CelebrateSeconds.
    private const float CelebrateEase = 1.1f;

    private const float CelebrateSlowest = 0.12f;

    private const float CelebrateSeconds = 1.9f;

    /// Seconds for the banner to drop into place.
    private const float BannerDrop = 0.35f;

    private const int StartLives = 3;

    private const int TimeBonusPerSecond = 5;

    private enum Phase
    {
        Title,
        Playing,
        Paused,
        Settings,
        Celebrating,
        Ended,
    }

    private Phase m_phase = Phase.Title;

    private int m_level;

    private int m_lives = StartLives;

    private int m_score;

    /// The score when the current block started.
    private int m_banked;

    // A property so a playtest can watch the run: drive.py reads it through `runBehavior`, and a
    // property is the only thing it can see there.
    [BehaviorProperty]
    private int m_delivered;

    /// Where Settings goes back to.
    private Phase m_settingsFrom = Phase.Title;

    /// Seconds until the ending's music, after the final screen's voice.
    private float m_endingIn = -1.0f;

    /// Seconds into a cleared block's celebration.
    private float m_celebrated;

    /// The clock when the block was cleared (its time bonus).
    private int m_secondsLeft;

    public PaperKidGame()
    {
        Messages.Subscribe("Delivered", value => Delivered((int)value.AsInt()));
        Messages.Subscribe("QuotaMet", value => QuotaMet((int)value.AsInt()));
        Messages.Subscribe("LevelFailed", value => LevelFailed((int)value.AsInt()));
    }

    private RunGui? Gui => FindService<RunGui>();

    private RunAudio? Audio => FindService<RunAudio>();

    private RunInput? Input => FindService<RunInput>();

    private ApplicationRun? Run => FindService<ApplicationRun>();

    private ScreenStack? Screens => Gui?.Screens;

    /// The TOP SCREEN FIRST: one just cleared or popped away is still in the tree while its exit
    /// plays, with the same ids, and would be found first.
    private Node? Find(string id)
    {
        Screen? top = Screens?.Top;
        return top?.FindElement(id) ?? Gui?.Find(id);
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

    private void SetTimeScale(float scale)
    {
        ApplicationRun? run = Run;
        if (run != null)
        {
            run.InstanceTimeScale = scale;
        }
    }

    public override void OnStart()
    {
        SetTimeScale(1.0f);
        ShowTitle();
    }

    /// The run tier ticks at time scale 0 too, so the Pause action is read here in every phase.
    public override void OnUpdate(float deltaTime)
    {
        if (m_phase == Phase.Celebrating)
        {
            TickCelebration(deltaTime);
        }

        if (m_endingIn >= 0.0f)
        {
            m_endingIn -= deltaTime;
            if (m_endingIn < 0.0f)
            {
                _ = Audio?.PlayMusic(EndingMusic, 1.0f, MusicVolume);
            }
        }

        RunInput? input = Input;
        if ((input == null) || !input.WasPressed("Pause"))
        {
            return;
        }

        if (m_phase == Phase.Playing)
        {
            Pause();
        }
        else if (m_phase == Phase.Paused)
        {
            Resume();
        }
        else if (m_phase == Phase.Settings)
        {
            SettingsBack();
        }
    }

    // ---- what the level reports ----

    private void Delivered(int points)
    {
        if (m_phase != Phase.Playing)
        {
            return;
        }

        m_delivered += 1;
        m_score += points;
        SetText("hud-score", m_score.ToString(CultureInfo.InvariantCulture));

        // The points: up 36 px from under the score over the pop's time, fading out late.
        if (Find("hud-pop") is not Node pop)
        {
            return;
        }

        if (pop is Label label)
        {
            label.Text = "+" + points.ToString(CultureInfo.InvariantCulture);
        }

        _ = pop.Animate("transform", Translate(PopX, PopY - 36.0f), PopSeconds, "linear")
            .From(Translate(PopX, PopY));
        _ = pop.Animate("opacity", "0", PopSeconds, "ease-in").From("1");
    }

    private void QuotaMet(int secondsLeft)
    {
        if (m_phase != Phase.Playing)
        {
            return;
        }

        m_phase = Phase.Celebrating;
        m_celebrated = 0.0f;
        m_secondsLeft = secondsLeft;
        Input?.Rumble(0.3f, 0.6f, 0.45f); // the cheer of a cleared block
        Audio?.StopMusic(1.2f);
        _ = Audio?.PlayOneShot(ClearedFanfare, AudioBus.Music);

        // The banner drops in over BannerDrop, easing out.
        Node? banner = Find("hud-banner");
        _ = banner?.Animate("opacity", "1", BannerDrop, "ease-out").From("0");
        _ = banner?.Animate("transform", "translateY(0px)", BannerDrop, "ease-out")
            .From("translateY(-60px)");
    }

    /// The block winds down under the banner, then its screen comes up and it freezes.
    private void TickCelebration(float deltaTime)
    {
        m_celebrated += deltaTime;
        float eased = m_celebrated / CelebrateEase;
        if (eased > 1.0f)
        {
            eased = 1.0f;
        }

        eased = 1.0f - ((1.0f - eased) * (1.0f - eased));
        SetTimeScale(1.0f + ((CelebrateSlowest - 1.0f) * eased));

        if (m_celebrated >= CelebrateSeconds)
        {
            _ = Find("hud-banner")?.Animate("opacity", "0", 0.0f, "linear");
            ShowCleared();
        }
    }

    private void ShowCleared()
    {
        m_phase = Phase.Ended;
        SetTimeScale(0.0f);
        int earned = m_score - m_banked;
        int bonus = m_secondsLeft * TimeBonusPerSecond;
        m_score += bonus;
        m_banked = m_score;
        SetText("hud-score", m_score.ToString(CultureInfo.InvariantCulture));
        _ = Screens?.PushDocument(ClearedDoc);
        SetText("cleared-summary",
            m_delivered.ToString(CultureInfo.InvariantCulture) + " delivered, "
            + earned.ToString(CultureInfo.InvariantCulture) + " points + "
            + bonus.ToString(CultureInfo.InvariantCulture) + " time bonus");

        if ((m_level + 1) >= Levels.Length)
        {
            if (Find("continue-btn") is Button finish)
            {
                finish.Text = "Finish";
            }
        }

        Wire("continue-btn", EventType.MouseClick, _ => ContinueRun());
    }

    private void LevelFailed(int reason)
    {
        if (m_phase != Phase.Playing)
        {
            return;
        }

        m_phase = Phase.Ended;
        SetTimeScale(0.0f);
        Input?.Rumble(0.6f, 0.2f, 0.4f); // the slump of a failed block
        Audio?.StopMusic(0.3f);
        _ = Audio?.PlayOneShot(FailedJingle, AudioBus.Music);
        m_lives -= 1;
        SetText("hud-lives", m_lives.ToString(CultureInfo.InvariantCulture));
        if (m_lives <= 0)
        {
            ShowGameOver(false);
            return;
        }

        _ = Screens?.PushDocument(FailedDoc);
        SetText("failed-reason", (reason == 0) ? "Out of time" : "Out of papers");
        SetText("failed-lives", (m_lives == 1)
            ? "1 life left"
            : m_lives.ToString(CultureInfo.InvariantCulture) + " lives left");
        Wire("retry-btn", EventType.MouseClick, _ => Retry());
        Wire("menu-btn", EventType.MouseClick, _ => ToTitle());
    }

    // ---- buttons ----

    private void NewGame()
    {
        Click();
        m_level = 0;
        m_lives = StartLives;
        m_score = 0;
        m_banked = 0;
        StartLevel();
    }

    private void Retry()
    {
        Click();
        StartLevel();
    }

    private void ContinueRun()
    {
        Click();
        m_level += 1;
        if (m_level >= Levels.Length)
        {
            m_level = Levels.Length - 1;
            _ = Screens?.Pop(); // the Block cleared screen gives way to the summary
            ShowGameOver(true);
            return;
        }

        StartLevel();
    }

    private void Resume()
    {
        Click();
        _ = Screens?.Pop(); // the pause menu
        SetTimeScale(1.0f);
        m_phase = Phase.Playing;
    }

    private void Settings()
    {
        Click();
        m_settingsFrom = m_phase;
        _ = Screens?.PushDocument(SettingsDoc);
        BindVolume("master", AudioBus.Master);
        BindVolume("music", AudioBus.Music);
        BindVolume("effects", AudioBus.Effects);
        BindQuality();
        Wire("settings-back-btn", EventType.MouseClick, _ => SettingsBack());
        m_phase = Phase.Settings;
    }

    private void SettingsBack()
    {
        Click();
        _ = Screens?.Pop(); // the settings screen; the title or the pause menu is under it
        m_phase = m_settingsFrom;
    }

    private void ToTitle()
    {
        Click();
        _ = Run?.LoadScene(StartScene);
        SetTimeScale(1.0f); // the title's street moves (an ended block stopped the clock)
        ShowTitle();
    }

    private void Quit()
    {
        Click();
        Run?.RequestExit(0);
    }

    // ---- screens ----

    /// The current block from its start: the score goes back to what was banked before it.
    private void StartLevel()
    {
        m_score = m_banked;
        m_delivered = 0;
        Screens?.Clear();
        _ = Screens?.PushDocument(HudDoc);
        SetText("hud-score", m_score.ToString(CultureInfo.InvariantCulture));
        SetText("hud-lives", m_lives.ToString(CultureInfo.InvariantCulture));
        m_endingIn = -1.0f;
        _ = Audio?.PlayMusic(BlockMusic[m_level % BlockMusic.Length], 0.8f, MusicVolume);
        SetTimeScale(1.0f);
        _ = Run?.LoadScene(Levels[m_level]);
        m_phase = Phase.Playing;
    }

    private void Pause()
    {
        SetTimeScale(0.0f);
        _ = Screens?.PushDocument(PauseDoc);
        Wire("resume-btn", EventType.MouseClick, _ => Resume());
        Wire("restart-btn", EventType.MouseClick, _ => Retry());
        Wire("settings-btn", EventType.MouseClick, _ => Settings());
        Wire("menu-btn", EventType.MouseClick, _ => ToTitle());
        m_phase = Phase.Paused;
    }

    private void Click() => _ = Audio?.PlayOneShot(ClickSound, AudioBus.Effects, 0.7f);

    /// A volume row: its slider at the bus's level, its readout, and the handler.
    private void BindVolume(string row, AudioBus bus)
    {
        if (Find(row + "-slider") is not Slider slider)
        {
            return;
        }

        slider.Value = Audio?.BusVolume(bus) ?? 1.0f;
        ShowVolume(row, (float)slider.Value);
        Wire(row + "-slider", EventType.Input, _ => VolumeChanged(row, bus));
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
        _ = Audio?.PlayOneShot(SliderSound, AudioBus.Effects, 0.6f); // hear the level being set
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

    private void ShowGameOver(bool won)
    {
        m_phase = Phase.Ended;
        Audio?.StopMusic(0.3f);
        if (won)
        {
            _ = Audio?.PlayOneShot(ClearedFanfare, AudioBus.Music);
            _ = Audio?.PlayOneShot(Congratulations, AudioBus.Effects);
        }
        else
        {
            _ = Audio?.PlayOneShot(GameOverVoice, AudioBus.Effects);
        }

        // The ending's music once the fanfare or the voice is done.
        m_endingIn = won ? 4.2f : 2.0f;
        _ = Screens?.PushDocument(GameOverDoc);
        SetText("over-title", won ? "Route complete!" : "Game over");
        SetText("over-score", "Score " + m_score.ToString(CultureInfo.InvariantCulture));
        SetText("over-reached", won
            ? "Every block delivered"
            : "Reached block " + (m_level + 1).ToString(CultureInfo.InvariantCulture) + " of "
                + Levels.Length.ToString(CultureInfo.InvariantCulture));
        Wire("again-btn", EventType.MouseClick, _ => NewGame());
        Wire("menu-btn", EventType.MouseClick, _ => ToTitle());
    }

    private void ShowTitle()
    {
        m_phase = Phase.Title;
        m_endingIn = -1.0f;
        _ = Audio?.PlayMusic(TitleMusic, 0.8f, MusicVolume);
        Screens?.Clear();
        _ = Screens?.PushDocument(TitleDoc);
        Wire("play-btn", EventType.MouseClick, _ => NewGame());
        Wire("settings-btn", EventType.MouseClick, _ => Settings());
        Wire("quit-btn", EventType.MouseClick, _ => Quit());
    }

    public override void OnStop() => Screens?.Clear();

    private static string Translate(float x, float y) =>
        "translate(" + x.ToString("0.###", CultureInfo.InvariantCulture) + "px, "
            + y.ToString("0.###", CultureInfo.InvariantCulture) + "px)";
}
