using Xunit;

namespace Diligent.Render.Tests;

/// How a skinned instance picks its pose out of the shared palettes.
public sealed class PoseSelectionTests
{
    [Fact]
    public unsafe void SequentialWalksThePalettes()
    {
        for (uint i = 0; i < 12; i++)
        {
            Assert.Equal(i % 4, PoseSelection.SelectPose(PoseAssignment.Sequential, i, 4, null));
        }
    }

    /// No palettes at all answers the first one rather than dividing by nothing.
    [Fact]
    public unsafe void NoPalettesAnswersZero()
    {
        Assert.Equal(0u, PoseSelection.SelectPose(PoseAssignment.Sequential, 5, 0, null));
        Assert.Equal(0u, PoseSelection.SelectPose(PoseAssignment.Hashed, 5, 0, null));
        Assert.Equal(0u, PoseSelection.SelectPose(PoseAssignment.Explicit, 5, 0, null));
    }

    /// Hashing is deterministic, within range, and NOT the identity: a crowd whose poses followed
    /// the instance order would march in step, which is exactly what it is for.
    [Fact]
    public unsafe void HashingScattersWithoutFollowingTheIndex()
    {
        int identical = 0;
        for (uint i = 0; i < 64; i++)
        {
            uint pose = PoseSelection.SelectPose(PoseAssignment.Hashed, i, 8, null);
            Assert.True(pose < 8);
            Assert.Equal(pose, PoseSelection.SelectPose(PoseAssignment.Hashed, i, 8, null));

            if (pose == (i % 8))
            {
                identical++;
            }
        }

        Assert.True(identical < 40, "it does not track the sequential map");
    }

    [Fact]
    public unsafe void ExplicitUsesTheCallersArray()
    {
        uint[] indices = [3, 1, 9, 0];
        fixed (uint* p = indices)
        {
            Assert.Equal(3u, PoseSelection.SelectPose(PoseAssignment.Explicit, 0, 4, p));
            Assert.Equal(1u, PoseSelection.SelectPose(PoseAssignment.Explicit, 1, 4, p));
            Assert.Equal(1u, PoseSelection.SelectPose(PoseAssignment.Explicit, 2, 4, p));
            Assert.Equal(0u, PoseSelection.SelectPose(PoseAssignment.Explicit, 3, 4, p));
        }
    }

    /// An explicit policy with NO array degrades to hashing rather than reading past the end of
    /// one, which is what extraction leaves when the caller's array was the wrong size.
    [Fact]
    public unsafe void ExplicitWithoutAnArrayFallsBackToHashing()
    {
        for (uint i = 0; i < 16; i++)
        {
            Assert.Equal(PoseSelection.SelectPose(PoseAssignment.Hashed, i, 6, null),
                PoseSelection.SelectPose(PoseAssignment.Explicit, i, 6, null));
        }
    }

    /// A whole column shares a phase, and the columns step: a formation.
    [Fact]
    public void ColumnPosesAreConstantDownAColumn()
    {
        for (uint row = 0; row < 5; row++)
        {
            Assert.Equal(PoseSelection.ColumnPose(2, 4), PoseSelection.ColumnPose(2, 4));
        }

        Assert.NotEqual(PoseSelection.ColumnPose(0, 4), PoseSelection.ColumnPose(1, 4));
        Assert.Equal(PoseSelection.ColumnPose(0, 4), PoseSelection.ColumnPose(4, 4));
    }

    /// A wave is equal along the anti diagonals and steps across them.
    [Fact]
    public void WavePosesAreEqualAlongAnAntiDiagonal()
    {
        Assert.Equal(PoseSelection.WavePose(3, 0, 8), PoseSelection.WavePose(0, 3, 8));
        Assert.Equal(PoseSelection.WavePose(2, 1, 8), PoseSelection.WavePose(1, 2, 8));
        Assert.NotEqual(PoseSelection.WavePose(0, 0, 8), PoseSelection.WavePose(1, 0, 8));
    }

    /// A cell shares a phase, and neighbouring cells do not: the crowd clusters rather than
    /// banding.
    [Fact]
    public void ClusterPosesAreConstantWithinACell()
    {
        uint inCell = PoseSelection.ClusterPose(0, 0, 4, 8);
        Assert.Equal(inCell, PoseSelection.ClusterPose(1, 1, 4, 8));
        Assert.Equal(inCell, PoseSelection.ClusterPose(3, 3, 4, 8));

        // Every pose stays in range whichever cell it lands in.
        for (uint column = 0; column < 16; column++)
        {
            for (uint row = 0; row < 16; row++)
            {
                Assert.True(PoseSelection.ClusterPose(column, row, 4, 8) < 8);
            }
        }
    }

    /// A clip per instance picks its block of the pool; the policy picks the phase inside it.
    [Fact]
    public unsafe void AClipPerInstancePicksItsBlockThePolicyThePhaseInsideIt()
    {
        // Three clips at four poses each: clip c's poses are 4c to 4c + 3.
        const uint PerClip = 4;
        const uint Pool = 3 * PerClip;
        for (uint i = 0; i < 40; i++)
        {
            for (uint clip = 0; clip < 3; clip++)
            {
                uint hashed =
                    PoseSelection.SelectPose(PoseAssignment.Hashed, i, Pool, null, clip, PerClip);
                Assert.Equal(clip, hashed / PerClip);
                Assert.Equal(PoseSelection.SelectPose(PoseAssignment.Hashed, i, PerClip, null),
                    hashed % PerClip);
                Assert.Equal((clip * PerClip) + (i % PerClip),
                    PoseSelection.SelectPose(PoseAssignment.Sequential, i, Pool, null, clip,
                        PerClip));

                // Unison: every instance on a clip at that clip's one phase (a crowd in step).
                Assert.Equal(clip * PerClip,
                    PoseSelection.SelectPose(PoseAssignment.Unison, i, Pool, null, clip, PerClip));
            }
        }

        // Explicit indices are phases within the clip.
        uint[] phases = [1, 6];
        fixed (uint* p = phases)
        {
            Assert.Equal((2 * PerClip) + 1,
                PoseSelection.SelectPose(PoseAssignment.Explicit, 0, Pool, p, 2, PerClip));

            // 6 % 4.
            Assert.Equal((1 * PerClip) + 2,
                PoseSelection.SelectPose(PoseAssignment.Explicit, 1, Pool, p, 1, PerClip));
        }

        // A clip past the pool wraps; one clip (no posesPerClip) selects as before.
        Assert.Equal(1 * PerClip,
            PoseSelection.SelectPose(PoseAssignment.Unison, 0, Pool, null, 4, PerClip));
        Assert.Equal(7u, PoseSelection.SelectPose(PoseAssignment.Sequential, 7, Pool, null));
        Assert.Equal(0u, PoseSelection.SelectPose(PoseAssignment.Unison, 9, 8, null));
    }
}
