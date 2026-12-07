using static Diligent.Core.Hashing;

namespace Diligent.Render;

/// Picking a skinned instance's pose out of the shared palettes, and the helpers for authoring a
/// layout aware pick.
///
/// Factored out pure, so the choice can be tested without a GPU.
public static class PoseSelection
{
    /// The pose for one instance of a set. Every branch answers within the palette count, and no
    /// palettes at all answers the first.
    ///
    /// A pool of several clips (posesPerClip above nought, a block of that many palettes per clip):
    /// clip picks the block (wrapped to the clips the pool holds) and the policy picks the phase
    /// inside it, so explicit indices are phases within the clip. Unison is phase nought for every
    /// instance: a clip's instances move in step. One clip (posesPerClip nought, or the whole pool)
    /// selects as before.
    public static unsafe uint SelectPose(PoseAssignment policy, uint index, uint poseCount,
        uint* explicitIndices, uint clip = 0, uint posesPerClip = 0)
    {
        if (poseCount == 0)
        {
            return 0;
        }

        uint m = ((posesPerClip > 0) && (posesPerClip <= poseCount)) ? posesPerClip : poseCount;
        uint clips = poseCount / m;
        uint block = ((clips > 0) ? (clip % clips) : 0) * m;

        // A null array means the caller's was absent or mismatched, which degrades to hashing
        // rather than reading past the end of it.
        if ((policy == PoseAssignment.Explicit) && (explicitIndices != null))
        {
            return block + (explicitIndices[index] % m);
        }

        if (policy == PoseAssignment.Sequential)
        {
            return block + (index % m);
        }

        if (policy == PoseAssignment.Unison)
        {
            return block;
        }

        return block + (uint)(HashInteger(index) % m);
    }

    /// A whole column shares a phase, which reads as a formation.
    public static uint ColumnPose(uint column, uint poseCount) => column % poseCount;

    /// A diagonal gradient, which reads as a wave crossing the crowd.
    public static uint WavePose(uint column, uint row, uint poseCount) =>
        (column + row) % poseCount;

    /// Cells of a given size share a phase, and the cells themselves are scattered.
    public static uint ClusterPose(uint column, uint row, uint cellSize, uint poseCount)
    {
        uint cellX = column / cellSize;
        uint cellZ = row / cellSize;
        return (uint)(HashInteger(((ulong)cellX << 32) ^ cellZ) % poseCount);
    }
}
