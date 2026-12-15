using System;
using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Animation;
using Diligent.Scenes;
using Random = Diligent.Core.Random;
using static Diligent.Core.Math;

/// Pet: a dog or a cat on a lawn of the title backdrop. It trots to a spot on its lawn (the
/// rectangle xMin..xMax by zMin..zMax), does something there (stands about, sits, lies down, or
/// its own thing: the dog sniffs the grass, the cat grooms), then trots to another spot.
///
/// Its model is its first child, with the clips the slots name (Tools/blender/animals.py). Every
/// clip starts and ends in the same standing pose, so a switch at a clip's end does not snap; the
/// held actions last their clip's length, and standing about loops Idle for a while.
///
/// It walks by the Walk clip's OWN TRAVEL: the model's animator moves this entity by the clip's
/// root motion (Entity mode, aimed here), so the feet never slide. This only steers (it turns the
/// way it wants to go) and sets the pace (the clip's speed), slower while still turning.
public sealed class Pet : EntityBehavior
{
    private static Random s_choice = Random.FromSystemEntropy();

    private float m_xMin = -12.0f;

    private float m_xMax = -6.0f;

    private float m_zMin = 9.0f;

    private float m_zMax = 13.0f;

    private float m_speed = 0.8f;

    private float m_walkMetres = 0.55f;

    private Guid m_walkClip;

    private Guid m_idleClip;

    private Guid m_sitClip;

    private float m_sitSeconds = 4.0f;

    private Guid m_lieClip;

    private float m_lieSeconds = 5.0f;

    private Guid m_ownClip;

    private float m_ownSeconds = 3.0f;

    private EntityHandle m_model = EntityHandle.Invalid;

    private bool m_walking;

    private float m_toX;

    private float m_toZ;

    /// Radians; 0 faces +Z.
    private float m_yaw;

    /// Seconds left of what it is doing where it stands.
    private float m_left;

    public Pet()
    {
        Properties.Bind("xMin", () => m_xMin, v => m_xMin = v);
        Properties.Bind("xMax", () => m_xMax, v => m_xMax = v);
        Properties.Bind("zMin", () => m_zMin, v => m_zMin = v);
        Properties.Bind("zMax", () => m_zMax, v => m_zMax = v);
        Properties.Bind("speed", () => m_speed, v => m_speed = v);
        Properties.Bind("walkMetres", () => m_walkMetres, v => m_walkMetres = v);
        BindClip("walkClip", () => m_walkClip, v => m_walkClip = v);
        BindClip("idleClip", () => m_idleClip, v => m_idleClip = v);
        BindClip("sitClip", () => m_sitClip, v => m_sitClip = v);
        Properties.Bind("sitSeconds", () => m_sitSeconds, v => m_sitSeconds = v);
        BindClip("lieClip", () => m_lieClip, v => m_lieClip = v);
        Properties.Bind("lieSeconds", () => m_lieSeconds, v => m_lieSeconds = v);
        BindClip("ownClip", () => m_ownClip, v => m_ownClip = v);
        Properties.Bind("ownSeconds", () => m_ownSeconds, v => m_ownSeconds = v);
    }

    private void BindClip(string name, Func<Guid> read, Action<Guid> write) =>
        Properties.Bind(name, BehaviorValueKind.Asset,
            () => BehaviorValue.FromAsset(read()), value => write(value.AsAsset()));

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        m_model = scene.GetFirstChild(Entity);
        m_yaw = s_choice.NextFloat(-3.14159f, 3.14159f);
        scene.SetLocalRotation(Entity, FromYawPitchRoll(m_yaw, 0.0f, 0.0f));

        // Start in the middle of something, not all walking off at once.
        DoSomething();
        m_left = s_choice.NextFloat(0.5f, m_left);
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        if (!m_walking)
        {
            m_left -= deltaTime;
            if (m_left <= 0.0f)
            {
                WalkSomewhere();
            }

            return;
        }

        Float3 at = scene.GetLocalTransform(Entity).Position;
        float dx = m_toX - at.X;
        float dz = m_toZ - at.Z;
        float far = Sqrt((dx * dx) + (dz * dz));
        if (far < 0.05f)
        {
            DoSomething();
            return;
        }

        // Turn toward the spot (the short way round, easing), and walk the way it faces, so it
        // curves round rather than sliding sideways.
        float turn = Atan2(dx, dz) - m_yaw;
        while (turn > 3.14159f)
        {
            turn -= 6.28318f;
        }

        while (turn < -3.14159f)
        {
            turn += 6.28318f;
        }

        float ease = 4.0f * deltaTime;
        m_yaw += turn * ((ease < 1.0f) ? ease : 1.0f);
        scene.SetLocalRotation(Entity, FromYawPitchRoll(m_yaw, 0.0f, 0.0f));

        // Slow while still turning a long way round, so it does not orbit the spot; and slow as it
        // arrives, so the clip's travel stops on the spot rather than past it.
        float facing = Cos(turn);
        if (facing < 0.2f)
        {
            facing = 0.2f;
        }

        float arriving = Clamp(far / 0.3f, 0.3f, 1.0f);
        SetPace(m_speed * facing * arriving);
    }

    private void WalkSomewhere()
    {
        m_toX = s_choice.NextFloat(m_xMin, m_xMax);
        m_toZ = s_choice.NextFloat(m_zMin, m_zMax);
        m_walking = true;
        PlayClip(m_walkClip);
        SetPace(m_speed);
    }

    private void DoSomething()
    {
        m_walking = false;
        int pick = s_choice.NextInt(0, 4);
        if ((pick == 1) && (m_sitClip != Guid.Empty))
        {
            PlayClip(m_sitClip);
            m_left = m_sitSeconds;
        }
        else if ((pick == 2) && (m_lieClip != Guid.Empty))
        {
            PlayClip(m_lieClip);
            m_left = m_lieSeconds;
        }
        else if ((pick == 3) && (m_ownClip != Guid.Empty))
        {
            PlayClip(m_ownClip);
            m_left = m_ownSeconds;
        }
        else
        {
            PlayClip(m_idleClip);
            m_left = s_choice.NextFloat(2.0f, 5.0f);
        }

        SetClipSpeed(1.0f);
    }

    private void PlayClip(Guid clip)
    {
        SkeletalAnimationComponentManager? animators = Animators();
        if ((animators == null) || (clip == Guid.Empty))
        {
            return;
        }

        animators.SetClip(m_model, clip);
        animators.Play(m_model);
    }

    private void SetPace(float pace) => SetClipSpeed(pace / m_walkMetres);

    private void SetClipSpeed(float speed)
    {
        SkeletalAnimationComponentManager? animators = Animators();
        if (animators != null)
        {
            animators.Get(m_model).Speed = speed;
        }
    }

    /// The model's animator, or null when there is no model or it carries none.
    private SkeletalAnimationComponentManager? Animators()
    {
        if (!m_model.IsAssigned)
        {
            return null;
        }

        SkeletalAnimationComponentManager? animators =
            Scene?.GetSystem<SkeletalAnimationComponentManager>();
        return ((animators != null) && animators.Has(m_model)) ? animators : null;
    }
}
