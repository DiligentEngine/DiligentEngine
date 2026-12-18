using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Diligent.Behavior;
using Diligent.Core;
using Diligent.Engine.Behavior;
using Diligent.Engine.GUI;
using Diligent.GUI;
using Diligent.Scenes;
using Action = System.Action;
using Random = System.Random;

/// BattleManager: the battle scene's behaviour (its Level), the original's BattleManager, its
/// player and AI controllers and its BattleScript, over the scene's six Fighters.
///
/// - Turns: at every turn's end each living fighter's turn bar grows by twice its speed, and the
///   fighter with the fullest bar acts (on a tie, the player's team first, then by row), its bar
///   back to nought when its turn ends.
/// - The player's fighter: the marker over it, its four skills on the HUD (the first chosen, as
///   the original chose it), the living enemies ringed; a click on a skill chooses it, a click on
///   a ringed enemy uses it. A skill for all enemies rings them all and hits them all.
/// - The enemy's: after a second (of scene time) its first skill on a random living fighter of
///   the player's.
/// - A hit deals the attacker's attack times the skill's modifier, less the target's defense,
///   within BattleGlobals' least and most; the attacker lunges and the hit lands at the far end.
/// - A team all dead ends the battle: "BattleOver" (1 won, 0 lost) once the last death has
///   played, which the run (BattleSimGame) answers with its result screen.
///
/// It pushes the HUD (Hud) as the battle starts and fills it.
public sealed class BattleManager : SceneBehavior
{
    /// UI/Hud: the turn line, the hint, and the skill buttons.
    private const string HudDoc = "{d443bfbd-b42f-4ccd-bc17-bc9aebb46cf9}";

    /// The AI's pause before it acts (the original's WaitTime).
    [BehaviorProperty]
    private float m_aiWait = 1.0f;

    /// The pause before the first turn, and after the last death before the result.
    [BehaviorProperty]
    private float m_intro = 1.0f;

    [BehaviorProperty]
    private float m_outro = 0.8f;

    /// The phase, for a playtest to watch: 0 starting, 1 the player choosing, 2 the AI waiting,
    /// 3 a skill playing, 4 over.
    [BehaviorProperty]
    private int m_phaseNumber;

    /// Turns taken so far.
    [BehaviorProperty]
    private int m_turns;

    /// Who acts now (its side, card and row place, "Ally Julius1"), for a playtest.
    [BehaviorProperty]
    private string m_actorName = "";

    /// The hit points of the player's team and the enemy's, for a playtest.
    [BehaviorProperty]
    private int m_playerHp;

    [BehaviorProperty]
    private int m_enemyHp;

    private enum Phase
    {
        Starting,
        Choosing,
        AiWait,
        Acting,
        Over,
    }

    private const int ExpectedFighters = 6;

    private readonly List<Fighter> m_fighters = [];
    private readonly Random m_random = new Random();
    private Phase m_phase = Phase.Starting;
    private float m_wait;
    private Fighter? m_actor;
    private int m_skill = -1;
    private Screen? m_hud;
    private bool m_won;

    private RunGui? Gui => FindService<RunGui>();

    public override void OnStart() => Fighter.Picked += OnPicked;

