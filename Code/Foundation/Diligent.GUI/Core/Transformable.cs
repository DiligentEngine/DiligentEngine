using Diligent.Core;

namespace Diligent.GUI;

/// 2D position, rotation and scale with a lazily recomputed combined Transform2D (and its
/// inverse). The math base of Node. Ported from eepp's Math::Transformable; rotation is RADIANS
/// (eepp used degrees), and the setters are virtual so Node can hook invalidation.
public class Transformable
{
    protected Float2 m_position = new Float2(0.0f, 0.0f);
    protected Float2 m_scale = new Float2(1.0f, 1.0f);
    protected Float2 m_scaleOrigin = new Float2(0.0f, 0.0f);
    protected Float2 m_rotationOrigin = new Float2(0.0f, 0.0f);

    /// Radians.
    protected float m_rotation;

    protected Transform2D m_transform = new Transform2D();
    protected Transform2D m_inverse = new Transform2D();
    protected bool m_transformDirty = true;
    protected bool m_inverseDirty = true;
    protected Transform2D m_extra = new Transform2D();
    protected Float2 m_extraOrigin;

    public virtual Float2 Position
    {
        get => m_position;
        set
        {
            m_position = value;
            MarkDirty();
        }
    }

    /// Radians.
    public virtual float Rotation
    {
        get => m_rotation;
        set
        {
            m_rotation = value;
            MarkDirty();
        }
    }

    public virtual Float2 Scale
    {
        get => m_scale;
        set
        {
            m_scale = value;
            MarkDirty();
        }
    }

    public virtual Float2 ScaleOrigin
    {
        get => m_scaleOrigin;
        set
        {
            m_scaleOrigin = value;
            MarkDirty();
        }
    }

    public virtual Float2 RotationOrigin
    {
        get => m_rotationOrigin;
        set
        {
            m_rotationOrigin = value;
            MarkDirty();
        }
    }

    public Transform2D ExtraTransform => m_extra;

    public Transform2D Transform
    {
        get
        {
            if (m_transformDirty)
            {
                // Post-multiply order (eepp): T(pos) * [scale about origin] * [rotate about
                // origin].
                Transform2D t = new Transform2D();
                t.Translate(m_position);
                if (!((m_scale.X == 1.0f) && (m_scale.Y == 1.0f)))
                {
                    t.Translate(m_scaleOrigin);
                    t.Scale(m_scale);
                    t.Translate(-m_scaleOrigin);
                }

                if (m_rotation != 0.0f)
                {
                    t.Translate(m_rotationOrigin);
                    t.Rotate(m_rotation);
                    t.Translate(-m_rotationOrigin);
                }

                if (!m_extra.IsIdentity)
                {
                    t.Translate(m_extraOrigin);
                    t.Combine(m_extra);
                    t.Translate(-m_extraOrigin);
                }

                m_transform = t;
                m_transformDirty = false;
                m_inverseDirty = true;
            }

            return m_transform;
        }
    }

    public Transform2D InverseTransform
    {
        get
        {
            if (m_inverseDirty || m_transformDirty)
            {
                m_inverse = Transform.GetInverse();
                m_inverseDirty = false;
            }

            return m_inverse;
        }
    }

    public void SetScale(float x, float y) => Scale = new Float2(x, y);

    /// A further transform about `origin` (local units), after the position, scale and rotation:
    /// CSS's `transform` with its `transform-origin`.
    public void SetExtraTransform(Transform2D transform, Float2 origin)
    {
        m_extra = transform;
        m_extraOrigin = origin;
        MarkDirty();
    }

    // Relative moves.
    public void Move(Float2 offset) => Position = m_position + offset;

    public void Rotate(float radians) => Rotation = m_rotation + radians;

    public void ScaleBy(Float2 factor) => Scale = m_scale * factor;

    protected void MarkDirty()
    {
        m_transformDirty = true;
        m_inverseDirty = true;
    }
}
