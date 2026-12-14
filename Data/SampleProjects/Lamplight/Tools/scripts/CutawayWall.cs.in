using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Render;
using Diligent.Scenes;

/// CutawayWall: a wall piece that gets out of the camera's way. It fades while the line from the
/// camera to the thief crosses it (along the floor, the piece widened by `margin` either side so
/// the thief's shoulders and a step ahead show too), and comes back when it no longer does. The
/// fade is the renderer's screen-door dither (MeshComponent.Fade), eased in and out; the piece
/// keeps casting its whole shadow, so what is behind it stays as dark as it was.
public sealed class CutawayWall : EntityBehavior
{
    /// The camera.
    private EntityHandle m_camera = EntityHandle.Invalid;

    /// The thief.
    private EntityHandle m_thief = EntityHandle.Invalid;

    /// The piece's face direction (its normal), x.
    private float m_normalX;

    /// The piece's face direction (its normal), z.
    private float m_normalZ = 1.0f;

    /// Half the piece's length along its face (m).
    private float m_halfLength = 1.0f;

    /// How much wider than the piece the line may pass and still fade it (m).
    private float m_margin = 1.0f;

    /// How far it fades while in the way (1 = gone).
    private float m_cutaway = 0.85f;

    /// How quickly it fades in or out (per second).
    private float m_speed = 4.0f;

    private float m_fade;

    public CutawayWall()
    {
        Properties.Bind("camera", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_camera), value => m_camera = value.AsEntity());
        Properties.Bind("thief", BehaviorValueKind.Entity,
            () => BehaviorValue.FromEntity(m_thief), value => m_thief = value.AsEntity());
        Properties.Bind("normalX", () => m_normalX, v => m_normalX = v);
        Properties.Bind("normalZ", () => m_normalZ, v => m_normalZ = v);
        Properties.Bind("halfLength", () => m_halfLength, v => m_halfLength = v);
        Properties.Bind("margin", () => m_margin, v => m_margin = v);
        Properties.Bind("cutaway", () => m_cutaway, v => m_cutaway = v);
        Properties.Bind("speed", () => m_speed, v => m_speed = v);
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if (!m_camera.IsAssigned || !m_thief.IsAssigned || (scene == null))
        {
            return;
        }

        float want = InTheWay(scene) ? m_cutaway : 0.0f;
        float step = m_speed * deltaTime;
        float next = (m_fade < want) ? (((m_fade + step) > want) ? want : (m_fade + step))
            : (((m_fade - step) < want) ? want : (m_fade - step));
        if (next == m_fade)
        {
            return;
        }

        m_fade = next;
        MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();
        if ((meshes != null) && meshes.Has(Entity))
        {
            meshes.Get(Entity).Fade = m_fade;
        }
    }

    /// Whether the camera-to-thief line crosses the piece (in the floor's plane): the two ends lie
    /// on opposite sides of its face, and where the line crosses the face is within its widened
    /// length.
    private bool InTheWay(Scene scene)
    {
        Float3 at = scene.GetWorldPosition(Entity);
        Float3 c = scene.GetWorldPosition(m_camera);
        Float3 t = scene.GetWorldPosition(m_thief);
        float cameraSide = ((c.X - at.X) * m_normalX) + ((c.Z - at.Z) * m_normalZ);
        float thiefSide = ((t.X - at.X) * m_normalX) + ((t.Z - at.Z) * m_normalZ);
        if ((cameraSide > 0.0f) == (thiefSide > 0.0f))
        {
            return false;
        }

        float k = cameraSide / (cameraSide - thiefSide); // where along camera-to-thief it crosses
        float x = c.X + ((t.X - c.X) * k) - at.X;
        float z = c.Z + ((t.Z - c.Z) * k) - at.Z;
        float along = (x * -m_normalZ) + (z * m_normalX); // the face's own direction
        return (along >= -(m_halfLength + m_margin)) && (along <= (m_halfLength + m_margin));
    }
}