    public override void OnStop()
    {
        Fighter.Picked -= OnPicked;
        if ((m_hud != null) && ReferenceEquals(Gui?.Screens?.Top, m_hud))
        {
            _ = Gui?.Screens?.Pop();
        }
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        switch (m_phase)
        {
            case Phase.Starting:
                if (m_fighters.Count == 0)
                {
                    Gather(scene);
                    if (m_fighters.Count < ExpectedFighters)
                    {
                        m_fighters.Clear();
                        return;
                    }

                    ShowHud();
                    m_wait = m_intro;
                }

                m_wait -= deltaTime;
                if (m_wait <= 0.0f)
                {
                    NextTurn();
                }

                break;

            case Phase.AiWait:
                // Scene time, summed: the original compared the clock's seconds, which wrap every
                // minute (its wait could never pass 59 and stalled at the turn of a minute).
                m_wait -= deltaTime;
                if ((m_wait <= 0.0f) && (m_actor != null))
                {
                    List<Fighter> targets = Living(m_actor.Team == 0 ? 1 : 0).ToList();
                    if (targets.Count > 0)
                    {
                        Fighter target = targets[m_random.Next(targets.Count)];
                        Use(m_actor, 0, target);
                    }
                }

                break;

            case Phase.Acting:
                if (m_fighters.Any(f => f.Busy))
                {
                    break;
                }

                EndTurn();
                break;

            case Phase.Over:
                if (m_wait > 0.0f)
                {
                    m_wait -= deltaTime;
                    if ((m_wait <= 0.0f) && !m_fighters.Any(f => f.Busy))
                    {
                        scene.GetSystem<BehaviorSystem>()?.Emit("BattleOver",
                            BehaviorValue.FromInt(m_won ? 1 : 0));
                    }
                    else if (m_wait <= 0.0f)
                    {
                        m_wait = 0.1f; // a death still playing
                    }
                }

                break;
        }

        Tally();
    }

    // ---- turns ----

    private void Gather(Scene scene)
    {
        m_fighters.AddRange(Fighter.In(scene)
            .OrderBy(f => f.Team)
            .ThenBy(f => f.Slot));
    }

    private IEnumerable<Fighter> Living(int team) =>
        m_fighters.Where(f => (f.Team == team) && !f.IsDead);

    private void NextTurn()
    {
        // The original's UpdateTurnBars, then its GetCurrentTurnBattleCard: the fullest bar acts,
        // the first in the list on a tie.
        List<Fighter> living = m_fighters.Where(f => !f.IsDead).ToList();
        foreach (Fighter f in living)
        {
            f.TurnBar += f.Card.Speed * 2;
        }

        Fighter actor = living.OrderByDescending(f => f.TurnBar).First();
        float most = MathF.Max(1.0f, actor.TurnBar);
        foreach (Fighter f in m_fighters)
        {
            f.ShowTurnShare(f.IsDead ? 0.0f : f.TurnBar / most);
        }

        m_actor = actor;
        m_actorName = (actor.IsPlayer ? "Ally " : "Enemy ") + actor.Name
            + (actor.Slot + 1).ToString(CultureInfo.InvariantCulture);
        actor.SetTurn(true);
        SetText("turn-label", (actor.IsPlayer ? "Your turn: " : "Enemy turn: ") + actor.Name);
        if (actor.IsPlayer)
        {
            SetPhase(Phase.Choosing);
            ShowSkills(actor);
            Choose(0); // the original chose the first skill as the turn began
        }
        else
        {
            SetPhase(Phase.AiWait);
            HideSkills();
            SetText("hint", actor.Name + " is thinking...");
            m_wait = m_aiWait;
        }
    }

    private void EndTurn()
    {
        Fighter? actor = m_actor;
        if (actor != null)
        {
            actor.SetTurn(false);
            actor.TurnBar = 0;
        }

        m_actor = null;
        m_turns++;
        bool playerAlive = Living(0).Any();
        bool enemyAlive = Living(1).Any();
        if (!playerAlive || !enemyAlive)
        {
            m_won = playerAlive;
            SetPhase(Phase.Over);
            HideSkills();
            SetText("turn-label", m_won ? "Victory!" : "Defeat...");
            SetText("hint", "");
            m_wait = m_outro;
            return;
        }

        NextTurn();
    }

