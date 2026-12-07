namespace Diligent.Render;

/// How a category's draws are depth ordered, which is packed into the sort key.
public enum SortMode : byte
{
    /// Opaque work: early depth rejection, and state clustering within a depth band.
    FrontToBack,

    /// Blended work, where the order IS the result.
    BackToFront,
}
