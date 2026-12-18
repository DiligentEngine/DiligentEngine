using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Behavior;
using Diligent.Core;
using Diligent.Engine.GUI;
using Diligent.Engine.Render;
using Diligent.GUI;
using Diligent.Scenes;
using Action = System.Action;
using Math = System.Math;

/// Fighter: one fighter on the stage (the original's BattleCard and BattleCardScript): its card's
/// stats, its hit points and turn bar, and how it shows them. On the fighter's entity, whose
/// children the scene gives it:
/// - Model: the fighter's model (a prefab instance under it), which this moves: an idle bob, the
///   lunge of an attack, the shake of a hit, and the sink of a death.
/// - Plate: a GUI billboard (FighterPlate): the name, the hit point bar and its number, the turn
///   bar, a damage number over them, and under them the pick area over the body, which a click
///   chooses this fighter by ("Picked").
/// - Ring: a ring on the ground, shown while the fighter can be targeted.
/// - Marker: a gold ring on the ground, shown while it is this fighter's turn (its plate lit too).
///
/// The battle (BattleManager) reads and drives it; nothing here decides anything.
public sealed class Fighter : EntityBehavior
{
    /// The card it fights with: Julius, Thor, Slime, Golem or Bat.
    [BehaviorProperty]
    private string m_card = "Slime";

    /// 0 the player's team, 1 the enemy's.
    [BehaviorProperty]
    private int m_team;

    /// Its place in its team's row, 0 first: the order turns are settled in on a tie.
    [BehaviorProperty]
    private int m_slot;

    /// How far short of its target an attack's lunge stops (m).
    [BehaviorProperty]
    private float m_reach = 1.3f;

    /// The pick area's size class on the plate (FighterPlate's sheet): small, medium or large.
    [BehaviorProperty]
    private string m_size = "medium";

    private const float LungeOut = 0.28f;
    private const float LungeBack = 0.32f;
    private const float HitTime = 0.4f;
    private const float DeathTime = 1.1f;
    private const float NumberTime = 1.1f;

    /// The fighters that have started, every scene's: the battle takes its scene's.
    private static readonly List<Fighter> s_all = [];

    /// A fighter's pick area was clicked.
    public static event Action<Fighter>? Picked;

    private EntityHandle m_model;
    private EntityHandle m_plate;
    private EntityHandle m_ring;
    private EntityHandle m_marker;
    private bool m_wired;
    private Float3 m_ringScale;
    private Float3 m_markerScale;

    private float m_time;
    private float m_shownHp = 1.0f;
    private float m_turnShown;

    // The lunge: toward m_lungeTo and back, m_impact called at its far end.
    private float m_lunge = -1.0f;
    private Float3 m_lungeTo;
    private Action? m_impact;

    private float m_hit = -1.0f;
    private float m_death = -1.0f;
    private float m_number = -1.0f;
    private bool m_gone;

    public Card Card { get; private set; } = Card.Slime;

    public int Team => m_team;

    public int Slot => m_slot;

    public bool IsPlayer => m_team == 0;

    public int BaseHp { get; private set; }

    public int Hp { get; private set; }

    public int TurnBar { get; set; }

    public bool IsDead => Hp <= 0;

    /// An attack, a hit or a death still playing.
    public bool Busy => (m_lunge >= 0.0f) || (m_hit >= 0.0f) || (m_death >= 0.0f);

    public string Name => Card.Name;

