using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Editor.ViewportTools;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.Shell;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// The default viewport tool: click picks an entity, Ctrl-click toggles it, empty space clears, a
/// drag on empty space is a marquee, and the transform gizmo over the selection takes the pointer
/// first.
///
/// A click with a picker asks the GPU for the surface under the pointer and applies the answer when
/// it lands, a few frames on; the CPU origin pick is the fallback for entities no renderer draws
/// (lights, cameras, empties) and for a GPU miss. The newest click wins over an answer still in
/// flight, and Ctrl is captured with the click.
///
/// The edit context is borrowed: the page owns it and the tool dies with the page.
public sealed class SelectTransformTool : IViewportTool
{
    /// A press dragged this many pixels, on either axis, becomes a marquee.
    public const int MarqueeThreshold = 4;

    private readonly SceneEditContext m_edit;
    private readonly GizmoController m_gizmos;

    /// Restored when the drag becomes a marquee.
    private readonly List<Guid> m_selectionAtPress = [];
    private readonly List<EntityHandle> m_hits = [];
    private readonly List<Guid> m_picked = [];

    /// The GPU pick seam; borrowed from the host, null means CPU picking only.
    private IViewportPicker? m_picker;

    /// The GPU request in flight for a click; nought is none.
    private uint m_pendingPick;

    /// The CPU answer for that click, standing when the GPU saw nothing drawn there.
    private Guid m_pendingCpuPick;

    /// The click's modifier, applied with the answer.
    private bool m_pendingCtrl;

    private Marquee m_marquee = new Marquee();

    /// The GPU rect request in flight; nought is none.
    private uint m_pendingMarquee;
    private bool m_marqueeCtrl;

    public SelectTransformTool(SceneEditContext edit)
    {
        m_edit = edit;
        m_gizmos = new GizmoController(edit);
    }

    public string Id => "select";

    public string DisplayName => "Select";

    /// The default tool never reports unavailable.
    public bool IsAvailable => true;

    public GizmoController Gizmos => m_gizmos;

    public bool HasPendingPick => m_pendingPick != 0;

    public bool IsMarqueeActive => m_marquee.Active;

    public bool HasPendingMarquee => m_pendingMarquee != 0;

    public string StatusText => m_gizmos.IsActive ? m_gizmos.StatusText : string.Empty;

    public void SetPicker(IViewportPicker? picker) => m_picker = picker;

    public void OnActivate()
    {
    }

    /// A tool switch mid drag closes the drag out, so no command group is left half applied; a
    /// marquee mid drag is dropped, never applied.
    public void OnDeactivate()
    {
        GizmoFrameInput gizmoInput = new GizmoFrameInput
        {
            PointerValid = false,
        };

        _ = m_gizmos.Update(gizmoInput);
        m_marquee.Armed = false;
        m_marquee.Active = false;
    }

