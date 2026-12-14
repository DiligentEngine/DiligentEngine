using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Audio;
using Diligent.Engine.Behavior;
using Diligent.Engine.Input;
using Diligent.Engine.Spline;
using Diligent.Scenes;
using Particles;

/// Avalanche: chases the rider down the last stretch. On an entity following the course line (a
/// path follow on the Course spline, stopped), with the Avalanche particle effect under it
/// ("Front") and a looping Rumble source ("Rumble"). Placed by Tools/course.py on a course that
/// has one.
///
/// When the rider passes `release` metres down the line, the snow breaks loose `lead` metres
/// behind it ("AvalancheReleased") and runs down the line, gathering speed from `startSpeed` at
/// `gather` m/s each second up to `topSpeed`: a rider riding clean stays ahead; one who crashes
/// loses it. The gap is announced as it changes ("AvalancheGap", whole metres) for the HUD, the
/// rumble grows as it closes, and so does the pad's. Within `reach` of the rider it catches it
/// ("AvalancheCaught": the board crashes) and is spent: it rolls on over the rider and past for
/// `passSeconds`, then settles. It stops at the finish ("RunFinished"), and a new run
/// ("RunRestart") puts it back to wait.
public sealed class Avalanche : EntityBehavior
{
    private EntityHandle m_course = EntityHandle.Invalid;

    private float m_release = 300.0f;

    private float m_lead = 35.0f;

    private float m_startSpeed = 15.0f;

    private float m_topSpeed = 22.5f;

    private float m_gather = 3.0f;

    private float m_reach = 4.0f;

    private float m_passSeconds = 2.5f;

    private float m_hearFrom = 60.0f;

    private float m_rumbleVolume = 0.9f;

    private EntityHandle m_rider = EntityHandle.Invalid;

    private bool m_released;

    private bool m_finished;

    private float m_speed;

    private int m_lastGap = -1;

    private float m_padTimer;

    /// After a catch, how long it rolls on yet (s); -1 before one.
    private float m_passing = -1.0f;

    public Avalanche()
    {
        Properties.Bind("course", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_course), value => m_course = value.AsEntity());
        Properties.Bind("release", () => m_release, v => m_release = v);
        Properties.Bind("lead", () => m_lead, v => m_lead = v);
        Properties.Bind("startSpeed", () => m_startSpeed, v => m_startSpeed = v);
        Properties.Bind("topSpeed", () => m_topSpeed, v => m_topSpeed = v);
        Properties.Bind("gather", () => m_gather, v => m_gather = v);
        Properties.Bind("reach", () => m_reach, v => m_reach = v);
        Properties.Bind("passSeconds", () => m_passSeconds, v => m_passSeconds = v);
        Properties.Bind("hearFrom", () => m_hearFrom, v => m_hearFrom = v);
        Properties.Bind("rumbleVolume", () => m_rumbleVolume, v => m_rumbleVolume = v);

        // Over the line: the snow settles behind the rider.
        Messages.Subscribe("RunFinished", _ =>
        {
            m_finished = true;
            Quiet();
        });