    public static IEnumerable<Fighter> In(Scene scene)
    {
        foreach (Fighter f in s_all)
        {
            if (ReferenceEquals(f.Scene, scene))
            {
                yield return f;
            }
        }
    }

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        Card = Card.Named(m_card);
        BaseHp = Card.Hp;
        Hp = Math.Clamp(Card.Hp, 0, BattleGlobals.MaxHp);
        TurnBar = 0;
        m_time = m_slot * 0.9f + m_team * 0.4f;
        m_model = scene.FindChildByName(Entity, "Model");
        m_plate = scene.FindChildByName(Entity, "Plate");
        m_ring = scene.FindChildByName(Entity, "Ring");
        m_marker = scene.FindChildByName(Entity, "Marker");
        m_ringScale = m_ring.IsAssigned ? scene.GetLocalTransform(m_ring).Scale : default;
        m_markerScale = m_marker.IsAssigned ? scene.GetLocalTransform(m_marker).Scale : default;
        SetShown(m_ring, false);
        SetShown(m_marker, false);
        _ = s_all.RemoveAll(f => f.Scene == null); // a stopped scene's, should one not have said
        s_all.Add(this);
    }

    public override void OnDestroy() => s_all.Remove(this);

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if ((scene == null) || m_gone)
        {
            return;
        }

        m_time += deltaTime;
        Wire();
        Animate(scene, deltaTime);
        ShowPlate(deltaTime);
    }

    // ---- what the battle asks of it ----

    /// Takes a hit of `damage` (before its defense): the hit points it lost.
    public int TakeDamage(int damage)
    {
        int taken = BattleGlobals.DamageReceived(damage, Card.Defense);
        Hp = Math.Clamp(Hp - taken, 0, BattleGlobals.MaxHp);
        m_hit = 0.0f;
        m_number = 0.0f;
        if (Plate("dmg") is Label number)
        {
            number.Text = "-" + taken.ToString(CultureInfo.InvariantCulture);
        }

        if (IsDead)
        {
            m_death = 0.0f;
        }

        return taken;
    }

    /// Lunges at `target` (a point on the ground) and back; `impact` is called at the far end.
    public void Lunge(Float3 target, Action impact)
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            impact();
            return;
        }

        Float3 from = scene.GetWorldPosition(Entity);
        Float3 to = new Float3(target.X - from.X, 0.0f, target.Z - from.Z);
        float length = MathF.Sqrt((to.X * to.X) + (to.Z * to.Z));
        float go = MathF.Max(0.0f, length - m_reach);
        m_lungeTo = (length > 0.001f) ? to * (go / length) : new Float3(0.0f, 0.0f, 0.0f);
        m_impact = impact;
        m_lunge = 0.0f;
    }

    public void SetTurn(bool on)
    {
        SetShown(m_marker, on && !IsDead);
        SetClass("acting", on && !IsDead);
    }

    public void SetTargetable(bool on)
    {
        SetShown(m_ring, on && !IsDead);
        SetClass("targetable", on && !IsDead);
    }

    private void SetClass(string name, bool on)
    {
        if (PlateRoot() is not UIWidget root)
        {
            return;
        }

        if (on)
        {
            root.AddClass(name);
        }
        else
        {
            root.RemoveClass(name);
        }
    }

    /// The turn bar's share of the fullest bar (the original's turn bar percentage).
    public void ShowTurnShare(float share) => m_turnShown = Math.Clamp(share, 0.0f, 1.0f);

    // ---- showing it ----

    private void Animate(Scene scene, float deltaTime)
    {
        Float3 offset = new Float3(0.0f, 0.0f, 0.0f);
        float squash = 1.0f + (0.035f * MathF.Sin(m_time * 2.6f));

        if (m_lunge >= 0.0f)
        {
            m_lunge += deltaTime;
            float t;
            if (m_lunge < LungeOut)
            {
                t = Smooth(m_lunge / LungeOut);
            }
            else
            {
                if (m_impact != null)
                {
                    Action impact = m_impact;
                    m_impact = null;
                    impact();
                }

                t = 1.0f - Smooth((m_lunge - LungeOut) / LungeBack);
                if (m_lunge >= LungeOut + LungeBack)
                {
                    m_lunge = -1.0f;
                    t = 0.0f;
                }
            }

            // A hop on the way: up in the middle.
            offset = (m_lungeTo * t) + new Float3(0.0f, 0.35f * MathF.Sin(t * MathF.PI), 0.0f);
        }

        float tint = 1.0f;
        if (m_hit >= 0.0f)
        {
            m_hit += deltaTime;
            float k = 1.0f - Math.Clamp(m_hit / HitTime, 0.0f, 1.0f);
            offset += new Float3(MathF.Sin(m_hit * 70.0f) * 0.09f * k, 0.0f, 0.0f);
            tint = k;
            if (m_hit >= HitTime)
            {
                m_hit = -1.0f;
            }
        }

        float fade = 0.0f;
        if ((m_death >= 0.0f) && (m_hit < 0.0f))
        {
            m_death += deltaTime;
            float k = Math.Clamp(m_death / DeathTime, 0.0f, 1.0f);
            fade = k;
            offset += new Float3(0.0f, -0.9f * k * k, 0.0f);
            squash = 1.0f - (0.4f * k);
            if (m_death >= DeathTime)
            {
                m_death = -1.0f;
                Gone(scene);
                return;
            }
        }

        if (m_model.IsAssigned)
        {
            if ((m_lunge < 0.0f) && (m_death < 0.0f) && !IsDead)
            {
                offset += new Float3(0.0f, 0.03f + (0.03f * MathF.Sin(m_time * 2.6f)), 0.0f);
            }

            scene.SetLocalPosition(m_model, offset);
            float wide = 1.0f + ((1.0f - squash) * 0.5f);
            scene.SetLocalScale(m_model, new Float3(wide, squash, wide));
            if ((m_hit >= 0.0f) || (m_death >= 0.0f))
            {
                Tint(scene, m_model, new Color(1.0f, 1.0f - (0.75f * tint), 1.0f - (0.75f * tint),
                    1.0f), fade);
            }
        }

        Pulse(scene, m_marker, m_markerScale, 2.0f, 0.05f, 4.0f);
        Pulse(scene, m_ring, m_ringScale, 0.0f, 0.06f, 6.0f);
    }

    /// A ground ring shown: its size (as the scene made it) breathing, turning at `spin`.
    private void Pulse(Scene scene, EntityHandle ring, Float3 scale, float spin, float amount,
        float rate)
    {
        if (!ring.IsAssigned || !scene.IsActive(ring))
        {
            return;
        }

        float s = 1.0f + (amount * MathF.Sin(m_time * rate));
        scene.SetLocalScale(ring, new Float3(scale.X * s, scale.Y, scale.Z * s));
        scene.SetLocalRotation(ring, Quaternion.FromAxisAngle(Float3.UnitY, m_time * spin));
    }

    /// The plate's bars: the hit points easing down to what they are (the original's MoveTowards),
    /// the turn bar as it stands, and the damage number popping up and fading.
    private void ShowPlate(float deltaTime)
    {
        UIWidget? root = PlateRoot() as UIWidget;
        if (root == null)
        {
            return;
        }

        float hp = (BaseHp > 0) ? (float)Hp / BaseHp : 0.0f;
        m_shownHp = MoveTowards(m_shownHp, hp, 0.6f * deltaTime);
        if (root.FindElement("hp") is ProgressBar hpBar)
        {
            hpBar.Value = m_shownHp;
        }

        if (root.FindElement("hp-text") is Label hpText)
        {
            hpText.Text = Hp.ToString(CultureInfo.InvariantCulture) + " / "
                + BaseHp.ToString(CultureInfo.InvariantCulture);
        }

        if (root.FindElement("turn") is ProgressBar turnBar)
        {
            turnBar.Value = m_turnShown;
        }

        if (root.FindElement("dmg") is Label number)
        {
            if (m_number >= 0.0f)
            {
                m_number += deltaTime;
                float k = Math.Clamp(m_number / NumberTime, 0.0f, 1.0f);
                number.Opacity = 1.0f - (k * k);
                float pop = 1.0f + (0.6f * MathF.Max(0.0f, 1.0f - (k * 6.0f)));
                number.Scale = new Float2(pop, pop);
                if (m_number >= NumberTime)
                {
                    m_number = -1.0f;
                }
            }
            else
            {
                number.Opacity = 0.0f;
            }
        }
    }

    /// The plate's tree, once its billboard has built it (the frame after the scene starts).
    private Node? PlateRoot()
    {
        Scene? scene = Scene;
        GuiBillboardComponentManager? boards = scene?.GetSystem<GuiBillboardComponentManager>();
        if ((boards == null) || !m_plate.IsAssigned || !boards.Has(m_plate))
        {
            return null;
        }

        return boards.Get(m_plate).Root;
    }

    private Node? Plate(string id) => PlateRoot()?.FindElement(id);

    /// The plate's name, its size class, and its pick area's click, once it is built.
    private void Wire()
    {
        if (m_wired)
        {
            return;
        }

        UIWidget? root = PlateRoot() as UIWidget;
        if (root == null)
        {
            return;
        }

        m_wired = true;
        root.AddClass(m_size);
        root.AddClass(IsPlayer ? "ally" : "enemy");
        if (root.FindElement("name") is Label name)
        {
            name.Text = Card.Name;
        }

        _ = root.FindElement("pick")?.AddEventListener(EventType.MouseClick, _ =>
        {
            if (!IsDead)
            {
                Picked?.Invoke(this);
            }
        });
    }

    /// Dead and faded: the fighter, its plate and its marks hidden (the original disabled the
    /// entity).
    private void Gone(Scene scene)
    {
        m_gone = true;
        SetShown(m_ring, false);
        SetShown(m_marker, false);
        GuiBillboardComponentManager? boards = scene.GetSystem<GuiBillboardComponentManager>();
        if ((boards != null) && m_plate.IsAssigned && boards.Has(m_plate))
        {
            boards.Edit(m_plate).Visible = false;
        }

        if (m_model.IsAssigned)
        {
            scene.SetActive(m_model, false);
        }
    }

    private void SetShown(EntityHandle entity, bool shown)
    {
        Scene? scene = Scene;
        if ((scene != null) && entity.IsAssigned)
        {
            scene.SetActive(entity, shown);
        }
    }

    /// Every mesh under `entity` tinted and faded (through Edit, so the renderer sees it).
    private static void Tint(Scene scene, EntityHandle entity, Color color, float fade)
    {
        MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();
        if (meshes == null)
        {
            return;
        }

        TintUnder(scene, meshes, entity, color, fade);
    }

    private static void TintUnder(Scene scene, MeshComponentManager meshes, EntityHandle entity,
        Color color, float fade)
    {
        if (meshes.Has(entity))
        {
            ref MeshComponent mesh = ref meshes.Edit(entity);
            mesh.Color = color;
            mesh.Fade = fade;
        }

        for (EntityHandle child = scene.GetFirstChild(entity); child.IsAssigned;
            child = scene.GetNextSibling(child))
        {
            TintUnder(scene, meshes, child, color, fade);
        }
    }

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0.0f, 1.0f);
        return t * t * (3.0f - (2.0f * t));
    }

    private static float MoveTowards(float a, float b, float rate)
    {
        float diff = b - a;
        return (MathF.Abs(diff) <= rate) ? b : a + (MathF.Sign(diff) * rate);
    }
}