    public bool Update(in ViewportToolInput input)
    {
        GizmoFrameInput gizmoInput = new GizmoFrameInput
        {
            Ray = new GizmoRay(input.Ray.Origin, input.Ray.Direction),
            CameraPosition = input.CameraPosition,
            CameraForward = input.CameraForward,
            FovY = input.FovY,
            OrthoHeight = input.OrthoHeight,

            // A locked page still picks, but never drags.
            PointerValid = input.PointerValid && !input.EditingLocked,
            LeftPressed = input.LeftPressed,
            LeftDown = input.LeftDown,
            LeftReleased = input.LeftReleased,
            Snap = input.Ctrl,
        };

        if ((input.Keyboard != null) && gizmoInput.PointerValid)
        {
            gizmoInput.KeySelect = input.Keyboard.IsKeyPressed(KeyCode.Q);
            gizmoInput.KeyTranslate = input.Keyboard.IsKeyPressed(KeyCode.W);
            gizmoInput.KeyRotate = input.Keyboard.IsKeyPressed(KeyCode.E);
            gizmoInput.KeyScale = input.Keyboard.IsKeyPressed(KeyCode.R);
            gizmoInput.KeyToggleSpace = input.Keyboard.IsKeyPressed(KeyCode.X);

            // Held.
            gizmoInput.VertexSnap = input.Keyboard.IsKeyDown(KeyCode.V);
        }

        bool consumed = m_gizmos.Update(gizmoInput);

        // A GPU answer from an earlier click or marquee lands here.
        PollPick();
        if (!consumed && input.PointerOver && input.LeftPressed)
        {
            // Arm the marquee BEFORE the click picks: if this press drags past the threshold it
            // becomes a rect select and the click is undone back to this snapshot.
            m_marquee.Armed = input.PointerValid && (input.ViewportWidth > 0)
                && (input.ViewportHeight > 0);
            m_marquee.Active = false;
            m_marquee.Ctrl = input.Ctrl;
            m_marquee.PressX = input.PointerX;
            m_marquee.PressY = input.PointerY;
            m_marquee.CurrentX = input.PointerX;
            m_marquee.CurrentY = input.PointerY;
            m_selectionAtPress.Clear();
            m_selectionAtPress.AddRange(m_edit.EntitySelection.Items);
            PickOnClick(input);
        }
        else if (m_marquee.Armed)
        {
            UpdateMarquee(input);
        }

        return consumed || m_marquee.Active;
    }

    public void Draw(DebugDraw drawList)
    {
        ArgumentNullException.ThrowIfNull(drawList);

        m_gizmos.Draw(drawList);
        if (!m_marquee.Active)
        {
            return;
        }

        float x0 = System.Math.Min(m_marquee.PressX, m_marquee.CurrentX);
        float y0 = System.Math.Min(m_marquee.PressY, m_marquee.CurrentY);
        float x1 = System.Math.Max(m_marquee.PressX, m_marquee.CurrentX) + 1.0f;
        float y1 = System.Math.Max(m_marquee.PressY, m_marquee.CurrentY) + 1.0f;
        Color fill = new Color(0.35f, 0.6f, 1.0f, 0.18f);
        Color edge = new Color(0.55f, 0.75f, 1.0f, 0.9f);
        drawList.DrawScreenRect(x0, y0, x1 - x0, y1 - y0, fill);
        drawList.DrawScreenRect(x0, y0, x1 - x0, 1.0f, edge);
        drawList.DrawScreenRect(x0, y1 - 1.0f, x1 - x0, 1.0f, edge);
        drawList.DrawScreenRect(x0, y0, 1.0f, y1 - y0, edge);
        drawList.DrawScreenRect(x1 - 1.0f, y0, 1.0f, y1 - y0, edge);
    }

    private void UpdateMarquee(in ViewportToolInput input)
    {
        if (input.PointerValid)
        {
            // The release frame's position counts too.
            m_marquee.CurrentX = input.PointerX;
            m_marquee.CurrentY = input.PointerY;
        }

        if (!input.LeftDown || input.LeftReleased || !input.PointerValid)
        {
            FinishMarquee(input);
            return;
        }

        if (!m_marquee.Active)
        {
            int dx = System.Math.Abs(m_marquee.CurrentX - m_marquee.PressX);
            int dy = System.Math.Abs(m_marquee.CurrentY - m_marquee.PressY);
            if ((dx < MarqueeThreshold) && (dy < MarqueeThreshold))
            {
                return;
            }

            m_marquee.Active = true;

            // The press was a click until now: drop its pick, in flight or already applied, and put
            // the selection back the way it was.
            m_pendingPick = 0;
            m_edit.EntitySelection.Set([.. m_selectionAtPress]);
        }
    }

