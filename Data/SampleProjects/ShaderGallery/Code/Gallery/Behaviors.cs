using System;
using System.Globalization;
using Diligent.Behavior;
using Diligent.Core;
using Diligent.Engine.GUI;
using Diligent.Engine.Input;
using Diligent.GUI;
using Diligent.Scenes;

/// Gallery: the camera's behaviour, the lesson list beside the view, a free flight through the
/// hall, and a glide to a lesson when its row is clicked.
///
/// Fly with WASD or the left stick, Q and E (or the shoulders) to sink and rise, Shift (or
/// pressing the stick) to go faster; look with the mouse while its right button is held, or the
/// right stick. H (or Y) hides the list and the caption. A row glides the camera to that lesson's
/// viewpoint ("ViewNN"), looking at its exhibit ("LessonNN"), and shows what the lesson teaches
/// and its file in the caption at the foot of the view; flying by hand again leaves both alone.
///
/// PORTED FROM THE GALLERY'S ANGELSCRIPT, whose class was already an EntityBehavior: this engine
/// has no scripting, so the same class is C# that the editor builds and registers when the
/// project opens. Two things changed shape. The document it pushes is a TUNABLE the hall's camera
/// entity sets, where the script had its id substituted into the source before import; and the
/// GUI is reached through RunGui, the run's own, so two Game tabs cannot push onto one another's
/// screens.
///
/// THE ROWS ARE GENERATED from Tools/lessons.py, as the script was generated from the same table:
/// edit the table and re-run Tools/behaviors.py, not this file.
public sealed class Gallery : EntityBehavior
{
    private Guid m_document;
    private float m_speed = 4.0f;
    private float m_fastFactor = 3.0f;
    private float m_mouseLook = 0.15f;
    private float m_stickLook = 110.0f;
    private float m_glideTime = 1.2f;
    private float m_startYaw;
    private float m_startPitch = -8.0f;
    private float m_listYaw = 12.0f;

    private RunGui? m_gui;
    private RunInput? m_input;

    private float m_yaw;
    private float m_pitch;
    private bool m_gliding;
    private float m_glideT;
    private Float3 m_fromPos;
    private Float3 m_toPos;
    private float m_fromYaw;
    private float m_toYaw;
    private float m_fromPitch;
    private float m_toPitch;
    private bool m_panelShown = true;
    private bool m_captioned;

    public Gallery()
    {
        // Declared in the CONSTRUCTOR so the editor's inspector sees them: the describer makes the
        // class and asks it what it offers, and a binding made in OnStart would run in the game
        // but stay invisible to the inspector.
        Properties.Bind("document", BehaviorValueKind.Asset,
            () => BehaviorValue.FromAsset(m_document), v => m_document = v.AsAsset());
        Properties.Bind("speed", () => m_speed, v => m_speed = v);
        Properties.Bind("fastFactor", () => m_fastFactor, v => m_fastFactor = v);
        Properties.Bind("mouseLook", () => m_mouseLook, v => m_mouseLook = v);
        Properties.Bind("stickLook", () => m_stickLook, v => m_stickLook = v);
        Properties.Bind("glideTime", () => m_glideTime, v => m_glideTime = v);
        Properties.Bind("startYaw", () => m_startYaw, v => m_startYaw = v);
        Properties.Bind("startPitch", () => m_startPitch, v => m_startPitch = v);
        Properties.Bind("listYaw", () => m_listYaw, v => m_listYaw = v);
    }

