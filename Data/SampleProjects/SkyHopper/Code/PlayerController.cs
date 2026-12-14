using System;
using Diligent.Audio;
using Diligent.Behavior;
using Diligent.Core;
using Diligent.Engine.Animation;
using Diligent.Engine.Audio;
using Diligent.Engine.Behavior;
using Diligent.Engine.Input;
using Diligent.Engine.Physics;
using Diligent.Scenes;
using Diligent.Scenes.Resource;

/// PlayerController: the player's movement, jump, facing and animation.
///
/// On the Player entity, which carries a Character component (a kinematic capsule: its position
/// is the capsule's centre). The model is the entity's first child, the Character prefab
/// instance, whose root plays the skeletal clips.
///
/// The camera looks down -Z from behind, so the "Move" axis maps straight to the ground plane:
/// W (+Y) walks toward -Z, D (+X) toward +X.
///
/// A fall or a hit is PACED so the player can find themselves again: a poof where they went, a
/// moment out of sight while the camera glides back to the safe ground (the player already moved
/// there, facing the way they stood on it), a poof as they reappear, then a moment of blinking in
/// which nothing can hurt. Safe ground is a spot stood still on with ground all round it: near an
/// edge the nearest spot that has it is kept instead, so a respawn never starts half off a ledge.
///
/// The pad rumbles with the game: a heavy jolt for a fall or a hit, a sharp kick off a stomped
/// enemy, a thud for a hard landing, and a happy pulse at the flag.
public sealed class PlayerController : EntityBehavior
{
    /// The Character model's clips (Models/Character/Character).
    private static readonly Guid IdleClip = new Guid("14343803-0b93-4a67-b5d1-d7a576b64cc9");
    private static readonly Guid RunClip = new Guid("a2d4c958-8964-4224-9289-97beb0a41c89");
    private static readonly Guid JumpClip = new Guid("3fd62e75-404e-4b29-a913-68a5d9fde971");

    /// The effects (FX/*): dust at the feet on a jump and a hard landing, a poof on a respawn.
    private static readonly Guid Dust = new Guid("2b002bd0-886e-432c-8b00-d5c3db66ea6c");
    private static readonly Guid Poof = new Guid("f0541014-2e5a-478f-979a-cf67c23194bf");

    /// From the capsule's centre to its feet: half height plus radius.
    private const float Feet = 0.95f;

    /// The sounds (Audio/*).
    private static readonly Guid JumpSound = new Guid("b6d8a7fa-79ca-4d15-8e82-83cb8a8ea218");
    private static readonly Guid HurtSound = new Guid("43f9b3a6-f395-4193-abda-ef7d4221f894");
    private static readonly Guid FallSound = new Guid("bebee0ce-83ac-4849-bb41-8db476d51902");

    private float m_moveSpeed = 7.0f;
    private float m_acceleration = 40.0f;
    private float m_airAcceleration = 12.0f;
    private float m_jumpSpeed = 9.5f;
    private float m_coyoteTime = 0.12f;
    private float m_jumpBuffer = 0.12f;
    private float m_turnSpeed = 14.0f;
    private float m_killHeight = -15.0f;
    private float m_safeGroundTime = 0.4f;
    private float m_bounceSpeed = 8.0f;
    private float m_respawnDelay = 0.8f;
    private float m_graceTime = 1.2f;
    private float m_safeMargin = 0.7f;

    // ---- runtime ----
    private float m_velX;
    private float m_velZ;
    private float m_yaw;
    private float m_sinceGrounded;
    private float m_sinceJumpPressed = 1000.0f;
    private int m_anim = -1; // 0 idle, 1 run, 2 jump
    private Float3 m_spawn;
    private EntityHandle m_model;
    private int m_deaths;

    /// Seconds left of the grace after a respawn, while a hazard still touching cannot hurt.
    private float m_invulnerable;

    /// How long the player has stood grounded; past a moment, where it stands is safe ground.
    private float m_groundedFor;

    /// Grounded last frame, and how long the current time in the air has lasted.
    private bool m_wasGrounded = true;
    private float m_airTime;

    /// The level is won: no more input, the player stands and enjoys it.
    private bool m_celebrating;

    /// Seconds left out of sight before reappearing (below 0: not respawning).
    private float m_respawning = -1.0f;

    /// The current still moment has been looked at for safe ground (once per stand).
    private bool m_safeChecked;

    /// The facing the player had on the safe ground, which a respawn gives back.
    private float m_spawnYaw;

    private EntityHandle m_camera;

