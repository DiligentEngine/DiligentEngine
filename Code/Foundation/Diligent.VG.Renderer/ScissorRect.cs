namespace Diligent.VG.Renderer;

/// A scissor rectangle in FRAMEBUFFER coordinates, which is what the encoder takes.
public record struct ScissorRect
{
    public int X = 0;
    public int Y = 0;
    public uint Width = 0;
    public uint Height = 0;

    public ScissorRect()
    {
    }
}
