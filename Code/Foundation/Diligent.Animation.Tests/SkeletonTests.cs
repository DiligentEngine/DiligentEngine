using Diligent.Core;
using Xunit;

namespace Diligent.Animation.Tests;

/// The hierarchy: the lookups, the evaluation order, and the matrices a pose becomes.
public class SkeletonTests
{
    [Fact]
    public void TheNameMapAndTheRootsAreFound()
    {
        Skeleton skeleton = new Skeleton(3);
        BuildChain(skeleton);

        Assert.Equal(3, skeleton.BoneCount);
        Assert.Equal(1, skeleton.FindBone("child"));
        Assert.Equal(2, skeleton.FindBone("grandchild"));
        Assert.Equal(-1, skeleton.FindBone("missing"));
        Assert.Equal(1, skeleton.RootBones.Length);
        Assert.Equal(0, skeleton.RootBones[0]);
    }

    /// A world pose ACCUMULATES down the chain: a pure translation composes additively, so the
    /// grandchild sits at the sum of all three.
    [Fact]
    public void TheWorldPosesAccumulateDownTheHierarchy()
    {
        Skeleton skeleton = new Skeleton(3);
        BuildChain(skeleton);

        Float4x4[] world = new Float4x4[3];
        skeleton.ComputeWorldPoses(default, world);

        Near(10.0f, world[0].M[3][1]);
        Near(15.0f, world[1].M[3][1]);
        Near(17.0f, world[2].M[3][1]);
    }

    /// At the BIND pose every skinning matrix is the identity, since the inverse bind and the
    /// world pose are then each other's inverse. That is the whole invariant skinning rests on: an
    /// unanimated mesh must not move.
    [Fact]
    public void TheSkinningMatricesAreIdentityAtTheBindPose()
    {
        Skeleton skeleton = new Skeleton(3);
        BuildChain(skeleton);
        skeleton.ComputeInverseBindPoses();

        Float4x4[] skin = new Float4x4[3];
        skeleton.ComputeSkinningMatrices(default, skin);

        for (int i = 0; i < 3; i++)
        {
            Near(1.0f, skin[i].M[0][0]);
            Near(1.0f, skin[i].M[1][1]);
            Near(1.0f, skin[i].M[2][2]);
            Near(0.0f, skin[i].M[3][0]);
            Near(0.0f, skin[i].M[3][1]);
            Near(0.0f, skin[i].M[3][2]);
        }
    }

    /// A child declared BEFORE its parent still evaluates after it: the order is built from the
    /// hierarchy rather than assumed from the array, and an exporter is free to write them in
    /// whatever order it likes.
    [Fact]
    public void AChildDeclaredBeforeItsParentStillEvaluatesAfterIt()
    {
        Skeleton skeleton = new Skeleton(2);
        skeleton.Bones[0].ParentIndex = 1;
        skeleton.Bones[1].ParentIndex = -1;
        skeleton.Bones[0].LocalBindPose.Position = new Float3(0, 1, 0);
        skeleton.Bones[1].LocalBindPose.Position = new Float3(0, 100, 0);
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();

        Float4x4[] world = new Float4x4[2];
        skeleton.ComputeWorldPoses(default, world);

        // In index order bone nought would miss bone one's transform entirely.
        Near(101.0f, world[0].M[3][1]);
        Near(100.0f, world[1].M[3][1]);
    }

    /// A bone whose parent is not there is still posed, in whatever order is left: a broken
    /// hierarchy loses its parenting, not its bones.
    [Fact]
    public void AnOrphanIsStillPosed()
    {
        Skeleton skeleton = new Skeleton(2);
        skeleton.Bones[0].ParentIndex = -1;
        skeleton.Bones[0].LocalBindPose.Position = new Float3(0, 3, 0);

        // A parent that is not a bone, which is what an import that dropped an ancestor leaves
        // behind. No walk from a root reaches it, and it poses against nothing.
        skeleton.Bones[1].ParentIndex = 99;
        skeleton.Bones[1].LocalBindPose.Position = new Float3(0, 7, 0);
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();

        Float4x4[] world = new Float4x4[2];
        skeleton.ComputeWorldPoses(default, world);
        Near(3.0f, world[0].M[3][1]);
        Near(7.0f, world[1].M[3][1]);
    }

    /// A rename leaves the map STALE rather than broken: the old name still resolves until the map
    /// is rebuilt, which is what a rename is expected to do.
    ///
    /// The Beef bought this by making the map own copies of its keys, since a key pointing at a
    /// bone's own string would have hashed under a name the bone no longer had. A C# string is
    /// immutable, so the behaviour is the same for nothing, and this case is what says so.
    [Fact]
    public void ARenamedBoneLeavesTheMapStaleRatherThanBroken()
    {
        Skeleton skeleton = new Skeleton(3);
        BuildChain(skeleton);

        skeleton.Bones[1].Name = "renamed";
        Assert.Equal(1, skeleton.FindBone("child"));
        Assert.Equal(-1, skeleton.FindBone("renamed"));

        skeleton.BuildNameMap();
        Assert.Equal(-1, skeleton.FindBone("child"));
        Assert.Equal(1, skeleton.FindBone("renamed"));
    }

    /// A chain of three, each translated up from its parent.
    private static void BuildChain(Skeleton skeleton)
    {
        skeleton.Bones[0].ParentIndex = -1;
        skeleton.Bones[0].Name = "root";
        skeleton.Bones[0].LocalBindPose.Position = new Float3(0, 10, 0);
        skeleton.Bones[1].ParentIndex = 0;
        skeleton.Bones[1].Name = "child";
        skeleton.Bones[1].LocalBindPose.Position = new Float3(0, 5, 0);
        skeleton.Bones[2].ParentIndex = 1;
        skeleton.Bones[2].Name = "grandchild";
        skeleton.Bones[2].LocalBindPose.Position = new Float3(0, 2, 0);

        skeleton.BuildNameMap();
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
    }

    private static void Near(float expected, float actual, float epsilon = 0.001f) =>
        Assert.True(System.Math.Abs(expected - actual) <= epsilon,
            $"expected {expected}, got {actual}");
}