    public override void OnStart()
    {
        m_yaw = m_startYaw;
        m_pitch = m_startPitch;
        m_gui = FindService<RunGui>();
        m_input = FindService<RunInput>();

        // The lesson list on the GUI's screen stack, over the hall (its document says it blocks
        // none of the hall's input).
        if (m_document != Guid.Empty)
        {
            _ = m_gui?.Screens?.PushDocument(m_document.ToString("B"));
        }

        Show("gallery-caption", false); // until a lesson is picked

        RunGui? gui = m_gui;
        if (gui != null)
        {
            Row(gui, "lesson-1", 1, "Unlit Colour", "The smallest shader: a properties block and Surface().", "Sources/Shaders/01_UnlitColour.hlsl");
            Row(gui, "lesson-2", 2, "Textured", "A texture and its sampler, the uv, the vertex colour; lit by the scene.", "Sources/Shaders/02_Textured.hlsl");
            Row(gui, "lesson-3", 3, "Lava", "Time() makes it move; emission makes it glow.", "Sources/Shaders/03_Lava.hlsl");
            Row(gui, "lesson-4", 4, "Hologram", "viewDir makes a fresnel rim, screenPos scanlines; alpha on a blended material.", "Sources/Shaders/04_Hologram.hlsl");
            Row(gui, "lesson-5", 5, "Triplanar Rock", "Mapped by world position, no uv; a normal map turned into tangent space.", "Sources/Shaders/05_TriplanarRock.hlsl");
            Row(gui, "lesson-6", 6, "Dissolve", "alpha on a masked material cuts holes, in the shadow too; a burning edge.", "Sources/Shaders/06_Dissolve.hlsl");
            Row(gui, "lesson-7", 7, "Waves", "Vertex() moves the vertices into waves; the shadow and the light follow.", "Sources/Shaders/07_Waves.hlsl");
            Row(gui, "lesson-8", 8, "Wind", "Vertex() by localPosition: the hoist stays on the pole, the fly end flaps.", "Sources/Shaders/08_Wind.hlsl");
            Row(gui, "lesson-9", 9, "Built-in PBR", "The engine's own material written as a surface: the reference to start from.", "Sources/Shaders/09_BuiltInPbr.hlsl");
            Row(gui, "lesson-10", 10, "Toon", "Both stages written out: the light in bands, a shadow colour, a rim.", "Sources/Shaders/10_Toon.hlsl");
            Row(gui, "lesson-11", 11, "Custom Lighting", "Walking the lights itself (LightsAt, LightAt, ShadowOf): half-Lambert and Blinn-Phong.", "Sources/Shaders/11_CustomLighting.hlsl");
        }

        Place(WorldPosition());
    }

