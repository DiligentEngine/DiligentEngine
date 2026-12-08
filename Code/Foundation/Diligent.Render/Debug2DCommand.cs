using Diligent.Core;

namespace Diligent.Render;

/// One two dimensional overlay command, in pixels. A text command's characters live in the
/// accumulator's shared store, which is what keeps a per frame allocation out of it.
public struct Debug2DCommand
{
    public Debug2DKind Kind = Debug2DKind.Text;

    /// In pixels, from the top left. A NEGATIVE horizontal position means the text is right
    /// aligned, the value being the margin from the right edge.
    public Float2 Position = new Float2(0, 0);

    /// In pixels, for a rectangle.
    public Float2 Size = new Float2(0, 0);

    public Color Color = new Color(1, 1, 1, 1);
    public int TextStart = 0;
    public int TextLength = 0;
    public float Scale = 1.0f;

    public Debug2DCommand()
    {
    }
}
