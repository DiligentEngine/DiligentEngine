namespace Diligent.GUI;

/// Which way a Splitter's panes go.
public enum SplitterAxis : byte
{
    /// Side by side, from the inline start.
    Horizontal,
    /// One above another.
    Vertical,
}

public partial class SplitterHandle
{
}

public partial class Splitter
{
    private partial struct PaneState
    {
    }
}