    public PlayerController()
    {
        Properties.Bind("moveSpeed", () => m_moveSpeed, v => m_moveSpeed = v);
        Properties.Bind("acceleration", () => m_acceleration, v => m_acceleration = v);
        Properties.Bind("airAcceleration", () => m_airAcceleration, v => m_airAcceleration = v);
        Properties.Bind("jumpSpeed", () => m_jumpSpeed, v => m_jumpSpeed = v);
        Properties.Bind("coyoteTime", () => m_coyoteTime, v => m_coyoteTime = v);
        Properties.Bind("jumpBuffer", () => m_jumpBuffer, v => m_jumpBuffer = v);
        Properties.Bind("turnSpeed", () => m_turnSpeed, v => m_turnSpeed = v);
        Properties.Bind("killHeight", () => m_killHeight, v => m_killHeight = v);
        Properties.Bind("safeGroundTime", () => m_safeGroundTime, v => m_safeGroundTime = v);
        Properties.Bind("bounceSpeed", () => m_bounceSpeed, v => m_bounceSpeed = v);
        Properties.Bind("respawnDelay", () => m_respawnDelay, v => m_respawnDelay = v);
        Properties.Bind("graceTime", () => m_graceTime, v => m_graceTime = v);
        Properties.Bind("safeMargin", () => m_safeMargin, v => m_safeMargin = v);

        // Came down on an enemy: bounce off it, in the air as on the ground.
        Messages.Subscribe("Bounce", Bounce);

        // A hazard or an enemy touched the player: the same as a fall, with a jolt of the camera.
        Messages.Subscribe("Hurt", Hurt);

        // The flag is reached: stop taking input and stand still for the celebration.
        Messages.Subscribe("Celebrate", Celebrate);
    }

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        m_spawn = scene.GetWorldPosition(Entity);
        m_model = scene.GetFirstChild(Entity);
        m_camera = scene.FindEntityByName("Camera");
        PlayAnim(0);
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if ((scene == null) || (deltaTime <= 0.0f))
        {
            return;
        }

        CharacterComponentManager? characters = scene.GetSystem<CharacterComponentManager>();
        if ((characters == null) || !characters.Has(Entity))
        {
            return;
        }

        if (m_invulnerable > 0.0f)
        {
            m_invulnerable -= deltaTime;
        }

        if (m_respawning >= 0.0f)
        {
            // Out of sight at the safe ground, standing still while the camera arrives.
            characters.MoveCharacter(Entity, new Float3(0.0f, 0.0f, 0.0f));
            m_respawning -= deltaTime;
            if (m_respawning < 0.0f)
            {
                ShowModel(scene, true);
                _ = scene.GetSystem<PrefabSpawnSystem>()?.Spawn(Poof,
                    scene.GetWorldPosition(Entity));
            }

            return;
        }

        // The grace after reappearing: a blink, ten times a second.
        ShowModel(scene, (m_invulnerable <= 0.0f)
            || ((int)(m_invulnerable * 10.0f) % 2 == 0));

        bool grounded = characters.Get(Entity).Grounded;

        // The feet stand on the ground under them only while the hero stands on it: in the air
        // the jump pose holds them at the model's ground, and they would reach for the floor
        // below.
        FootIkComponentManager? feet = scene.GetSystem<FootIkComponentManager>();
        if ((feet != null) && feet.Has(Entity))
        {
            feet.Edit(Entity).Active = grounded;
        }

        m_sinceGrounded = grounded ? 0.0f : (m_sinceGrounded + deltaTime);

        // A hard landing kicks up dust; a hop off a step does not.
        if (grounded && !m_wasGrounded && (m_airTime > 0.35f))
        {
            Dusts(scene);
            FindService<RunInput>()?.Rumble(0.3f, 0.1f, 0.08f); // the thud of landing
        }

        m_airTime = grounded ? 0.0f : (m_airTime + deltaTime);
        m_wasGrounded = grounded;

        // Safe ground: a spot stood STILL on for a moment becomes the respawn point, so a fall
        // costs one jump, not the level. Still, because walking into a hazard passes over ground
        // that is not safe; standing still inside a hazard's reach hurts at once.
        bool still = ((m_velX * m_velX) + (m_velZ * m_velZ)) < 0.25f;
        m_groundedFor = (grounded && still) ? (m_groundedFor + deltaTime) : 0.0f;
        if (m_groundedFor <= 0.0f)
        {
            m_safeChecked = false;
        }

