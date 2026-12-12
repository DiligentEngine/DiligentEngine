using Diligent.Core;
using Diligent.Shell;

using static Diligent.Core.Math;
using static Diligent.Core.Quaternion;

namespace Diligent.Editor.Camera;

/// The scene page's fly camera, one per page: a position with yaw and pitch, so the horizon stays
/// level. Right mouse, or Tab captured, flies with WASD and QE, Shift fast; Alt with the left button
/// orbits the pivot ahead at FocusDistance; the middle button pans; the wheel zooms toward the pivot.
/// W belongs to the gizmo shortcuts when not flying.
public sealed class EditorCamera
{
    /// How far the look tilts, radians: short of straight up or down, so the up vector stays
    /// defined. The mouse look and a scripted pose both keep to it.
    public const float PitchLimit = 1.55f;

    /// Straight down or up: an axis snap's top or bottom view, past the look's limit. The camera's
    /// up stays defined there, as it comes from the yaw.
    public const float StraightPitch = 1.5707963f;

    public Float3 Position = new Float3(6.0f, 5.0f, 10.0f);

    /// 0 looks down -Z; the defaults aim at the origin.
    public float Yaw = 0.54f;

    public float Pitch = -0.41f;

    public bool MouseCaptured;

    public float MoveSpeed = 8.0f;

    public float FastSpeed = 30.0f;

    public float LookSensitivity = 0.003f;

    /// The fraction of the pivot distance per wheel notch.
    public float ZoomFraction = 0.12f;

    /// The pivot distance ahead, the Alt+LMB turntable's centre.
    public float FocusDistance = 12.0f;

    public float PanSensitivity = 0.0015f;

    /// The last Update dollied on the wheel, for the scene view's zoom readout. Turning, panning and
    /// a wheel a tool owns leave it clear.
    public bool ZoomedThisUpdate;

    /// A frame eases over this long; nought jumps.
    public float GlideSeconds = 0.3f;

    /// The vertical field of view, radians (60 degrees).
    public float FovY = 1.0472f;

    public float NearZ = 0.1f;

    public float FarZ = 1000.0f;

    /// Orthographic: the view keeps the camera's eye, pivot and framing, and draws parallel. Its
    /// height is what the field of view spans at the pivot (OrthoHeight), so zoom, frame, pan and
    /// orbit work as they do in perspective and switching keeps what is in view.
    public bool Orthographic;

    /// Snapping to an axis view (SnapToAxis) turns orthographic, and turning away turns back: the
    /// editor's preference, set by the page.
    public bool AutoOrthographic = true;

    private bool m_orthographicFromSnap;
    private bool m_gliding;

    /// The last Update's mouse drags the camera.
    private bool m_wantsLock;

    private float m_glideElapsed;
    private Float3 m_glideFrom = Float3.Zero;
    private Float3 m_glideTo = Float3.Zero;
    private float m_glideFromFocus;
    private float m_glideToFocus;

    public Quaternion Rotation =>
        FromAxisAngle(new Float3(0.0f, 1.0f, 0.0f), Yaw)
        * FromAxisAngle(new Float3(1.0f, 0.0f, 0.0f), Pitch);

    public Float3 Forward => RotateVector(Rotation, new Float3(0.0f, 0.0f, -1.0f));

    public Float3 Right => RotateVector(Rotation, new Float3(1.0f, 0.0f, 0.0f));

    public Float3 Up => RotateVector(Rotation, new Float3(0.0f, 1.0f, 0.0f));

    /// An orthographic view's height in world units: what the field of view spans at the pivot, so
    /// it follows the zoom (FocusDistance).
    public float OrthoHeight => 2.0f * FocusDistance * Tan(0.5f * FovY);

    /// How far behind the eye the view draws from: one view height under orthographic, none in
    /// perspective. An orthographic volume starting at the eye's plane cut away, in a view tipped
    /// down, the ground below the eye; drawing from further back along the view changes nothing on
    /// screen but what is clipped. One view height shows that ground in the views people tip and
    /// follows the zoom, while what stands further behind the eye stays clipped (a wall far behind it
    /// would otherwise cover the view). The eye itself stays put: what is measured from it (orbit,
    /// zoom, the renderer's distance fades) is as in perspective.
    public float DrawPullBack => Orthographic ? OrthoHeight : 0.0f;

    /// Where the view draws from: the eye, or under orthographic the point pulled back along the
    /// view behind it (the view matrix's origin; the eye stays Position).
    public Float3 DrawEye => Position - (Forward * DrawPullBack);

    /// The far plane from the draw eye: as far past the eye as ever.
    public float DrawFar => FarZ + DrawPullBack;

    public bool IsGliding => m_gliding;

    /// Whether the last Update's mouse drags the camera (an Alt+LMB orbit, an RMB look, an MMB pan):
    /// its viewport asks for the pointer locked meanwhile (InputSurface.SetPointerLock), so the drag
    /// never stops at the screen's edge. Not while Tab holds the mouse, which locks it already.
    public bool WantsPointerLock => m_wantsLock;