        // A new run: back to waiting, still and silent.
        Messages.Subscribe("RunRestart", _ => Park());
    }

    public override void OnStart()
    {
        m_rider = Scene?.FindEntityByName("Rider") ?? EntityHandle.Invalid;
        Park();
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        SplineComponentManager? splines = scene?.GetSystem<SplineComponentManager>();
        PathFollowComponentManager? follows = Follows();
        if ((scene == null) || (splines == null) || (follows == null)
            || !m_rider.IsAssigned || !m_course.IsAssigned || m_finished)
        {
            return;
        }

        SplineHit here = splines.ClosestPoint(m_course, scene.GetWorldPosition(m_rider));
        if (!here.Valid)
        {
            return;
        }

        float rider = here.Distance;
        if (!m_released)
        {
            if (rider < m_release)
            {
                return;
            }

            m_released = true;
            m_speed = m_startSpeed;
            {
                ref PathFollowComponent follow = ref follows.Get(Entity);
                follow.Distance = rider - m_lead;
                follow.Playing = true;
            }

            scene.GetSystem<ParticleEffectComponentManager>()?.Play(Child("Front"));
            EntityHandle rumble = Child("Rumble");
            AudioSceneSystem? audio = scene.GetSystem<AudioSceneSystem>();
            audio?.SetVolume(rumble, 0.0f, 0.0f);
            _ = audio?.Play(rumble);
            scene.GetSystem<BehaviorSystem>()?.Emit("AvalancheReleased",
                BehaviorValue.FromInt((int)m_lead));
        }

        if (m_passing >= 0.0f)
        {
            // Spent: over the rider and on, then settled.
            m_passing -= deltaTime;
            if (m_passing < 0.0f)
            {
                m_finished = true;
                Quiet();
            }

            return;
        }

        m_speed += m_gather * deltaTime;
        m_speed = (m_speed > m_topSpeed) ? m_topSpeed : m_speed;
        follows.Get(Entity).Speed = m_speed;

        float gap = rider - follows.Get(Entity).Distance;
        BehaviorSystem? bus = scene.GetSystem<BehaviorSystem>();
        if (gap <= m_reach)
        {
            bus?.Emit("AvalancheCaught", BehaviorValue.FromInt(1));
            bus?.Emit("AvalancheGap", BehaviorValue.FromInt(0));
            FindService<RunInput>()?.Rumble(1.0f, 0.6f, 0.6f);
            m_passing = m_passSeconds;
            return;
        }

        int metres = (gap > 0.0f) ? (int)gap : 0;
        if (metres != m_lastGap)
        {
            m_lastGap = metres;
            bus?.Emit("AvalancheGap", BehaviorValue.FromInt(metres));
        }

        // Louder and harder on the pad the closer it is: faint at hearFrom, loudest at reach.
        float near = 1.0f - ((gap - m_reach) / (m_hearFrom - m_reach));
        near = (near < 0.0f) ? 0.0f : ((near > 1.0f) ? 1.0f : near);
        scene.GetSystem<AudioSceneSystem>()?.SetVolume(Child("Rumble"),
            m_rumbleVolume * (0.25f + (0.75f * near)), 0.2f);

        m_padTimer -= deltaTime;
        if ((m_padTimer <= 0.0f) && (near > 0.3f))
        {
            FindService<RunInput>()?.Rumble(0.5f * near, 0.15f * near, 0.25f);
            m_padTimer = 0.2f;
        }
    }

    private PathFollowComponentManager? Follows()
    {
        PathFollowComponentManager? follows = Scene?.GetSystem<PathFollowComponentManager>();
        return ((follows != null) && follows.Has(Entity)) ? follows : null;
    }

    private void Park()
    {
        m_released = false;
        m_finished = false;
        m_speed = 0.0f;
        m_lastGap = -1;
        m_passing = -1.0f;
        PathFollowComponentManager? follows = Follows();
        if (follows != null)
        {
            ref PathFollowComponent follow = ref follows.Get(Entity);
            follow.Speed = 0.0f;
            follow.Distance = 0.0f;
        }

        Quiet();
    }

    private void Quiet()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        PathFollowComponentManager? follows = Follows();
        if (follows != null)
        {
            follows.Get(Entity).Speed = 0.0f;
        }

        EntityHandle front = Child("Front");
        if (front.IsAssigned)
        {
            scene.GetSystem<ParticleEffectComponentManager>()?.Stop(front);
        }

        EntityHandle rumble = Child("Rumble");
        if (rumble.IsAssigned)
        {
            scene.GetSystem<AudioSceneSystem>()?.SetVolume(rumble, 0.0f, 1.0f);
        }
    }

    private EntityHandle Child(string name) =>
        Scene?.FindChildByName(Entity, name) ?? EntityHandle.Invalid;
}
