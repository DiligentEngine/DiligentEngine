using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// The transform a sheet gives a node (CSS `transform` and `transform-origin`), and the mirror a
// right-to-left layout applies, both folded into the one extra transform Transformable carries.
//
// THE MIRROR IS APPLIED ABOUT THE NODE'S CENTRE, NOT ITS ORIGIN, which is the subtle line here.
// The flip is `scale(-1, 1)` taken about `m_size.X * 0.5 - origin.X`, so a node whose
// transform-origin is off-centre still mirrors about its own middle: the origin shifts the
// author's transform, not the direction the layout runs in.

public partial class Node
{
    private readonly List<TransformFunction> m_styleTransforms = [];

    private LengthValue m_transformOriginX = new LengthValue(50.0f, LengthUnit.Percent);
    private LengthValue m_transformOriginY = new LengthValue(50.0f, LengthUnit.Percent);
    private bool m_transformFromStyle;

    /// Recomposes the sheet's transforms, and the right-to-left mirror when it applies, into the
    /// extra transform, about the node's resolved transform origin.
    private void UpdateStyleTransform()
    {
        Float2 origin = new Float2(
            StyleValues.ResolveAgainst(m_transformOriginX, m_size.X),
            StyleValues.ResolveAgainst(m_transformOriginY, m_size.Y));

        Transform2D transform = StyleValues.ComposeTransforms(m_styleTransforms, m_size);
        if (m_mirrored)
        {
            Transform2D flip = Transform2D.Identity;
            flip.Scale(-1.0f, 1.0f, (m_size.X * 0.5f) - origin.X, 0.0f);
            transform *= flip;
        }

        SetExtraTransform(transform, origin);
        Invalidate();
    }
}
