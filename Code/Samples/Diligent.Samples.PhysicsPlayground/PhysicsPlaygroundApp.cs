using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Engine.DefaultApp;
using Diligent.Engine.GUI;
using Diligent.Engine.Physics;
using Diligent.Engine.Render;
using Diligent.Graphics;
using Diligent.GUI.Resources;
using Diligent.Physics;
using Diligent.Physics.Resource;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Samples.Common;
using Diligent.Scenes;
using Diligent.Shell;
using Imgui;
using PhysicsJolt;
using static Diligent.Core.Math;

namespace Diligent.Samples.PhysicsPlayground;

/// The physics stack with a scene on top of it: a crate wall, a cooked ramp and boulder, a
/// kinematic sweeper, a motorised hinge, a character, a trigger volume, and raycast shoving.
///
/// All three tiers of the engine GUI ride along on purpose (the HUD a canvas, the hero's
/// nameplate a billboard, the kiosk a world panel). The screen button is the proof that a click
/// the UI consumed does NOT also reach the world.
public sealed class PhysicsPlaygroundApp : DefaultApplication
{
    private const int CrateColumns = 5;
    private const int CrateRows = 4;

    private readonly List<EntityHandle> m_crates = [];

    private Scene? m_scene;
    private PhysicsSceneSystem? m_physics;

    private EntityHandle m_camera = EntityHandle.Invalid;
    private EntityHandle m_sweeper = EntityHandle.Invalid;
    private EntityHandle m_boulder = EntityHandle.Invalid;
    private EntityHandle m_hero = EntityHandle.Invalid;
    private EntityHandle m_hudEntity = EntityHandle.Invalid;
    private EntityHandle m_kioskEntity = EntityHandle.Invalid;

    private GuiDocument? m_hudDocument;
    private GuiDocument? m_kioskDocument;
    private GuiDocument? m_nameplateDocument;
    private bool m_hudBound;
    private bool m_kioskBound;
    private uint m_hudClicks;
    private uint m_kioskTaps;

    private CollisionShape? m_rampShape;
    private CollisionShape? m_boulderShape;

    private uint m_lastSurface;
    private bool m_haveSurface;

    /// The subsystem Imgui's part added, null without a graphics device. BORROWED.
    private ImguiSubsystem? m_overlay;

    private FlyCamera m_fly = new FlyCamera();
    private float m_sweepAngle;

    public override void Configure(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        // Input and UI come from the base. Registering them again would leave two instances
        // ticking the same scene.
        base.Configure(host);

        // Physics, its Jolt backend and Dear ImGui are plugins: this process's host enables them,
        // and each adds its own subsystem from what the app offers (physics its managers and the
        // scene's world, Dear ImGui the graphics device and data mount). The physics parts'
        // assemblies are named by nothing before this, so their parts are registered first (see
        // PluginRegistry).
        RuntimeHelpers.RunModuleConstructor(typeof(PhysicsEnginePart).Module.ModuleHandle);
        RuntimeHelpers.RunModuleConstructor(typeof(PhysicsJoltEnginePart).Module.ModuleHandle);
        PluginHost? plugins = CreatePluginHost(HostRole.Player);
        if (plugins != null)
        {
            _ = plugins.AddRegistered();
            plugins.Load(["physics_jolt", "physics", "imgui"], new PluginLoadReport());
        }

        m_overlay = host.Subsystems.GetSubsystem<ImguiSubsystem>();
    }

    public override void OnLaunch(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.OnLaunch(host);

        m_scene = PrimaryScenes.CreateScene("playground");
        m_physics = m_scene.GetSystem<PhysicsSceneSystem>();
        if (m_physics != null)
        {
            // The wireframes ARE this sample's rendering.
            m_physics.PhysicsSettings.DebugDraw = true;
        }

        m_camera = m_scene.CreateEntity("camera");
        _ = m_scene.GetSystem<CameraComponentManager>()?.Add(m_camera);

        m_fly.Position = new Float3(8.0f, 6.0f, 14.0f);
        m_fly.Yaw = 0.5f;
        m_fly.Pitch = -0.3f;
        m_fly.MoveSpeed = 10.0f;
        m_fly.FastSpeed = 30.0f;

        BuildWorld();
        m_scene.Start();
        m_scene.SetSimulationEnabled(true);

        Console.WriteLine(
            "PhysicsPlayground: WASD and the right button to fly, left button to");
        Console.WriteLine("shove, R to respawn, arrows and Space to drive the character.");
    }

