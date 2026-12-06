namespace Diligent.RHI;

public struct MultisampleState
{
    /// Samples per pixel. One means no multisampling.
    public uint Count = 1;

    /// Which samples are written. All ones by default.
    public uint Mask = 0xFFFFFFFF;

    /// Derives coverage from the fragment's alpha, which is how foliage gets antialiased edges
    /// without sorting.
    public bool AlphaToCoverageEnabled = false;

    public MultisampleState()
    {
    }
}
