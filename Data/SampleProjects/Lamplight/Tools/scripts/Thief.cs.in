using System;
using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Animation;
using Diligent.Engine.GUI;
using Diligent.Engine.Input;
using Diligent.Engine.Physics;
using Diligent.GUI;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using static Diligent.Core.Math;

/// Thief: the player. Moves on the floor relative to where the camera looks (up on the stick is
/// away from the camera, whichever quarter it has turned to), at a sneak (crouched), a walk or a
/// run, and turns to face where it goes. The character controller keeps it on the floor and out of
/// the walls; the model's graph (graph.py) follows by Speed and Crouched. Caught (Guard), it goes
/// back to the last checkpoint. Throw lobs a pebble ahead (Pebble), to draw a guard away.
public sealed class Thief : EntityBehavior
{
    private const float Pi = 3.14159265f;

    /// The camera whose facing makes forward.
    private EntityHandle m_camera = EntityHandle.Invalid;

    /// Sneaking speed (m/s): crouched, silent.
    private float m_sneakSpeed = 1.0f;

    /// Walking speed (m/s).
    private float m_walkSpeed = 1.6f;

    /// Running speed (m/s): loud.
    private float m_runSpeed = 4.5f;

    /// How fast the body turns toward where it goes.
    private float m_turnRate = 10.0f;

    /// The pebble thrown (Prefabs/Pebble).
    private Guid m_pebble;

    /// How fast a pebble leaves the hand (m/s).
    private float m_throwSpeed = 7.0f;

    /// Seconds between throws.
    private float m_throwEvery = 0.8f;

    private float m_yaw;

    private EntityHandle m_figure = EntityHandle.Invalid;

    /// Where a catch sends the thief back.
    private Float3 m_checkpoint = new Float3(0.0f, 0.0f, 0.0f);

    private float m_sinceThrow = 99.0f;

    public Thief()
    {
        Properties.Bind("camera", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_camera), value => m_camera = value.AsEntity());
        Properties.Bind("sneakSpeed", () => m_sneakSpeed, v => m_sneakSpeed = v);
        Properties.Bind("walkSpeed", () => m_walkSpeed, v => m_walkSpeed = v);
        Properties.Bind("runSpeed", () => m_runSpeed, v => m_runSpeed = v);
        Properties.Bind("turnRate", () => m_turnRate, v => m_turnRate = v);
        Properties.Bind("pebble", BehaviorValueKind.Asset,
            () => BehaviorValue.FromAsset(m_pebble), value => m_pebble = value.AsAsset());
        Properties.Bind("throwSpeed", () => m_throwSpeed, v => m_throwSpeed = v);
        Properties.Bind("throwEvery", () => m_throwEvery, v => m_throwEvery = v);

