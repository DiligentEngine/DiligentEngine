namespace Diligent.Render;

/// What a frame's upload did, for tests and measurements.
public struct InstanceTableFrameStats
{
    /// Records that changed, each written once.
    public uint Written = 0;

    /// Copy commands recorded.
    public uint Copies = 0;

    /// Bytes copied into the table.
    public ulong Bytes = 0;

    /// Buffer transitions recorded.
    public uint Transitions = 0;

    /// The table was made again, larger, and filled whole.
    public bool Grew = false;

    public InstanceTableFrameStats()
    {
    }
}
