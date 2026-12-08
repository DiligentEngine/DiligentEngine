using Diligent.Core;

namespace Diligent.Render;

/// One piece of text anchored at a world position, projected to the screen when it is drawn.
public struct Debug3DTextCommand
{
    public Float3 WorldPosition = new Float3(0, 0, 0);
    public Color Color = new Color(1, 1, 1, 1);
    public int TextStart = 0;
    public int TextLength = 0;

    public Debug3DTextCommand()
    {
    }
}