    private void FinishMarquee(in ViewportToolInput input)
    {
        bool wasActive = m_marquee.Active;
        m_marquee.Armed = false;
        m_marquee.Active = false;
        if (!wasActive)
        {
            // A click: PickOnClick handled it.
            return;
        }

        int x0 = System.Math.Min(m_marquee.PressX, m_marquee.CurrentX);
        int y0 = System.Math.Min(m_marquee.PressY, m_marquee.CurrentY);
        int x1 = System.Math.Max(m_marquee.PressX, m_marquee.CurrentX);
        int y1 = System.Math.Max(m_marquee.PressY, m_marquee.CurrentY);
        if (m_picker != null)
        {
            uint request = m_picker.RequestPick(x0, y0, (uint)(x1 - x0 + 1),
                (uint)(y1 - y0 + 1));
            if (request != 0)
            {
                // The newest rect wins over one still in flight.
                m_pendingMarquee = request;
                m_marqueeCtrl = m_marquee.Ctrl;
                return;
            }
        }

        CpuMarquee(input, x0, y0, x1, y1, m_picked);
        ApplyMarquee(m_picked, m_marquee.Ctrl);
    }

    private void ApplyMarquee(List<Guid> picked, bool ctrl)
    {
        Selection<Guid> selection = m_edit.EntitySelection;
        if (ctrl)
        {
            foreach (Guid id in picked)
            {
                if (!selection.Contains(id))
                {
                    selection.Add(id);
                }
            }

            return;
        }

        if (picked.Count == 0)
        {
            selection.Clear();
        }
        else
        {
            selection.Set([.. picked]);
        }
    }

    /// The entities whose ORIGIN projects inside the rect of the view: the marquee without a
    /// picker.
    private void CpuMarquee(in ViewportToolInput input, int x0, int y0, int x1, int y1,
        List<Guid> outPicked)
    {
        outPicked.Clear();
        if ((input.ViewportWidth == 0) || (input.ViewportHeight == 0))
        {
            return;
        }

        // The view's basis from the camera forward and up (a view straight down keeps its turn),
        // and how far a pixel reaches: the frustum tangents from the field of view and the viewport
        // aspect in perspective, half the view's height and width under orthographic. Enough to
        // project an origin to a pixel.
        Float3 forward = Normalized(input.CameraForward);
        Float3 right = Cross(forward, input.CameraUp);
        if (Dot(right, right) < 1e-6f)
        {
            // An up along the view: any side.
            right = Cross(forward, new Float3(0.0f, 0.0f, -1.0f));
        }

        right = Normalized(right);

        Float3 up = Cross(right, forward);
        float aspect = (float)input.ViewportWidth / input.ViewportHeight;
        bool orthographic = input.OrthoHeight > 0.0f;
        float tanY = System.MathF.Tan(input.FovY * 0.5f);
        float tanX = tanY * aspect;
        float halfHeight = 0.5f * input.OrthoHeight;
        float halfWidth = halfHeight * aspect;
        float w = input.ViewportWidth;
        float h = input.ViewportHeight;
        Diligent.Scenes.Scene scene = m_edit.Scene;
        Float3 cameraPosition = input.CameraPosition;

        scene.ForEachEntity(e =>
        {
            Float4x4 world = scene.GetWorldMatrix(e);
            Float3 d = new Float3(world.M[3][0], world.M[3][1], world.M[3][2]) - cameraPosition;
            float z = Dot(d, forward);
            if (z <= 1e-4f)
            {
                // Behind the camera.
                return;
            }

            float nx = orthographic ? (Dot(d, right) / halfWidth) : (Dot(d, right) / (z * tanX));
            float ny = orthographic ? (Dot(d, up) / halfHeight) : (Dot(d, up) / (z * tanY));
            float px = ((nx * 0.5f) + 0.5f) * w;
            float py = (0.5f - (ny * 0.5f)) * h;
            if ((px >= x0) && (px < (x1 + 1)) && (py >= y0) && (py < (y1 + 1)))
            {
                outPicked.Add(scene.GetEntityId(e));
            }
        });
    }

