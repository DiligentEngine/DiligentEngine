using Diligent.Core;
using Xunit;

namespace Diligent.Animation.Tests;

/// The pose view, which owns nothing and counts what it points at.
public class AnimationPoseTests
{
    [Fact]
    public void APoseCountsTheBonesItPointsAt()
    {
        BoneTransform[] bones = new BoneTransform[3];
        AnimationPose pose = new AnimationPose(bones);
        Assert.Equal(3, pose.BoneCount);
        Assert.False(pose.HasMorphWeights);
    }

    [Fact]
    public void APoseCarriesMorphWeightsBesideTheBones()
    {
        BoneTransform[] bones = new BoneTransform[2];
        float[] morphs = new float[4];
        AnimationPose pose = new AnimationPose(bones, morphs);
        Assert.Equal(2, pose.BoneCount);
        Assert.True(pose.HasMorphWeights);
        Assert.Equal(4, pose.MorphWeights.Length);
    }

    [Fact]
    public void ADefaultPoseHasNothingInIt()
    {
        AnimationPose pose = default;
        Assert.Equal(0, pose.BoneCount);
        Assert.False(pose.HasMorphWeights);
    }

    /// The view is over the CALLER'S array, so writing through it writes there.
    [Fact]
    public void ThePoseIsAViewRatherThanACopy()
    {
        BoneTransform[] bones = new BoneTransform[2];
        AnimationPose pose = new AnimationPose(bones);
        pose.BoneTransforms[1].Position = new Float3(1, 2, 3);
        Assert.Equal(new Float3(1, 2, 3), bones[1].Position);
    }
}