    public override void OnUpdate(IApplicationHost host, float deltaTime)
    {
        ArgumentNullException.ThrowIfNull(host);

        base.OnUpdate(host, deltaTime);

        IInputManager? input = host.Shell?.Input;
        if (input != null)
        {
            m_fly.Update(input.Keyboard, input.Mouse, deltaTime);
        }

        PushCameraToEntity();

        if ((input == null) || (m_scene == null))
        {
            return;
        }

        if (input.Keyboard.IsKeyPressed(KeyCode.Escape))
        {
            host.RequestExit(0);
        }

        if (input.Keyboard.IsKeyPressed(KeyCode.R))
        {
            RespawnStack();
        }

        DriveCharacter(input);
        BindHudButton();
        BindKioskButton();
        ShoveUnderCursor(host, input);
        ReportTriggers();

        if (m_overlay != null)
        {
            m_overlay.NewFrame(input, deltaTime);
            DrawHud(host);
        }

        AdvanceSweeper(host, deltaTime);
    }

    public override void OnRenderWindow(IApplicationHost host, ref FrameContext frame)
    {
        if ((m_scene != null) && (frame.Height > 0))
        {
            CameraComponentManager? cameras = m_scene.GetSystem<CameraComponentManager>();
            if (cameras != null)
            {
                ref CameraComponent camera = ref cameras.Edit(m_camera);
                if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref camera))
                {
                    camera.Aspect = (float)frame.Width / frame.Height;
                }
            }
        }

        // The scene and the window overlays, the panel among them, before the screenshot copy.
        RenderFrame(host, ref frame);
        FinishFrame(host, ref frame);
    }

    // ---- the world ----

    private void BuildWorld()
    {
        RigidBodyComponentManager? bodies = m_scene!.GetSystem<RigidBodyComponentManager>();
        if (bodies == null)
        {
            return;
        }

        // An infinite plane rather than a slab, so a crate that flies off the stack still lands
        // on something.
        {
            EntityHandle entity = m_scene.CreateEntity("ground");
            ref RigidBodyComponent body = ref bodies.Add(entity);
            body.Motion = MotionKind.Static;
            body.Layer = PhysicsLayer.Static;
            body.Shape = ShapeKind.Plane;
            body.PlaneHalfExtent = 200.0f;
        }

        m_rampShape = CookedShapes.Ramp();
        if (m_rampShape != null)
        {
            EntityHandle entity = m_scene.CreateEntity("ramp");
            ref RigidBodyComponent body = ref bodies.Add(entity);
            body.Motion = MotionKind.Static;
            body.Layer = PhysicsLayer.Static;
            body.Shape = ShapeKind.Cooked;
            body.CollisionShape.SetDirect(m_rampShape);
        }

        m_boulderShape = CookedShapes.Boulder();
        if (m_boulderShape != null)
        {
            m_boulder = m_scene.CreateEntity("boulder");
            m_scene.SetLocalPosition(m_boulder, new Float3(14.0f, 8.0f, 0.0f));
            ref RigidBodyComponent body = ref bodies.Add(m_boulder);

            // A HULL may move; a triangle mesh may not.
            body.Shape = ShapeKind.Cooked;
            body.CollisionShape.SetDirect(m_boulderShape);
            body.Friction = 0.4f;
        }

        for (int row = 0; row < CrateRows; ++row)
        {
            for (int column = 0; column < CrateColumns; ++column)
            {
                EntityHandle entity = m_scene.CreateEntity("crate");
                m_scene.SetLocalPosition(entity, CratePosition(row, column));
                ref RigidBodyComponent body = ref bodies.Add(entity);
                body.HalfExtents = new Float3(0.5f, 0.5f, 0.5f);
                body.Friction = 0.6f;
                m_crates.Add(entity);
            }
        }

        BuildHero();
        BuildKiosk();
        BuildSpinner(bodies);
        BuildHud();

        // A kinematic sweeper the update drives in a circle, which is what shows that a
        // kinematic body pushes dynamic ones without being pushed back.
        {
            m_sweeper = m_scene.CreateEntity("sweeper");
            m_scene.SetLocalPosition(m_sweeper, new Float3(6.0f, 0.75f, 0.0f));
            ref RigidBodyComponent body = ref bodies.Add(m_sweeper);
            body.Motion = MotionKind.Kinematic;
            body.Layer = PhysicsLayer.Kinematic;
            body.HalfExtents = new Float3(0.4f, 0.75f, 0.4f);
        }

        {
            EntityHandle entity = m_scene.CreateEntity("trigger");
            m_scene.SetLocalPosition(entity, new Float3(0.0f, 6.0f, 0.0f));
            ref RigidBodyComponent body = ref bodies.Add(entity);
            body.Motion = MotionKind.Kinematic;
            body.IsTrigger = true;
            body.HalfExtents = new Float3(2.0f, 1.0f, 2.0f);
        }
    }

    private static Float3 CratePosition(int row, int column) =>
        new Float3((column - 2) * 1.05f, 0.5f + (row * 1.05f), 0.0f);

    private void BuildHero()
    {
        m_hero = m_scene!.CreateEntity("hero");
        m_scene.SetLocalPosition(m_hero, new Float3(-6.0f, 0.9f, 4.0f));

        CharacterComponentManager? characters =
            m_scene.GetSystem<CharacterComponentManager>();
        if (characters != null)
        {
            // A crate is about a tonne at Jolt's default density, so the default strength
            // barely nudges one. The shove has to read on screen.
            characters.Add(m_hero).MaxStrength = 6000.0f;
        }

        m_nameplateDocument = new GuiDocument
        {
            Markup = PlaygroundMarkup.Nameplate,
        };

        GuiBillboardComponentManager? billboards =
            m_scene.GetSystem<GuiBillboardComponentManager>();
        if (billboards != null)
        {
            ref GuiBillboardComponent plate = ref billboards.Add(m_hero);
            plate.Document.SetDirect(m_nameplateDocument);

            // Above the capsule.
            plate.Offset = new Float3(0.0f, 1.4f, 0.0f);
            plate.ScaleMode = GuiBillboardScale.Distance;
            plate.ReferenceDistance = 12.0f;
        }
    }

    private void BuildKiosk()
    {
        EntityHandle entity = m_scene!.CreateEntity("kiosk");
        m_scene.SetLocalPosition(entity, new Float3(4.0f, 1.6f, -6.0f));

        m_kioskDocument = new GuiDocument
        {
            Markup = PlaygroundMarkup.Kiosk,
        };

        GuiWorldPanelComponentManager? panels =
            m_scene.GetSystem<GuiWorldPanelComponentManager>();
        if (panels != null)
        {
            ref GuiWorldPanelComponent panel = ref panels.Add(entity);
            panel.Document.SetDirect(m_kioskDocument);
            panel.SizeMeters = new Float2(1.6f, 1.0f);
            panel.PixelsPerMeter = 220.0f;
            m_kioskEntity = entity;
        }
    }

    /// A blade on a motorised hinge, welded to the world: walk the character into it to be
    /// batted away.
    private void BuildSpinner(RigidBodyComponentManager bodies)
    {
        EntityHandle entity = m_scene!.CreateEntity("spinner");
        m_scene.SetLocalPosition(entity, new Float3(-6.0f, 1.0f, -4.0f));

        bodies.Add(entity).HalfExtents = new Float3(2.0f, 0.1f, 0.1f);

        JointComponentManager? joints = m_scene.GetSystem<JointComponentManager>();
        if (joints != null)
        {
            ref JointComponent joint = ref joints.Add(entity);
            joint.Kind = JointKind.Hinge;
            joint.LocalAxis = new Float3(0.0f, 1.0f, 0.0f);
            joint.MotorEnabled = true;
            joint.MotorTargetVelocity = 2.0f;
        }
    }

    private void BuildHud()
    {
        m_hudDocument = new GuiDocument
        {
            Markup = PlaygroundMarkup.Hud,
        };

        EntityHandle entity = m_scene!.CreateEntity("hud");
        GuiCanvasComponentManager? canvases = m_scene.GetSystem<GuiCanvasComponentManager>();
        if (canvases != null)
        {
            canvases.Add(entity).Document.SetDirect(m_hudDocument);
            m_hudEntity = entity;
        }
    }

    // ---- the update ----

    /// The arrow keys drive the character along WORLD axes rather than the camera's, so the fly
    /// camera can be looking anywhere while it walks.
    private void DriveCharacter(IInputManager input)
    {
        CharacterComponentManager? characters =
            m_scene!.GetSystem<CharacterComponentManager>();
        if (characters == null)
        {
            return;
        }

        ref CharacterComponent hero = ref characters.Edit(m_hero);
        if (System.Runtime.CompilerServices.Unsafe.IsNullRef(ref hero))
        {
            return;
        }

        const float Speed = 4.0f;
        Float3 move = new Float3(0.0f, 0.0f, 0.0f);
        if (input.Keyboard.IsKeyDown(KeyCode.Right))
        {
            move.X += Speed;
        }

        if (input.Keyboard.IsKeyDown(KeyCode.Left))
        {
            move.X -= Speed;
        }

        if (input.Keyboard.IsKeyDown(KeyCode.Up))
        {
            move.Z -= Speed;
        }

        if (input.Keyboard.IsKeyDown(KeyCode.Down))
        {
            move.Z += Speed;
        }

        hero.MoveVelocity = move;
        if (input.Keyboard.IsKeyPressed(KeyCode.Space))
        {
            hero.JumpSpeed = 6.0f;
        }
    }

    /// Bound from the update rather than at build time: the tree does not exist until the GUI
    /// subsystem has built the document.
    private void BindHudButton()
    {
        if (m_hudBound || (m_scene == null))
        {
            return;
        }

        GuiCanvasComponentManager? canvases = m_scene.GetSystem<GuiCanvasComponentManager>();
        if (canvases == null)
        {
            return;
        }

        ref readonly GuiCanvasComponent canvas = ref canvases.Get(m_hudEntity);
        if (System.Runtime.CompilerServices.Unsafe.IsNullRef(in canvas)
            || (canvas.Root == null))
        {
            return;
        }

        if (canvas.Root.FindElement("hud-btn") is not Diligent.GUI.Button button)
        {
            return;
        }

        button.SetOnClick(() =>
        {
            ++m_hudClicks;
            button.Text = $"Clicks: {m_hudClicks}";
            Console.WriteLine("PhysicsPlayground: HUD button clicked.");
        });
        m_hudBound = true;
    }

    private void BindKioskButton()
    {
        if (m_kioskBound || (m_scene == null))
        {
            return;
        }

        GuiWorldPanelComponentManager? panels =
            m_scene.GetSystem<GuiWorldPanelComponentManager>();
        if (panels == null)
        {
            return;
        }

        ref readonly GuiWorldPanelComponent panel = ref panels.Get(m_kioskEntity);
        if (System.Runtime.CompilerServices.Unsafe.IsNullRef(in panel)
            || (panel.Root == null))
        {
            return;
        }

        if (panel.Root.FindElement("kiosk-btn") is not Diligent.GUI.Button button)
        {
            return;
        }

        button.SetOnClick(() =>
        {
            ++m_kioskTaps;
            button.Text = $"Taps: {m_kioskTaps}";
            Console.WriteLine("PhysicsPlayground: kiosk panel tapped.");
        });
        m_kioskBound = true;
    }

    private void ShoveUnderCursor(IApplicationHost host, IInputManager input)
    {
        // A click the GUI took never reaches the world. That gate IS what the HUD button is
        // there to demonstrate.
        GuiSubsystem? gameGui = host.Subsystems.GetSubsystem<GuiSubsystem>();
        if ((gameGui != null) && gameGui.PointerOverGui)
        {
            return;
        }

        if (!input.Mouse.IsButtonPressed(MouseButton.Left) || (m_physics?.World == null))
        {
            return;
        }

        Float3 direction = ShoveDirection(host, input);
        if (!m_physics.World.RayCast(m_fly.Position, direction, 200.0f, out RayHit hit))
        {
            return;
        }

        // A crate is about a tonne, so the impulse has to be in the thousands. A few hundred
        // only WAKES the body, which reads as a highlight rather than a shove.
        m_physics.World.AddImpulse(hit.Body, new Float3(direction.X * 4000.0f,
            (direction.Y * 4000.0f) + 1400.0f, direction.Z * 4000.0f));
        m_lastSurface = hit.Surface;
        m_haveSurface = true;
    }

    /// Through the CURSOR while it is free, and along the camera forward while looking captures
    /// the mouse: the same convention the kiosk panel's pointer uses, so aiming means the same
    /// thing in both.
    private Float3 ShoveDirection(IApplicationHost host, IInputManager input)
    {
        bool captured = m_fly.MouseCaptured || input.Mouse.IsButtonDown(MouseButton.Right);
        IWindow? window = host.Shell?.MainWindow;
        if (captured || (window == null) || (window.Width <= 0) || (window.Height <= 0))
        {
            return m_fly.Forward;
        }

        float fovY = 1.04719755f;
        CameraComponentManager? cameras = m_scene!.GetSystem<CameraComponentManager>();
        if (cameras != null)
        {
            ref readonly CameraComponent camera = ref cameras.Get(m_camera);
            if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(in camera))
            {
                fovY = camera.FovYRadians;
            }
        }

        float width = window.Width;
        float height = window.Height;
        float ndcX = ((input.Mouse.X / width) * 2.0f) - 1.0f;
        float ndcY = 1.0f - ((input.Mouse.Y / height) * 2.0f);
        float tanHalfY = MathF.Tan(fovY * 0.5f);
        float tanHalfX = tanHalfY * (width / height);

        return Normalized(m_fly.Forward + (m_fly.Right * (ndcX * tanHalfX))
            + (m_fly.Up * (ndcY * tanHalfY)));
    }

    private void ReportTriggers()
    {
        if (m_physics == null)
        {
            return;
        }

        foreach (ContactEvent contactEvent in m_physics.Events)
        {
            if (contactEvent.Kind == ContactKind.TriggerEnter)
            {
                Console.WriteLine("PhysicsPlayground: trigger entered!");
            }
        }
    }

    private void RespawnStack()
    {
        if (m_physics?.World == null)
        {
            return;
        }

        RigidBodyComponentManager? bodies = m_scene!.GetSystem<RigidBodyComponentManager>();
        if (bodies == null)
        {
            return;
        }

        for (int i = 0; i < m_crates.Count; ++i)
        {
            ref RigidBodyComponent body = ref bodies.Edit(m_crates[i]);
            if (System.Runtime.CompilerServices.Unsafe.IsNullRef(ref body)
                || !body.Body.IsValid)
            {
                continue;
            }

            Float3 position = CratePosition(i / CrateColumns, i % CrateColumns);
            m_physics.World.SetBodyTransform(body.Body, position, Quaternion.Identity);
            m_physics.World.SetLinearVelocity(body.Body, new Float3(0, 0, 0));

            // Both interpolation ends, or the crate is drawn sliding from where it was.
            body.PrevPosition = position;
            body.CurrPosition = position;
            body.PrevRotation = Quaternion.Identity;
            body.CurrRotation = Quaternion.Identity;
        }
    }

    private void AdvanceSweeper(IApplicationHost host, float deltaTime)
    {
        m_sweepAngle += 0.6f * deltaTime * host.Subsystems.TimeScale;
        if (!m_sweeper.IsAssigned)
        {
            return;
        }

        m_scene!.SetLocalPosition(m_sweeper, new Float3(6.0f * MathF.Cos(m_sweepAngle), 0.75f,
            6.0f * MathF.Sin(m_sweepAngle)));
    }

    private void PushCameraToEntity()
    {
        if (m_scene == null)
        {
            return;
        }

        Transform transform = m_scene.GetLocalTransform(m_camera);
        transform.Position = m_fly.Position;
        transform.Rotation = m_fly.Rotation;
        m_scene.SetLocalTransform(m_camera, transform);
    }

    private void DrawHud(IApplicationHost host)
    {
        ImguiUi.SetNextWindowPos(10.0f, 10.0f);
        _ = ImguiUi.Begin("Physics");

        if (m_physics?.World != null)
        {
            ImguiUi.Text($"bodies: {m_physics.World.BodyCount}");

            Float3 gravity = m_physics.World.Gravity;
            if (ImguiUi.SliderFloat("gravity y", ref gravity.Y, -30.0f, 10.0f))
            {
                m_physics.World.SetGravity(gravity);
            }
        }

        float scale = host.Subsystems.TimeScale;
        if (ImguiUi.SliderFloat("time scale", ref scale, 0.0f, 2.0f))
        {
            host.Subsystems.TimeScale = scale;
        }

        if (m_haveSurface)
        {
            ImguiUi.Text($"last hit surface slot: {m_lastSurface}");
        }

        CharacterComponentManager? characters =
            m_scene!.GetSystem<CharacterComponentManager>();
        if (characters != null)
        {
            ref readonly CharacterComponent hero = ref characters.Get(m_hero);
            if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(in hero))
            {
                ImguiUi.Text($"character: {(hero.Grounded ? "grounded" : "airborne")}");
            }
        }

        ImguiUi.Text("left button shoves, R respawns, arrows and Space walk, Esc quits");
        ImguiUi.End();
    }
}