    /// `actor` uses its skill `index` on `target` (and, for a skill for all, on every living
    /// enemy): a lunge at the target, the hits landing at its far end.
    private void Use(Fighter actor, int index, Fighter target)
    {
        Scene? scene = Scene;
        Skill skill = actor.Card.Skills[index];
        List<Fighter> targets = (skill.Target == SkillTarget.AllEnemies)
            ? Living(target.Team).ToList()
            : [target];
        foreach (Fighter f in m_fighters)
        {
            f.SetTargetable(false);
        }

        HideSkills();
        SetPhase(Phase.Acting);
        SetText("hint", actor.Name + " uses " + skill.Name + "!");
        int damage = BattleGlobals.DamageDealt(actor.Card.Attack, skill.Modifier);
        Float3 at = (scene != null) ? scene.GetWorldPosition(target.Entity) : default;
        actor.Lunge(at, () =>
        {
            foreach (Fighter t in targets)
            {
                _ = t.TakeDamage(damage);
            }
        });
    }

    // ---- the player's choice ----

    private void Choose(int index)
    {
        Fighter? actor = m_actor;
        if ((m_phase != Phase.Choosing) || (actor == null) || (index < 0)
            || (index >= actor.Card.Skills.Length))
        {
            return;
        }

        m_skill = index;
        Skill skill = actor.Card.Skills[index];
        for (int i = 0; i < 4; i++)
        {
            UIWidget? button = Hud(SkillId(i)) as UIWidget;
            if (button == null)
            {
                continue;
            }

            if (i == index)
            {
                button.AddClass("chosen");
            }
            else
            {
                button.RemoveClass("chosen");
            }
        }

        foreach (Fighter f in m_fighters)
        {
            f.SetTargetable((f.Team != actor.Team) && !f.IsDead);
        }

        SetText("skill-desc", skill.Name + ": " + skill.Description + "  (x"
            + skill.Modifier.ToString("0.#", CultureInfo.InvariantCulture)
            + ((skill.Target == SkillTarget.AllEnemies) ? ", all enemies)" : ", one enemy)"));
        SetText("hint", (skill.Target == SkillTarget.AllEnemies)
            ? "Click an enemy: " + skill.Name + " hits them all"
            : "Click an enemy to use " + skill.Name);
    }

    private void OnPicked(Fighter picked)
    {
        Fighter? actor = m_actor;
        if ((m_phase != Phase.Choosing) || (actor == null) || (m_skill < 0)
            || !ReferenceEquals(picked.Scene, Scene) || picked.IsDead
            || (picked.Team == actor.Team))
        {
            return;
        }

        Use(actor, m_skill, picked);
    }

    // ---- the HUD ----

    private void ShowHud()
    {
        ScreenStack? screens = Gui?.Screens;
        if (screens == null)
        {
            return;
        }

        m_hud = screens.PushDocument(HudDoc);
        for (int i = 0; i < 4; i++)
        {
            int index = i;
            _ = Hud(SkillId(i))
                ?.AddEventListener(EventType.MouseClick, _ => Choose(index));
        }

        HideSkills();
        SetText("turn-label", "Battle start!");
        SetText("hint", "");
    }

    private void ShowSkills(Fighter actor)
    {
        if (Hud("skills") is Node panel)
        {
            panel.Displayed = true;
        }

        for (int i = 0; i < 4; i++)
        {
            Node? button = Hud(SkillId(i));
            if (button is Button b)
            {
                bool has = i < actor.Card.Skills.Length;
                b.Displayed = has;
                if (has)
                {
                    b.Text = actor.Card.Skills[i].Name;
                }
            }
        }
    }

    private void HideSkills()
    {
        if (Hud("skills") is Node panel)
        {
            panel.Displayed = false;
        }

        SetText("skill-desc", "");
    }

    private Node? Hud(string id) => m_hud?.FindElement(id);

    private static string SkillId(int index) =>
        "skill-" + index.ToString(CultureInfo.InvariantCulture);

    private void SetText(string id, string text)
    {
        if (Hud(id) is Label label)
        {
            label.Text = text;
        }
    }

    private void SetPhase(Phase phase)
    {
        m_phase = phase;
        m_phaseNumber = (int)phase;
    }

    private void Tally()
    {
        m_playerHp = m_fighters.Where(f => f.Team == 0).Sum(f => f.Hp);
        m_enemyHp = m_fighters.Where(f => f.Team == 1).Sum(f => f.Hp);
    }
}