    /// Whether the view is orthographic because a snap made it so, which turning away undoes.
    public bool IsOrthographicFromSnap => m_orthographicFromSnap;

    /// The projection for a view `aspect` wide over tall, perspective or orthographic.
    public Float4x4 Projection(float aspect)
    {
        if (Orthographic)
        {
            float height = OrthoHeight;
            return Float4x4.OrthographicRH(height * aspect, height, NearZ, DrawFar);
        }

        return Float4x4.PerspectiveFovRH(FovY, aspect, NearZ, FarZ);
    }

    /// Switches between perspective and orthographic by hand (the toggle); what is in view stays.
    public void SetOrthographic(bool on)
    {
        Orthographic = on;
        m_orthographicFromSnap = false;
    }

    /// The world ray through a viewport point given in NDC (x right, y up, each -1 to 1) for a view
    /// `aspect` wide over tall: from the eye fanning out in perspective; parallel to the view under
    /// orthographic, starting on the draw eye's plane (DrawEye), so what lies behind the eye's own
    /// plane is picked too.
    public void RayThrough(float ndcX, float ndcY, float aspect, out Float3 origin,
        out Float3 direction)
    {
        if (Orthographic)
        {
            float halfHeight = 0.5f * OrthoHeight;
            origin = DrawEye + (Right * (ndcX * halfHeight * aspect)) + (Up * (ndcY * halfHeight));
            direction = Forward;
            return;
        }

        float tanY = Tan(0.5f * FovY);
        origin = Position;
        direction = Normalized(Forward + (Right * (ndcX * tanY * aspect)) + (Up * (ndcY * tanY)));
    }

    /// Aims Forward at `target` with a level horizon; the target becomes the pivot.
    public void LookAt(Float3 target)
    {
        Float3 delta = target - Position;
        float length = Length(delta);
        if (length < 0.0001f)
        {
            return;
        }

        Float3 dir = delta * (1.0f / length);
        Pitch = Asin(Clamp(dir.Y, -1.0f, 1.0f));
        Yaw = Atan2(-dir.X, -dir.Z);
        FocusDistance = length;
    }

    /// Backs off to see a bounding sphere whole and aims at its centre; a tiny radius is floored so
    /// degenerate content still frames.
    public void FrameBounds(Float3 center, float radius)
    {
        float r = Max(0.25f, radius);
        Position = center + (new Float3(0.0f, 0.4f, 1.0f) * (r * 2.6f));
        LookAt(center);
    }

    /// Frames a sphere in a view of vertical field of view `fovY` (radians): keeps the view
    /// direction, stands back far enough that the sphere fits with a margin, and puts the orbit pivot
    /// on its centre, so Alt+drag orbits it afterwards. Eases there over GlideSeconds when `ease`
    /// (Advance moves the glide on); any input that moves the camera stops the glide where it is. The
    /// scene view's frame the selection.
    public void FrameSphere(Float3 center, float radius, float fovY, bool ease = true)
    {
        float r = Max(0.25f, radius);
        float distance = 1.1f * r / Max(0.05f, Sin(0.5f * fovY));
        Float3 target = center - (Forward * distance);
        if (!ease || (GlideSeconds <= 0.0f))
        {
            Position = target;
            FocusDistance = distance;
            m_gliding = false;
            return;
        }

        m_glideFrom = Position;
        m_glideFromFocus = FocusDistance;
        m_glideTo = target;
        m_glideToFocus = distance;
        m_glideElapsed = 0.0f;
        m_gliding = true;
    }

    /// Moves a FrameSphere glide on by `dt`, eased in and out; a no-op when none runs. Called every
    /// frame whether or not the viewport has the input, so a frame from the hierarchy glides while
    /// the mouse is over the hierarchy.
    public void Advance(float dt)
    {
        if (!m_gliding)
        {
            return;
        }

        m_glideElapsed += dt;
        float t = Clamp(m_glideElapsed / GlideSeconds, 0.0f, 1.0f);
        bool done = t >= 1.0f;
        t = t * t * (3.0f - (2.0f * t));
        Position = m_glideFrom + ((m_glideTo - m_glideFrom) * t);
        FocusDistance = m_glideFromFocus + ((m_glideToFocus - m_glideFromFocus) * t);
        m_gliding = !done;
    }

    /// Turns to `newYaw` and `newPitch` about the orbit pivot: what the camera looks at stays put and
    /// the camera swings round it. Stops a glide. A pitch may reach straight up or down (a top view),
    /// past the mouse look's limit.
    public void TurnAboutPivot(float newYaw, float newPitch)
    {
        Float3 pivot = Position + (Forward * FocusDistance);
        Yaw = newYaw;
        Pitch = Clamp(newPitch, -StraightPitch, StraightPitch);
        Position = pivot - (Forward * FocusDistance);
        m_gliding = false;
    }

    /// The orientation gizmo's snap to an axis view: TurnAboutPivot, and with AutoOrthographic,
    /// orthographic until the camera is turned away.
    public void SnapToAxis(float newYaw, float newPitch)
    {
        TurnAboutPivot(newYaw, newPitch);
        if (AutoOrthographic && !Orthographic)
        {
            Orthographic = true;
            m_orthographicFromSnap = true;
        }
    }

