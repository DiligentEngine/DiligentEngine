using System;
using Diligent.Behavior;
using Diligent.Engine.GUI;
using Diligent.Engine.Run;
using Diligent.GUI;
using Action = System.Action;

/// BattleSimGame: the run, the project's run behaviour. The original opened straight into its
/// battle and stopped when it ended; this adds the screens around it.
///
/// - Title: the Title scene (the stage, the fighters idling) under the title screen: Fight! loads
///   the Battle scene, Quit leaves.
/// - Battle: the Battle scene, whose BattleManager runs the battle and its HUD; "BattleOver"
///   (1 won, 0 lost) ends it.
/// - Result: the Win or Lose screen over the battle's last frame: Play again loads the Battle
///   scene afresh, Quit leaves.
public sealed class BattleSimGame : RunBehavior
{
    /// The screens, on the engine GUI's screen stack: their documents by asset id.
    private const string TitleDoc = "{252267bd-d2b2-4194-a031-684cbeaa6f3b}";

    private const string WinDoc = "{07bdd08f-f81b-4480-8837-cd865b5932d6}";

    private const string LoseDoc = "{fb37c835-0b36-4b08-98b6-45edc8a96fa0}";

    private static readonly Guid BattleScene = new Guid("6905da78-9e1f-4443-bb64-c3b2b2cdacc5");

    private enum Phase
    {
        Title,
        Battle,
        Result,
    }

    private Phase m_phase = Phase.Title;

    /// 0 the title, 1 the battle, 2 a result, for a playtest.
    [BehaviorProperty]
    private int m_phaseNumber;

    /// The last battle's outcome: 1 won, 0 lost, -1 none yet.
    [BehaviorProperty]
    private int m_result = -1;

    /// Battles won and lost this run.
    [BehaviorProperty]
    private int m_wins;

    [BehaviorProperty]
    private int m_losses;

    /// The battle ended this frame: the result screen comes at the run's next update, out of the
    /// scene's own tick.
    private int m_ended = -1;

    public BattleSimGame() =>
        Messages.Subscribe("BattleOver", value => m_ended = (int)value.AsInt());

    private RunGui? Gui => FindService<RunGui>();

    private ApplicationRun? Run => FindService<ApplicationRun>();

    private ScreenStack? Screens => Gui?.Screens;

    public override void OnStart() => ShowTitle();

    public override void OnUpdate(float deltaTime)
    {
        if ((m_phase == Phase.Battle) && (m_ended >= 0))
        {
            ShowResult(m_ended == 1);
        }

        m_ended = -1;
    }

    public override void OnStop() => Screens?.Clear();

    private void ShowTitle()
    {
        SetPhase(Phase.Title);
        Screens?.Clear();
        Screen? screen = Screens?.PushDocument(TitleDoc);
        Wire(screen, "fight-btn", StartBattle);
        Wire(screen, "quit-btn", Quit);
    }

    private void StartBattle()
    {
        SetPhase(Phase.Battle);
        m_ended = -1;
        Screens?.Clear();
        _ = Run?.LoadScene(BattleScene); // its BattleManager pushes the HUD as it starts
    }

    private void ShowResult(bool won)
    {
        SetPhase(Phase.Result);
        m_result = won ? 1 : 0;
        if (won)
        {
            m_wins++;
        }
        else
        {
            m_losses++;
        }

        Screens?.Clear();
        Screen? screen = Screens?.PushDocument(won ? WinDoc : LoseDoc);
        Wire(screen, "again-btn", StartBattle);
        Wire(screen, "quit-btn", Quit);
    }

    private void Quit() => Run?.RequestExit(0);

    private static void Wire(Screen? screen, string id, Action handler) =>
        _ = screen?.FindElement(id)?.AddEventListener(EventType.MouseClick, _ => handler());

    private void SetPhase(Phase phase)
    {
        m_phase = phase;
        m_phaseNumber = (int)phase;
    }
}
