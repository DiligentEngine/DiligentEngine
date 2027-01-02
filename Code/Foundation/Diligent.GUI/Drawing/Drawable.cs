namespace Diligent.GUI;

using Diligent.Core;

// Drawable: image content drawn into a destination rect through a DrawContext, which is an Image
// widget's picture or a menu item's or a button's icon. A node's own look is its box and not a
// drawable. It keeps the colour and alpha tint state and draws through the DrawContext seam
// rather than through a global one.
//
// ANOTHER SITE RETIRING RefCounted, and another needing nothing in its place. The Beef made a
// Drawable reference counted so that each holder, a widget showing it or a style that made it,
// kept a reference, and whoever made one released its own. The collector keeps what anyone holds,
// so the base class goes along with the retain and the release at every call site, and a drawable
// nothing shows any more is simply let go of.

public abstract partial class Drawable
{
    // Qualified, because the property below is called Color too and it is the property that an
    // unqualified Color finds inside this class. Core's own GradientColorStop says the same of
    // its field.
    private Color m_color = Diligent.Core.Color.White;

    /// Draws into a destination rect.
    public abstract void Draw(DrawContext ctx, Rect dest);

    /// Draws it multiplied by `tint`, which is an Image's image colour; one that cannot tint
    /// draws as it is.
    public virtual void DrawTinted(DrawContext ctx, Rect dest, Color tint) => Draw(ctx, dest);

    /// Its natural size, for icons and images; null when it has no intrinsic size.
    public virtual Float2? IntrinsicSize => null;

    /// Whether the picture moves on its own (a sprite clip), so its widget advances it each frame
    /// on the GUI's clock.
    public virtual bool IsAnimated => false;

    /// Moves an animated picture on by `elapsed`. Returns whether what it shows changed.
    public virtual bool Advance(System.TimeSpan elapsed) => false;

    /// Its tint and opacity.
    public Color Color
    {
        get => m_color;
        set => m_color = value;
    }

    public float Alpha
    {
        get => m_color.A;
        set => m_color.A = value;
    }
}