    public void ReleaseCapture(IMouse? mouse)
    {
        if (!MouseCaptured)
        {
            return;
        }

        MouseCaptured = false;
        if (mouse != null)
        {
            mouse.SetRelativeMode(false);
            mouse.SetCursorVisible(true);
        }
    }

    /// `allowZoom` goes false while a modal viewport tool owns the scroll, a brush resizing on SHIFT
    /// and the wheel: the first consumer rule keeps that same scroll from dollying the camera as
    /// well. The bare wheel stays the camera's, brush or no brush. `keyboard` is null while the view
    /// has no keyboard focus: the mouse still works it (the wheel over a view that was not clicked
    /// into zooms it), the keys wait for the focus.
    public void Update(IKeyboard? keyboard, IMouse? mouse, float dt, bool allowZoom = true)
    {
        ZoomedThisUpdate = false;
        m_wantsLock = false;
        if (mouse != null)
        {
            if ((keyboard != null) && keyboard.IsKeyPressed(KeyCode.Tab))
            {
                MouseCaptured = !MouseCaptured;
                mouse.SetRelativeMode(MouseCaptured);
                mouse.SetCursorVisible(!MouseCaptured);
            }

            if (MouseCaptured && (keyboard != null) && keyboard.IsKeyPressed(KeyCode.Escape))
            {
                ReleaseCapture(mouse);
            }

            bool alt = (keyboard != null)
                && (keyboard.IsKeyDown(KeyCode.LeftAlt) || keyboard.IsKeyDown(KeyCode.RightAlt));
            m_wantsLock = !MouseCaptured
                && ((alt && mouse.IsButtonDown(MouseButton.Left))
                    || mouse.IsButtonDown(MouseButton.Right)
                    || mouse.IsButtonDown(MouseButton.Middle));
            if (alt && mouse.IsButtonDown(MouseButton.Left))
            {
                // The turntable: orbit the pivot ahead. The user takes the camera.
                m_gliding = false;
                Float3 focus = Position + (Forward * FocusDistance);
                Yaw -= mouse.DeltaX * LookSensitivity;
                Pitch -= mouse.DeltaY * LookSensitivity;
                Pitch = Clamp(Pitch, -PitchLimit, PitchLimit);
                Position = focus - (Forward * FocusDistance);
                LeaveSnapView(mouse);
            }
            else if (MouseCaptured || mouse.IsButtonDown(MouseButton.Right))
            {
                m_gliding = false;
                Yaw -= mouse.DeltaX * LookSensitivity;
                Pitch -= mouse.DeltaY * LookSensitivity;
                Pitch = Clamp(Pitch, -PitchLimit, PitchLimit);
                LeaveSnapView(mouse);
            }

            if (mouse.IsButtonDown(MouseButton.Middle))
            {
                m_gliding = false;
                float s = PanSensitivity * FocusDistance;
                Position = Position - (Right * (mouse.DeltaX * s)) + (Up * (mouse.DeltaY * s));
            }

            float scroll = allowZoom ? mouse.ScrollY : 0.0f;
            if (scroll != 0.0f)
            {
                m_gliding = false;
                Float3 focus = Position + (Forward * FocusDistance);
                float factor = Clamp(1.0f - (ZoomFraction * scroll), 0.2f, 5.0f);
                FocusDistance = Max(0.05f, FocusDistance * factor);
                Position = focus - (Forward * FocusDistance);
                ZoomedThisUpdate = true;
            }
        }

        bool flying = MouseCaptured || ((mouse != null) && mouse.IsButtonDown(MouseButton.Right));
        if (!flying || (keyboard == null))
        {
            return;
        }

        Float3 forward = Forward;
        Float3 right = Right;
        float speed = (keyboard.IsKeyDown(KeyCode.LeftShift) ? FastSpeed : MoveSpeed) * dt;
        Float3 move = Float3.Zero;
        if (keyboard.IsKeyDown(KeyCode.W))
        {
            move += forward;
        }

        if (keyboard.IsKeyDown(KeyCode.S))
        {
            move -= forward;
        }

        if (keyboard.IsKeyDown(KeyCode.D))
        {
            move += right;
        }

        if (keyboard.IsKeyDown(KeyCode.A))
        {
            move -= right;
        }

        if (keyboard.IsKeyDown(KeyCode.E))
        {
            move += new Float3(0.0f, 1.0f, 0.0f);
        }

        if (keyboard.IsKeyDown(KeyCode.Q))
        {
            move -= new Float3(0.0f, 1.0f, 0.0f);
        }

        if (Dot(move, move) > 0.0f)
        {
            Position += Normalized(move) * speed;
        }
    }

    /// A turn of the mouse leaves an axis view: a snap's orthographic goes back to perspective.
    private void LeaveSnapView(IMouse mouse)
    {
        if (m_orthographicFromSnap && ((mouse.DeltaX != 0.0f) || (mouse.DeltaY != 0.0f)))
        {
            Orthographic = false;
            m_orthographicFromSnap = false;
        }
    }
}
