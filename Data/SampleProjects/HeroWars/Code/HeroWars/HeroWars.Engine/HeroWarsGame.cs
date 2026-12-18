using System;
using System.Globalization;
using Diligent.Audio;
using Diligent.Behavior;
using Diligent.Engine.Audio;
using Diligent.Engine.GUI;
using Diligent.Engine.Input;
using Diligent.Engine.Run;
using Diligent.GUI;

/// HeroWarsGame: the run, the project's run behaviour. It holds what the original's three scenes'
/// scripts held between them: the start screen (StartScript), the score, the HUD, the music and
/// the game over (LevelManagerScript), and the game over's Retry and Exit (GameOverScript).
///
/// - Start: the Start scene under the start screen, its prompt blinking (the sheet's animation);
///   the Start action (a click, Enter, Space, the pad's A or Start) loads the Main scene.
/// - Playing: the Main scene (LevelManager spawns, PlayerShip flies) under the HUD; the music
///   loops at 0.25. "EnemyKilled" scores a point, "PlayerHealth" shows the hit points, and
///   "PlayerDied" ends the game.
/// - GameOver: the GameOver scene under its screen: the score, the high score (saved when beaten),
///   Retry (or the Retry action: Enter, A, Start) and Exit (or Escape, B).
///
/// The high score lives in the run's global save (RunSaves) as "highScore"; the original wrote it
/// to score.txt beside the game.
public sealed class HeroWarsGame : RunBehavior
{
    /// The screens, on the engine GUI's screen stack: their documents by asset id.
    private const string StartDoc = "{e43f540b-0a1c-4d49-a50d-04ee575a4ba5}";

    private const string HudDoc = "{363e1de0-da8f-4e9c-9330-d0b57092a48c}";

    private const string GameOverDoc = "{2b92dcda-6b3a-4ca7-8d18-bbfdbfbdd308}";

    private static readonly Guid MainScene = new Guid("4b856bea-f90b-4e22-915b-35f9e383cbcc");

    private static readonly Guid GameOverScene = new Guid("9bc4fcf5-caea-492c-99b3-86390530b9fd");

    /// Audio/FishLampByUlrick-EvensSalies (from the original project, licence unknown).
    private static readonly Guid Music = new Guid("ac189ddf-ca61-44a4-a0ed-d73ad250abdb");

    private const float MusicVolume = 0.25f;

    private const string HighScoreKey = "highScore";

    private enum Phase
    {
        Start,
        Playing,
        GameOver,
    }

    private Phase m_phase = Phase.Start;

    // Properties, so a playtest can watch the run (pie_run's runBehavior probes).
    [BehaviorProperty]
    private int m_score;

    [BehaviorProperty]
    private int m_health;

    [BehaviorProperty]
    private int m_highScore;

    /// 0 the start screen, 1 playing, 2 the game over.
    [BehaviorProperty]
    private int m_phaseNumber;

    /// The player died this frame: the game over comes at the run's next update, out of the
    /// scene's own tick.
    private bool m_died;

    public HeroWarsGame()
    {
        Messages.Subscribe("EnemyKilled", EnemyKilled);
        Messages.Subscribe("PlayerHealth", value => ShowHealth((int)value.AsInt()));
        Messages.Subscribe("PlayerDied", () => m_died = true);
    }

    private RunGui? Gui => FindService<RunGui>();

    private RunAudio? Audio => FindService<RunAudio>();

    private RunInput? Input => FindService<RunInput>();

    private ApplicationRun? Run => FindService<ApplicationRun>();

    private ScreenStack? Screens => Gui?.Screens;

    /// The run's global save, through its store: a value set straight on Global.Values does not
    /// mark the file changed, and a flush then writes nothing.
    private SaveStore? Saves => FindService<RunSaves>()?.GlobalStore();

    /// The TOP SCREEN FIRST: one just cleared is still in the tree while its exit plays, with the
    /// same ids, and would be found first.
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

    public override void OnStart()
    {
        m_highScore = Saves?.GetInt(HighScoreKey, 0) ?? 0;
        ShowStart();
    }

    public override void OnUpdate(float deltaTime)
    {
        RunInput? input = Input;
        switch (m_phase)
        {
            case Phase.Start:
                if ((input != null) && input.WasPressed("Start"))
                {
                    StartGame();
                }

                break;

            case Phase.Playing:
                if (m_died)
                {
                    GameOver();
                }

                break;

            case Phase.GameOver:
                if (input == null)
                {
                    break;
                }

                if (input.WasPressed("Retry"))
                {
                    StartGame();
                }
                else if (input.WasPressed("Exit"))
                {
                    Exit();
                }

                break;
        }
    }

    public override void OnStop() => Screens?.Clear();

    // ---- what the scene reports ----

    private void EnemyKilled()
    {
        if (m_phase != Phase.Playing)
        {
            return;
        }

        m_score += 1;
        SetText("hud-score", "Score: " + Number(m_score));
        if (m_score > m_highScore)
        {
            SetText("hud-high", "High Score: " + Number(m_score));
        }
    }

    private void ShowHealth(int health)
    {
        m_health = health;
        SetText("hud-health", "Health: " + Number(health));
    }

    // ---- the phases ----

    private void ShowStart()
    {
        SetPhase(Phase.Start);
        Screens?.Clear();
        _ = Screens?.PushDocument(StartDoc);
    }

    private void StartGame()
    {
        SetPhase(Phase.Playing);
        m_died = false;
        m_score = 0;
        m_highScore = Saves?.GetInt(HighScoreKey, 0) ?? 0;
        Screens?.Clear();
        _ = Screens?.PushDocument(HudDoc);
        SetText("hud-high", "High Score: " + Number(m_highScore));
        SetText("hud-score", "Score: " + Number(m_score));
        _ = Audio?.PlayMusic(Music, 0.0f, MusicVolume);
        _ = Run?.LoadScene(MainScene); // its player tells the HUD its health as it starts
    }

    private void GameOver()
    {
        SetPhase(Phase.GameOver);
        m_died = false;
        bool beaten = m_score > m_highScore;
        if (beaten)
        {
            m_highScore = m_score;
            SaveStore? saves = Saves;
            saves?.SetInt(HighScoreKey, m_highScore);
            _ = saves?.Flush();
        }

        Audio?.StopMusic(0.5f);
        _ = Run?.LoadScene(GameOverScene);
        Screens?.Clear();
        _ = Screens?.PushDocument(GameOverDoc);
        SetText("over-score", "Score: " + Number(m_score));
        SetText("over-high", (beaten ? "New High Score: " : "High Score: ") + Number(m_highScore));
        Wire("retry-btn", _ => StartGame());
        Wire("exit-btn", _ => Exit());
    }

    private void Exit() => Run?.RequestExit(0);

    private void SetPhase(Phase phase)
    {
        m_phase = phase;
        m_phaseNumber = (int)phase;
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