    // System.Math IS QUALIFIED throughout: the engine has its own Math (geometry helpers), so a
    // game that uses both has to say which, and an unqualified Abs or Clamp will not compile.
    public override void OnUpdate(float deltaTime)
    {
        if (m_input == null)
        {
            return;
        }

        if (m_input.WasPressed("TogglePanel"))
        {
            m_panelShown = !m_panelShown;
            Show("gallery-panel", m_panelShown);
            Show("gallery-caption", m_panelShown && m_captioned);
        }

        // Looking: the mouse while its right button is held, or the right stick.
        Float2 look = new Float2(0.0f, 0.0f);
        if (m_input.IsDown("LookHold"))
        {
            Float2 moved = m_input.Value2D("Look");
            look = new Float2(-moved.X * m_mouseLook, -moved.Y * m_mouseLook);
        }

        Float2 stick = m_input.Value2D("LookStick");
        look = new Float2(look.X - (stick.X * m_stickLook * deltaTime),
            look.Y + (stick.Y * m_stickLook * deltaTime));

        // Flying: along where the camera looks, and straight up or down.
        Float2 move = m_input.Value2D("Move");
        float rise = (m_input.IsDown("Rise") ? 1.0f : 0.0f)
            - (m_input.IsDown("Sink") ? 1.0f : 0.0f);
        bool manual = (System.Math.Abs(look.X) + System.Math.Abs(look.Y) + System.Math.Abs(move.X) + System.Math.Abs(move.Y)
            + System.Math.Abs(rise)) > 0.0001f;

        if (m_gliding && !manual)
        {
            m_glideT += deltaTime / m_glideTime;
            float k = SmoothGlide(m_glideT);
            Float3 at = new Float3(m_fromPos.X + ((m_toPos.X - m_fromPos.X) * k),
                m_fromPos.Y + ((m_toPos.Y - m_fromPos.Y) * k),
                m_fromPos.Z + ((m_toPos.Z - m_fromPos.Z) * k));
            m_yaw = m_fromYaw + ((m_toYaw - m_fromYaw) * k);
            m_pitch = m_fromPitch + ((m_toPitch - m_fromPitch) * k);
            m_gliding = m_glideT < 1.0f;
            Place(at);
            return;
        }

        m_gliding = false; // a hand on the controls takes over from a glide

        m_yaw += look.X;
        m_pitch = System.Math.Clamp(m_pitch + look.Y, -85.0f, 85.0f);
        float fast = m_input.IsDown("Fast") ? m_fastFactor : 1.0f;
        float yaw = Radians(m_yaw);
        float pitch = Radians(m_pitch);

        // Forward from yaw and pitch (yaw 0 looks down -Z); right is level.
        Float3 forward = new Float3(-MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch),
            -MathF.Cos(yaw) * MathF.Cos(pitch));
        Float3 right = new Float3(MathF.Cos(yaw), 0.0f, -MathF.Sin(yaw));
        float step = m_speed * fast * deltaTime;
        Float3 p = WorldPosition();
        Place(new Float3(p.X + (((forward.X * move.Y) + (right.X * move.X)) * step),
            p.Y + (((forward.Y * move.Y) + rise) * step),
            p.Z + (((forward.Z * move.Y) + (right.Z * move.X)) * step)));
    }

    /// Smooth start and stop for the glide: 0 to 1 over t in 0 to 1.
    private static float SmoothGlide(float t)
    {
        t = System.Math.Clamp(t, 0.0f, 1.0f);
        return t * t * (3.0f - (2.0f * t));
    }

    private static float Radians(float degrees) => degrees * (MathF.PI / 180.0f);

    private static float Degrees(float radians) => radians * (180.0f / MathF.PI);

    /// One lesson's row: clicking it glides to that lesson.
    private void Row(RunGui gui, string id, int n, string title, string summary, string file)
    {
        Node? row = gui.Find(id);
        _ = row?.AddEventListener(EventType.MouseClick, _ => ShowLesson(n, title, summary, file));
    }

    private void Show(string id, bool visible)
    {
        Node? node = m_gui?.Find(id);
        if (node != null)
        {
            node.Visible = visible;
        }
    }

    private void SetText(string id, string text)
    {
        if (m_gui?.Find(id) is Label label)
        {
            label.Text = text;
        }
    }

    /// Glides to lesson `n`: its viewpoint ("ViewNN"), looking at its exhibit ("LessonNN").
    private void ShowLesson(int n, string title, string summary, string file)
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        string id = n.ToString("00", CultureInfo.InvariantCulture);
        EntityHandle view = scene.FindEntityByName("View" + id);
        EntityHandle exhibit = scene.FindEntityByName("Lesson" + id);

        SetText("gallery-title", n.ToString(CultureInfo.InvariantCulture) + ". " + title);
        SetText("gallery-about", summary);
        SetText("gallery-file", file);
        m_captioned = true;
        Show("gallery-caption", m_panelShown);

        if (!view.IsAssigned || !exhibit.IsAssigned)
        {
            return;
        }

        m_fromPos = WorldPosition();
        m_toPos = scene.GetWorldPosition(view);
        Float3 target = scene.GetWorldPosition(exhibit);
        Float3 dir = new Float3(target.X - m_toPos.X, target.Y - m_toPos.Y, target.Z - m_toPos.Z);
        float length = MathF.Sqrt((dir.X * dir.X) + (dir.Y * dir.Y) + (dir.Z * dir.Z));
        if (length < 0.0001f)
        {
            return;
        }

        m_fromYaw = m_yaw;
        m_fromPitch = m_pitch;

        // Turned a little left while the list covers the left of the screen, so the lesson sits
        // in the middle of what is left.
        m_toYaw = Degrees(MathF.Atan2(-dir.X, -dir.Z)) + (m_panelShown ? m_listYaw : 0.0f);
        m_toPitch = Degrees(MathF.Asin(dir.Y / length));

        // The short way round.
        while ((m_toYaw - m_fromYaw) > 180.0f)
        {
            m_toYaw -= 360.0f;
        }

        while ((m_toYaw - m_fromYaw) < -180.0f)
        {
            m_toYaw += 360.0f;
        }

        m_glideT = 0.0f;
        m_gliding = true;
    }

    private Float3 WorldPosition() =>
        (Scene != null) ? Scene.GetWorldPosition(Entity) : new Float3(0.0f, 0.0f, 0.0f);

    private void Place(Float3 at)
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        Transform transform = scene.GetLocalTransform(Entity);
        transform.Position = at;
        // FromYawPitchRoll is on the engine's Math, not on Quaternion (which carries FromAxisAngle),
        // and Math has to be qualified because System.Math is in scope too.
        transform.Rotation = Diligent.Core.Math.FromYawPitchRoll(Radians(m_yaw), Radians(m_pitch),
            0.0f);
        scene.SetLocalTransform(Entity, transform);
    }
}