        if ((m_groundedFor > m_safeGroundTime) && (m_invulnerable <= 0.0f) && !m_safeChecked)
        {
            m_safeChecked = true;
            if (FindSafeSpot(scene, scene.GetWorldPosition(Entity), out Float3 spot))
            {
                m_spawn = new Float3(spot.X, spot.Y + 0.1f, spot.Z);
                m_spawnYaw = m_yaw;
            }
        }

        RunInput? input = FindService<RunInput>();
        bool jumpPressed = (input != null) && input.WasPressed("Jump");
        m_sinceJumpPressed = jumpPressed ? 0.0f : (m_sinceJumpPressed + deltaTime);

        // Steer the horizontal velocity toward the stick, snappier on the ground.
        Float2 move = (m_celebrating || (input == null))
            ? new Float2(0.0f, 0.0f)
            : input.Value2D("Move");
        float targetX = move.X * m_moveSpeed;
        float targetZ = -move.Y * m_moveSpeed;
        float rate = (grounded ? m_acceleration : m_airAcceleration) * deltaTime;
        m_velX = Approach(m_velX, targetX, rate);
        m_velZ = Approach(m_velZ, targetZ, rate);
        characters.MoveCharacter(Entity, new Float3(m_velX, 0.0f, m_velZ));

        // Jump: buffered, and allowed a moment after walking off a ledge.
        if (!m_celebrating && (m_sinceJumpPressed <= m_jumpBuffer)
            && (m_sinceGrounded <= m_coyoteTime))
        {
            characters.Edit(Entity).Jump(m_jumpSpeed);
            Dusts(scene);
            _ = FindService<RunAudio>()?.PlayOneShot(JumpSound, AudioBus.Effects, 0.8f);
            m_sinceJumpPressed = 1000.0f;
            m_sinceGrounded = 1000.0f;
        }

        // Face the way we move.
        float speed = MathF.Sqrt((m_velX * m_velX) + (m_velZ * m_velZ));
        if (speed > 0.5f)
        {
            float wanted = MathF.Atan2(m_velX, m_velZ);
            m_yaw = TurnToward(m_yaw, wanted, m_turnSpeed * deltaTime);
            scene.SetLocalRotation(Entity, Quaternion.FromAxisAngle(Float3.UnitY, m_yaw));
        }

        PlayAnim(!grounded ? 2 : ((speed > 0.5f) ? 1 : 0));

