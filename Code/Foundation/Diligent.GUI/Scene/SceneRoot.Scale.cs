using Diligent.Core;

namespace Diligent.GUI;

// The root's display scale, its viewport, and what its tree reads from the GUI around it.
//
// THE TREE WORKS IN LOGICAL UNITS AND THE ROOT'S TRANSFORM MAPS THEM TO DEVICE PIXELS. Layout,
// styling and input all happen in logical units; input arriving in device pixels hit-tests through
// that transform. So the SIZE follows from the viewport: the device pixels it covers, divided by
// the scale.
//
// THE SCALE GOES INTO THE TRANSFORM, NOT INTO THE LAYOUT. Setting it writes the root's own scale
// and marks the transform dirty, which is deliberately not the kind of change a node invalidates
// for: nothing about the tree's layout has changed, only how it maps to pixels.
//
// A CHANGED SCALE RELAYS THE WHOLE TREE, because every edge now rounds to a different device grid;
// the SAME scale set again does nothing, so a host free to set it every frame costs nothing and
// records no damage.
//
// THE SCALE IS CLAMPED ABOVE ZERO. A zero scale would divide the viewport by nothing and collapse
// the tree.

public partial class SceneRoot
{
    /// Device pixels per logical unit: the window's content scale times a UI scale. See the file
    /// comment.
    public float DisplayScale
    {
        get => m_displayScale;
        set
        {
            float was = m_displayScale;
            m_displayScale = Diligent.Core.Math.Max(value, 0.01f);

            // The transform's own, not a change a node invalidates for.
            m_scale = new Float2(m_displayScale, m_displayScale);
            MarkDirty();

            if (m_displayScale != was)
            {
                // Every edge rounds to the new grid.
                RequestLayoutTree();

                // The same scale again changes nothing, so there is no damage.
                Invalidate();
            }

            ApplyViewport();
        }
    }

    /// The device pixels this root covers, from its window or target; its size is them in
    /// logical units.
    public Float2 ViewportSize
    {
        get => m_viewport;
        set
        {
            m_viewport = value;
            ApplyViewport();
        }
    }

    /// What this root's media queries see: its logical size, and its density, 96 dpi at 1x.
    public MediaContext MediaContext
    {
        get
        {
            MediaContext context = new MediaContext(Size.X, Size.Y, 96.0f * m_displayScale)
            {
                DarkScheme = m_context.DarkScheme,
                Contrast = m_context.ContrastPreference,
                ReducedMotion = m_context.ReducedMotion,

                // `@media (input: pad)`.
                Input = m_eventDispatcher.InputKind,
            };
            return context;
        }
    }

    private void ApplyViewport()
    {
        if ((m_viewport.X > 0.0f) || (m_viewport.Y > 0.0f))
        {
            Size = new Float2(m_viewport.X / m_displayScale, m_viewport.Y / m_displayScale);
        }
    }
}
