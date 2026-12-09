namespace Diligent.GUI;

/// What StyleApplier.bf keeps out of the public surface: the layout keywords and grid values, the
/// box's pieces, and the reflected properties a sheet sets.
internal static partial class StyleApplierDetail
{
    // Where a track list's `repeat(auto-fill, <sizes>)` sits: its first track and how many it
    /// repeats (At -1: none).
    public partial struct GridAutoRepeat
    {
    }
}