    private void PickOnClick(in ViewportToolInput input)
    {
        Guid cpu = CpuPick(input);
        bool pixelValid = (input.ViewportWidth > 0) && (input.ViewportHeight > 0)
            && (input.PointerX >= 0) && (input.PointerY >= 0)
            && ((uint)input.PointerX < input.ViewportWidth)
            && ((uint)input.PointerY < input.ViewportHeight);
        if ((m_picker != null) && pixelValid)
        {
            uint request = m_picker.RequestPick(input.PointerX, input.PointerY, 1, 1);
            if (request != 0)
            {
                // The newest click wins: an older answer still in flight is ignored when it lands.
                m_pendingPick = request;
                m_pendingCpuPick = cpu;
                m_pendingCtrl = input.Ctrl;
                return;
            }
        }

        ApplyPick(cpu, input.Ctrl);
    }

    private void PollPick()
    {
        if (m_picker == null)
        {
            return;
        }

        Diligent.Scenes.Scene scene = m_edit.Scene;
        if ((m_pendingMarquee != 0) && m_picker.TryTakePick(m_pendingMarquee, m_hits))
        {
            m_pendingMarquee = 0;
            m_picked.Clear();
            foreach (EntityHandle h in m_hits)
            {
                if (scene.IsValid(h))
                {
                    m_picked.Add(scene.GetEntityId(h));
                }
            }

            ApplyMarquee(m_picked, m_marqueeCtrl);
        }

        if (m_pendingPick == 0)
        {
            return;
        }

        if (!m_picker.TryTakePick(m_pendingPick, m_hits))
        {
            return;
        }

        m_pendingPick = 0;

        // The GPU saw nothing drawn there: the CPU answer stands.
        Guid picked = m_pendingCpuPick;
        foreach (EntityHandle h in m_hits)
        {
            if (scene.IsValid(h))
            {
                picked = scene.GetEntityId(h);
                break;
            }
        }

        ApplyPick(picked, m_pendingCtrl);
    }

    private void ApplyPick(Guid picked, bool ctrl)
    {
        Selection<Guid> selection = m_edit.EntitySelection;
        if (picked != Guid.Empty)
        {
            if (ctrl)
            {
                selection.Toggle(picked);
            }
            else
            {
                selection.Set(picked);
            }
        }
        else if (!ctrl)
        {
            selection.Clear();
        }
    }

    /// The CPU pick: the nearest entity whose origin lies within a small, distance scaled radius of
    /// the click ray.
    private Guid CpuPick(in ViewportToolInput input)
    {
        Diligent.Scenes.Scene scene = m_edit.Scene;
        Float3 origin = input.Ray.Origin;
        Float3 dir = input.Ray.Direction;

        Guid best = Guid.Empty;
        float bestT = float.MaxValue;
        scene.ForEachEntity(e =>
        {
            Float4x4 world = scene.GetWorldMatrix(e);
            Float3 p = new Float3(world.M[3][0], world.M[3][1], world.M[3][2]);
            Float3 toCenter = p - origin;
            float t = Dot(toCenter, dir);
            if ((t <= 0.0f) || (t >= bestT))
            {
                return;
            }

            Float3 closest = origin + (dir * t);
            Float3 d = p - closest;
            float radius = System.Math.Max(0.15f, t * 0.02f);
            if (Dot(d, d) <= (radius * radius))
            {
                bestT = t;
                best = scene.GetEntityId(e);
            }
        });

        return best;
    }

    /// A press on empty space dragged past the threshold becomes a rubber band rect; release selects
    /// every entity drawn inside it through the picker, or whose origin projects inside it without
    /// one. Ctrl adds to the selection. The click that started it is undone: its pick is dropped and
    /// the selection at press restored.
    private struct Marquee
    {
        /// A press on empty space, not yet dragged past the threshold.
        public bool Armed;

        /// Dragging the rect.
        public bool Active;
        public bool Ctrl;
        public int PressX;
        public int PressY;
        public int CurrentX;
        public int CurrentY;

        public Marquee()
        {
        }
    }
}
