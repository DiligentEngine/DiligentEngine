using Diligent.Core;
using Diligent.GUI;

namespace Diligent.Engine.GUI;

/// A canvas's place in its scene's root, filling it (the `canvas` element to a sheet): its
/// document laid out at the root's size, or at the reference resolution and scaled uniformly to
/// fit, centred on a whole pixel. Paints nothing and fills the view, so it takes no pointer itself:
/// only its document's content does, and what lies under the canvas (the billboards) is reached
/// past it.
public sealed class GuiCanvasHost : UIWidget
{
    /// Among the scene's canvases: higher on top.
    public int Order;

    private GuiScalerMode m_scaler = GuiScalerMode.ConstantPixel;
    private Float2 m_reference = new Float2(0.0f, 0.0f);

    public GuiCanvasHost()
    {
        Tag = "canvas";
        HitTestVisible = false;
    }

    /// The component's order and scaler; a changed scaler lays the document out again.
    public void Configure(int order, GuiScalerMode scaler, Float2 reference)
    {
        Order = order;
        if ((scaler == m_scaler) && (reference == m_reference))
        {
            return;
        }

        m_scaler = scaler;
        m_reference = reference;
        RequestLayout();
    }

    public override void OnLayout()
    {
        Float2 size = Size;
        Float2 inner = size;
        float scale = 1.0f;
        Float2 offset = new Float2(0.0f, 0.0f);
        if ((m_scaler == GuiScalerMode.ReferenceResolution) && (m_reference.X > 0.0f)
            && (m_reference.Y > 0.0f) && (size.X > 0.0f) && (size.Y > 0.0f))
        {
            inner = m_reference;
            scale = Math.Min(size.X / inner.X, size.Y / inner.Y);
            offset = new Float2(Math.Round((size.X - (inner.X * scale)) * 0.5f),
                Math.Round((size.Y - (inner.Y * scale)) * 0.5f));
        }

        for (int i = 0; i < ChildCount; i++)
        {
            // Scaled about its top left, so the drawn rectangle is the offset plus the scaled
            // content, and hit testing undoes the same transform.
            Node? child = GetChildAt(i);
            if (child == null)
            {
                continue;
            }

            child.ScaleOrigin = new Float2(0.0f, 0.0f);
            child.Scale = new Float2(scale, scale);
            child.Arrange(new Rect(offset.X, offset.Y, inner.X, inner.Y));
        }
    }
}
