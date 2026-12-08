namespace Diligent.Render;

/// One scene's run of probe records within the frame's shared buffer, which is what a view
/// offsets the shader's probe loop by.
public struct ProbeRange
{
    public uint Base = 0;
    public uint Count = 0;

    public ProbeRange()
    {
    }

    public ProbeRange(uint first, uint count)
    {
        Base = first;
        Count = count;
    }
}