        // The grace after a respawn also covers the frame or two before the teleport lands, when
        // the player is still below the kill height.
        if ((m_invulnerable <= 0.0f)
            && (scene.GetWorldPosition(Entity).Y < m_killHeight))
        {
            _ = FindService<RunAudio>()?.PlayOneShot(FallSound);
            Respawn(scene);
        }
    }

    /// Came down on an enemy: bounce off it, in the air as on the ground.
    private void Bounce()
    {
        Scene? scene = Scene;
        CharacterComponentManager? characters = scene?.GetSystem<CharacterComponentManager>();
        if ((characters == null) || !characters.Has(Entity))
        {
            return;
        }

        characters.Edit(Entity).Launch(m_bounceSpeed);
        m_sinceGrounded = 1000.0f; // the bounce is not a coyote jump
        FindService<RunInput>()?.Rumble(0.25f, 0.6f, 0.12f); // a sharp kick off the enemy
    }

    /// A hazard or an enemy touched the player: the same as a fall, with a jolt of the camera.
    private void Hurt()
    {
        Scene? scene = Scene;
        if ((scene == null) || (m_invulnerable > 0.0f) || m_celebrating)
        {
            return;
        }

        Shake(0.35f);
        _ = FindService<RunAudio>()?.PlayOneShot(HurtSound);
        Respawn(scene);
    }

    /// The flag is reached: stop taking input and stand still for the celebration.
    private void Celebrate()
    {
        m_celebrating = true;
        FindService<RunInput>()?.Rumble(0.2f, 0.5f, 0.35f); // a happy pulse
    }

    /// A fall or a hit: a poof where the player went, then back to the last safe ground with no
    /// momentum, out of sight until the camera is there (OnUpdate brings them back).
    private void Respawn(Scene scene)
    {
        if (m_respawning >= 0.0f)
        {
            return; // already on the way back
        }

        CharacterComponentManager? characters = scene.GetSystem<CharacterComponentManager>();
        if ((characters == null) || !characters.Has(Entity))
        {
            return;
        }

        m_deaths += 1;
        m_velX = 0.0f;
        m_velZ = 0.0f;
        _ = scene.GetSystem<PrefabSpawnSystem>()?.Spawn(Poof, scene.GetWorldPosition(Entity));
        FindService<RunInput>()?.Rumble(0.8f, 0.5f, 0.3f); // the jolt of a fall or a hit
        characters.Edit(Entity).SetPosition(m_spawn);
        m_yaw = m_spawnYaw;
        scene.SetLocalRotation(Entity, Quaternion.FromAxisAngle(Float3.UnitY, m_yaw));
        ShowModel(scene, false);
        PlayAnim(0);
        m_respawning = m_respawnDelay;
        m_invulnerable = m_respawnDelay + m_graceTime;
        scene.GetSystem<BehaviorSystem>()?.Emit("PlayerDied", BehaviorValue.FromInt(m_deaths));
    }

    private void ShowModel(Scene scene, bool shown)
    {
        if (m_model.IsAssigned && (scene.IsActive(m_model) != shown))
        {
            scene.SetActive(m_model, shown);
        }
    }

    /// The spot nearest `at` (searched on a 0.4 m grid out to 0.8 m) where the ground reaches
    /// safeMargin past it on all four sides, level with the player's feet: false when there is
    /// none.
    private bool FindSafeSpot(Scene scene, Float3 at, out Float3 spot)
    {
        ReadOnlySpan<float> steps = [0.0f, -0.4f, 0.4f, -0.8f, 0.8f];
        float feet = at.Y - Feet;
        float best = 1000.0f;
        bool found = false;
        spot = at;

        for (int i = 0; i < steps.Length; i++)
        {
            for (int j = 0; j < steps.Length; j++)
            {
                float x = at.X + steps[i];
                float z = at.Z + steps[j];
                float distance = (steps[i] * steps[i]) + (steps[j] * steps[j]);
                if ((distance < best) && GroundAt(scene, x, z, feet)
                    && GroundAt(scene, x + m_safeMargin, z, feet)
                    && GroundAt(scene, x - m_safeMargin, z, feet)
                    && GroundAt(scene, x, z + m_safeMargin, feet)
                    && GroundAt(scene, x, z - m_safeMargin, feet))
                {
                    best = distance;
                    spot = new Float3(x, at.Y, z);
                    found = true;
                }
            }
        }

        return found;
    }

    /// Flat ground under (x, z) level with the player's feet. The islands' tops are flat and
    /// their edges rounded, so a probe on the bevel (a little lower) counts as the edge, not as
    /// ground.
    private static bool GroundAt(Scene scene, float x, float z, float feet)
    {
        PhysicsSceneSystem? physics = scene.GetSystem<PhysicsSceneSystem>();
        if (physics == null)
        {
            return false;
        }

        PhysicsHit hit = physics.RayCast(new Float3(x, feet + 0.6f, z),
            new Float3(0.0f, -1.0f, 0.0f), 1.2f);
        return hit.Hit && (MathF.Abs(hit.Position.Y - feet) < 0.08f);
    }

    private void Dusts(Scene scene)
    {
        Float3 at = scene.GetWorldPosition(Entity);
        _ = scene.GetSystem<PrefabSpawnSystem>()?.Spawn(Dust,
            new Float3(at.X, at.Y - (Feet - 0.05f), at.Z));
    }

    private void Shake(float strength)
    {
        if (m_camera.IsAssigned)
        {
            Send(m_camera, "Shake", BehaviorValue.FromFloat(strength));
        }
    }

    private void PlayAnim(int which)
    {
        Scene? scene = Scene;
        if ((which == m_anim) || !m_model.IsAssigned || (scene == null))
        {
            return;
        }

        m_anim = which;
        Guid clip = (which == 1) ? RunClip : ((which == 2) ? JumpClip : IdleClip);
        SkeletalAnimationComponentManager? animators =
            scene.GetSystem<SkeletalAnimationComponentManager>();
        animators?.SetClip(m_model, clip);
        animators?.Play(m_model);
    }

    private static float Approach(float value, float target, float step)
    {
        if (value < target)
        {
            return ((value + step) > target) ? target : (value + step);
        }

        return ((value - step) < target) ? target : (value - step);
    }

    /// Turns an angle toward another the short way round, by at most `step`.
    private static float TurnToward(float from, float to, float step)
    {
        float delta = to - from;
        while (delta > MathF.PI)
        {
            delta -= 2.0f * MathF.PI;
        }

        while (delta < -MathF.PI)
        {
            delta += 2.0f * MathF.PI;
        }

        return (MathF.Abs(delta) <= step) ? to : (from + ((delta > 0.0f) ? step : -step));
    }
}