        Messages.Subscribe("Caught", _ => Caught());
        Messages.Subscribe("Checkpoint", value => Checkpoint(value.AsFloat3()));
        Messages.Subscribe("Picking", value => Picking(value.AsFloat3()));
    }

    /// The model's skinned mesh, which carries the graph: Thief (the instance) / ThiefRig / Thief.
    private EntityHandle Figure()
    {
        Scene? scene = Scene;
        if (!m_figure.IsAssigned && (scene != null))
        {
            EntityHandle model = scene.FindChildByName(Entity, "Thief");
            EntityHandle rig = model.IsAssigned ? scene.FindChildByName(model, "ThiefRig")
                : EntityHandle.Invalid;
            m_figure = rig.IsAssigned ? scene.FindChildByName(rig, "Thief") : EntityHandle.Invalid;
        }

        return m_figure;
    }

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene != null)
        {
            m_checkpoint = scene.GetWorldPosition(Entity);
        }
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        CharacterComponentManager? characters = scene?.GetSystem<CharacterComponentManager>();
        RunInput? input = FindService<RunInput>();
        if ((scene == null) || (characters == null) || (input == null) || !characters.Has(Entity))
        {
            return;
        }

        ref CharacterComponent body = ref characters.Get(Entity);
        bool crouched = input.IsDown("Sneak");
        m_sinceThrow += deltaTime;
        if (input.WasPressed("Throw") && (m_sinceThrow >= m_throwEvery))
        {
            m_sinceThrow = 0.0f;
            ThrowPebble(scene);
        }

        Animate(scene, body.Velocity, crouched);

        Float2 stick = input.Value2D("Move");
        float amount = Sqrt((stick.X * stick.X) + (stick.Y * stick.Y));
        if ((amount < 0.05f) || !m_camera.IsAssigned)
        {
            body.Move(0.0f, 0.0f);
            return;
        }

        if (amount > 1.0f)
        {
            stick = new Float2(stick.X / amount, stick.Y / amount);
        }

        // The camera's facing along the floor: forward, and right of it.
        Float3 look = RotateVector(scene.GetWorldRotation(m_camera), new Float3(0.0f, 0.0f, -1.0f));
        float flat = Sqrt((look.X * look.X) + (look.Z * look.Z));
        if (flat < 0.0001f)
        {
            return;
        }

        Float3 forward = new Float3(look.X / flat, 0.0f, look.Z / flat);
        Float3 right = new Float3(-forward.Z, 0.0f, forward.X);
        float speed = crouched ? m_sneakSpeed : (input.IsDown("Run") ? m_runSpeed : m_walkSpeed);
        float vx = ((forward.X * stick.Y) + (right.X * stick.X)) * speed;
        float vz = ((forward.Z * stick.Y) + (right.Z * stick.X)) * speed;
        body.Move(vx, vz);

        // Face where it goes (the model faces +Z), turning the short way round.
        float want = Atan2(vx, vz);
        float delta = want - m_yaw;
        while (delta > Pi)
        {
            delta -= 2.0f * Pi;
        }

        while (delta < -Pi)
        {
            delta += 2.0f * Pi;
        }

        m_yaw += delta * Clamp(m_turnRate * deltaTime, 0.0f, 1.0f);
        scene.SetLocalRotation(Entity, FromYawPitchRoll(m_yaw, 0.0f, 0.0f));
    }

    /// Caught by a guard (Guard): back to the last checkpoint.
    private void Caught()
    {
        CharacterComponentManager? characters = Scene?.GetSystem<CharacterComponentManager>();
        if ((characters != null) && characters.Has(Entity))
        {
            characters.Get(Entity).SetPosition(m_checkpoint);
        }
    }

    /// A checkpoint reached: a catch now sends the thief back here, and the HUD says so.
    private void Checkpoint(Float3 at)
    {
        m_checkpoint = at;
        if (FindService<RunGui>()?.Find("hud-note") is Label note)
        {
            note.Text = "Checkpoint";
            _ = note.Animate("opacity", "0", 2.5f, "ease").From("1");
        }
    }

    /// A door's lock being picked (Door): face it and stand still, the hand on it.
    private void Picking(Float3 at)
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        Float3 p = scene.GetWorldPosition(Entity);
        m_yaw = Atan2(at.X - p.X, at.Z - p.Z);
        scene.SetLocalRotation(Entity, FromYawPitchRoll(m_yaw, 0.0f, 0.0f));
    }

    /// A pebble from the hand, ahead and up, the way the thief faces.
    private void ThrowPebble(Scene scene)
    {
        if (m_pebble == Guid.Empty)
        {
            return;
        }

        Float3 p = scene.GetWorldPosition(Entity);
        Float3 ahead = new Float3(Sin(m_yaw), 0.0f, Cos(m_yaw)); // the model faces +Z
        EntityHandle stone = scene.GetSystem<PrefabSpawnSystem>()?.Spawn(m_pebble,
            new Float3(p.X + (ahead.X * 0.4f), p.Y + 0.5f, p.Z + (ahead.Z * 0.4f)))
            ?? EntityHandle.Invalid;
        if (!stone.IsAssigned)
        {
            return;
        }

        // An impulse is the mass times the change in speed: up at about 35 degrees. The pebble's
        // prefab carries a rigid body.
        RigidBodyComponentManager? bodies = scene.GetSystem<RigidBodyComponentManager>();
        float mass = ((bodies != null) && bodies.Has(stone)) ? bodies.Get(stone).Mass : 0.0f;
        if (mass <= 0.0f)
        {
            mass = 1.0f;
        }

        float v = m_throwSpeed * mass;
        scene.GetSystem<PhysicsSceneSystem>()?.ApplyImpulse(stone,
            new Float3(ahead.X * v * 0.82f, v * 0.57f, ahead.Z * v * 0.82f));
    }

    /// The graph by what the body did: its speed along the floor (so a thief pressed against a
    /// wall stands rather than runs on the spot), and crouched while sneaking.
    private void Animate(Scene scene, Float3 v, bool crouched)
    {
        EntityHandle figure = Figure();
        AnimationGraphComponentManager? graphs = scene.GetSystem<AnimationGraphComponentManager>();
        if (!figure.IsAssigned || (graphs == null))
        {
            return;
        }

        graphs.SetFloat(figure, "Speed", Sqrt((v.X * v.X) + (v.Z * v.Z)));
        graphs.SetBool(figure, "Crouched", crouched);
    }
}
