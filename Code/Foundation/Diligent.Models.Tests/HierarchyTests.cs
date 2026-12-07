using System.Globalization;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;
using static Diligent.Models.Tests.ModelTests;

namespace Diligent.Models.Tests;

/// The bone hierarchy, the animation channels, and the model's own containers.
public class HierarchyTests
{
    /// The hierarchy is REBUILT from parent indices, because an importer sets those as it reads
    /// nodes and cannot link a child to a parent it has not reached yet.
    [Fact]
    public void TheHierarchyIsBuiltFromParentIndices()
    {
        Model model = new Model();
        _ = model.AddBone(Bone("root", 0, -1));
        _ = model.AddBone(Bone("spine", 1, 0));
        _ = model.AddBone(Bone("armL", 2, 1));
        _ = model.AddBone(Bone("armR", 3, 1));

        model.BuildBoneHierarchy();

        Assert.Equal(0, model.RootBoneIndex);

        // Root has the spine, and the spine has both arms.
        Assert.Equal(1, model.Bones[0].Children.Length);
        Assert.Equal(2, model.Bones[1].Children.Length);
        Assert.Equal(0, model.Bones[2].Children.Length);

        // In the order they were added.
        Assert.Equal("armL", model.Bones[1].Children[0].Name);
        Assert.Equal("armR", model.Bones[1].Children[1].Name);
    }

    /// Rebuilding does not accumulate: the children are cleared first, so calling it twice gives
    /// the same tree rather than a doubled one.
    [Fact]
    public void RebuildingTheHierarchyDoesNotAccumulate()
    {
        Model model = new Model();
        _ = model.AddBone(Bone("root", 0, -1));
        _ = model.AddBone(Bone("child", 1, 0));

        model.BuildBoneHierarchy();
        model.BuildBoneHierarchy();
        model.BuildBoneHierarchy();

        // Still one child, not three.
        Assert.Equal(1, model.Bones[0].Children.Length);
    }

    /// A parent index past the end of the bone list is bad data. It is treated as a root rather
    /// than followed, so a malformed file gives a flat skeleton instead of reading out of range.
    [Fact]
    public void AParentIndexOutsideTheListIsNotFollowed()
    {
        Model model = new Model();
        _ = model.AddBone(Bone("root", 0, -1));
        _ = model.AddBone(Bone("orphan", 1, 99));

        model.BuildBoneHierarchy();

        // Nothing was attached to the root.
        Assert.Equal(0, model.Bones[0].Children.Length);
        Assert.Equal(0, model.Bones[1].Children.Length);
    }

    /// Clearing children does NOT release them: the model owns every bone, and the tree is only
    /// its shape.
    [Fact]
    public void ClearingChildrenDoesNotDestroyThem()
    {
        Model model = new Model();
        _ = model.AddBone(Bone("root", 0, -1));
        _ = model.AddBone(Bone("child", 1, 0));
        model.BuildBoneHierarchy();

        model.Bones[0].ClearChildren();
        Assert.Equal(0, model.Bones[0].Children.Length);

        // The bone is still there, and still usable.
        Assert.Equal("child", model.Bones[1].Name);
        Assert.NotNull(model.GetBone("child"));
    }

    /// The local transform is scale, then rotate, then translate. Any other order scales along
    /// rotated axes or rotates about the wrong point.
    [Fact]
    public void TheLocalTransformIsScaleThenRotateThenTranslate()
    {
        ModelBone bone = new ModelBone
        {
            Translation = new Float3(10, 0, 0),
            Scale = new Float3(2, 2, 2),
            Rotation = Quaternion.Identity,
        };

        bone.UpdateLocalTransform();

        // A point at (1,0,0) scales to (2,0,0) then translates to (12,0,0). Translating first
        // would scale the translation too and give (22,0,0).
        Float3 moved = TransformPoint(new Float3(1, 0, 0), bone.LocalTransform);
        Assert.True(Near(moved.X, 12.0f),
            string.Create(CultureInfo.InvariantCulture, $"got {moved.X}"));

        // Row vector convention: the translation is in the last ROW, unscaled, and the scale is
        // on the diagonal.
        Assert.True(Near(bone.LocalTransform.M[3][0], 10.0f));
        Assert.True(Near(bone.LocalTransform.M[0][0], 2.0f));
    }

    /// The composition order under NON-UNIFORM scale, checked independently.
    ///
    /// Scale then rotate is not the same as rotate then scale once the scale differs per axis, and
    /// that is the case the uniform test above cannot tell apart. The expected point is built by
    /// applying the three steps to the point itself rather than by calling ToMatrix again, so this
    /// does not just restate the implementation.
    [Fact]
    public void NonUniformScaleIsAppliedBeforeTheRotation()
    {
        ModelBone bone = new ModelBone
        {
            Translation = new Float3(1, -2, 3),
            Scale = new Float3(2, 3, 4),
            Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), HalfPi),
        };

        bone.UpdateLocalTransform();

        Float3 point = new Float3(1, 1, 1);
        Float3 actual = TransformPoint(point, bone.LocalTransform);

        // Scale, then rotate, then translate, done directly to the point.
        Float3 scaled = new Float3(point.X * bone.Scale.X, point.Y * bone.Scale.Y,
            point.Z * bone.Scale.Z);
        Float3 rotated = RotateVector(bone.Rotation, scaled);
        Float3 expected = rotated + bone.Translation;

        Assert.True(Near(actual.X, expected.X, 0.001f), string.Create(
            CultureInfo.InvariantCulture, $"x: {actual.X} against {expected.X}"));
        Assert.True(Near(actual.Y, expected.Y, 0.001f), string.Create(
            CultureInfo.InvariantCulture, $"y: {actual.Y} against {expected.Y}"));
        Assert.True(Near(actual.Z, expected.Z, 0.001f), string.Create(
            CultureInfo.InvariantCulture, $"z: {actual.Z} against {expected.Z}"));

        // And the other order really would differ, so the test is telling them apart.
        Float3 rotatedFirst = RotateVector(bone.Rotation, point);
        Float3 thenScaled = new Float3(rotatedFirst.X * bone.Scale.X,
            rotatedFirst.Y * bone.Scale.Y, rotatedFirst.Z * bone.Scale.Z) + bone.Translation;
        Assert.True(!Near(expected.X, thenScaled.X, 0.001f)
            || !Near(expected.Z, thenScaled.Z, 0.001f),
            "the two orders agree here, so this fixture cannot distinguish them");
    }

    [Fact]
    public void AnIdentityBoneTransformsNothing()
    {
        ModelBone bone = new ModelBone();
        bone.UpdateLocalTransform();

        Float3 point = new Float3(3, 4, 5);
        Float3 moved = TransformPoint(point, bone.LocalTransform);
        Assert.True(Near(moved.X, 3.0f));
        Assert.True(Near(moved.Y, 4.0f));
        Assert.True(Near(moved.Z, 5.0f));
    }

    [Fact]
    public void LookupByNameFindsWhatWasAdded()
    {
        Model model = new Model();

        ModelMesh mesh = new ModelMesh
        {
            Name = "body",
        };

        _ = model.AddMesh(mesh);

        ModelMaterial material = new ModelMaterial
        {
            Name = "steel",
        };

        _ = model.AddMaterial(material);

        _ = model.AddBone(Bone("hips", 0, -1));

        ModelAnimation animation = new ModelAnimation
        {
            Name = "walk",
        };

        _ = model.AddAnimation(animation);

        Assert.Same(mesh, model.GetMesh("body"));
        Assert.Same(material, model.GetMaterial("steel"));
        Assert.NotNull(model.GetBone("hips"));
        Assert.Same(animation, model.GetAnimation("walk"));

        Assert.Null(model.GetMesh("missing"));
        Assert.Null(model.GetMaterial("missing"));
        Assert.Null(model.GetBone("missing"));
        Assert.Null(model.GetAnimation("missing"));
    }

    [Fact]
    public void ModelBoundsSpanEveryMesh()
    {
        Model model = new Model();

        ModelMesh first = new ModelMesh
        {
            Bounds = new AABB(new Float3(-1, -1, -1), new Float3(1, 1, 1)),
        };

        _ = model.AddMesh(first);

        ModelMesh second = new ModelMesh
        {
            Bounds = new AABB(new Float3(0, 0, 0), new Float3(5, 2, 3)),
        };

        _ = model.AddMesh(second);

        model.CalculateBounds();

        Assert.True(Near(model.Bounds.Min.X, -1.0f));

        // The union, not the last one.
        Assert.True(Near(model.Bounds.Max.X, 5.0f));
        Assert.True(Near(model.Bounds.Max.Y, 2.0f));

        // No meshes is empty bounds, not infinite ones.
        Model empty = new Model();
        empty.CalculateBounds();
        Assert.Equal(Float3.Zero, empty.Bounds.Min);
    }

    // ---- animation ----

    [Fact]
    public void AChannelInterpolatesBetweenItsKeyframes()
    {
        AnimationChannel channel = new AnimationChannel
        {
            Path = AnimationPath.Translation,
        };

        channel.AddKeyframe(0.0f, new Float4(0, 0, 0, 0));
        channel.AddKeyframe(2.0f, new Float4(10, 0, 0, 0));

        Assert.True(Near(channel.Sample(0.0f).X, 0.0f));

        // Halfway between.
        Assert.True(Near(channel.Sample(1.0f).X, 5.0f));
        Assert.True(Near(channel.Sample(2.0f).X, 10.0f));
    }

    /// Sampling outside the range CLAMPS. A clip sampled past its end holds its last pose rather
    /// than carrying on.
    [Fact]
    public void SamplingOutsideTheRangeClamps()
    {
        AnimationChannel channel = new AnimationChannel();
        channel.AddKeyframe(1.0f, new Float4(3, 0, 0, 0));
        channel.AddKeyframe(2.0f, new Float4(7, 0, 0, 0));

        // Before the first key, and after the last.
        Assert.True(Near(channel.Sample(-100.0f).X, 3.0f));
        Assert.True(Near(channel.Sample(100.0f).X, 7.0f));
    }

    /// Step holds each value until the next key, with no blending at all.
    [Fact]
    public void StepInterpolationDoesNotBlend()
    {
        AnimationChannel channel = new AnimationChannel
        {
            Interpolation = AnimationInterpolation.Step,
        };

        channel.AddKeyframe(0.0f, new Float4(0, 0, 0, 0));
        channel.AddKeyframe(1.0f, new Float4(10, 0, 0, 0));

        // Still the first value, and it changes at the key.
        Assert.True(Near(channel.Sample(0.5f).X, 0.0f));
        Assert.True(Near(channel.Sample(0.99f).X, 0.0f));
        Assert.True(Near(channel.Sample(1.0f).X, 10.0f));
    }

    /// A rotation channel SLERPS. Interpolating a quaternion's four numbers separately leaves the
    /// unit sphere, and the pose shears rather than turning.
    [Fact]
    public void ARotationChannelStaysAUnitQuaternion()
    {
        AnimationChannel channel = new AnimationChannel
        {
            Path = AnimationPath.Rotation,
        };

        // A quarter turn about Y, and its opposite.
        Quaternion quarter = Quaternion.FromAxisAngle(new Float3(0, 1, 0), HalfPi);
        channel.AddKeyframe(0.0f, new Float4(0, 0, 0, 1));
        channel.AddKeyframe(1.0f, new Float4(quarter.X, quarter.Y, quarter.Z, quarter.W));

        for (int i = 0; i <= 10; i++)
        {
            Float4 sample = channel.Sample(i / 10.0f);
            float length = Sqrt((sample.X * sample.X) + (sample.Y * sample.Y)
                + (sample.Z * sample.Z) + (sample.W * sample.W));
            Assert.True(Near(length, 1.0f, 0.001f), string.Create(CultureInfo.InvariantCulture,
                $"at {i} the quaternion had length {length}"));
        }
    }

    [Fact]
    public void ADegenerateChannelIsHarmless()
    {
        AnimationChannel empty = new AnimationChannel();

        // Nothing to sample.
        Assert.Equal(Float4.Zero, empty.Sample(0.5f));

        AnimationChannel single = new AnimationChannel();
        single.AddKeyframe(5.0f, new Float4(1, 2, 3, 4));

        // One key answers everywhere.
        Assert.Equal(new Float4(1, 2, 3, 4), single.Sample(0.0f));
        Assert.Equal(new Float4(1, 2, 3, 4), single.Sample(100.0f));
    }

    /// The duration is DERIVED from the keys, so a clip whose declared length disagrees with its
    /// own content still plays all of it.
    [Fact]
    public void TheDurationComesFromTheLatestKeyframe()
    {
        ModelAnimation animation = new ModelAnimation();

        AnimationChannel first = new AnimationChannel();
        first.AddKeyframe(0.0f, Float4.Zero);
        first.AddKeyframe(1.5f, Float4.Zero);
        animation.AddChannel(first);

        AnimationChannel second = new AnimationChannel();
        second.AddKeyframe(0.0f, Float4.Zero);
        second.AddKeyframe(3.25f, Float4.Zero);
        animation.AddChannel(second);

        // A THIRD channel that ends EARLIER than the second. Keeping the maximum is not the same
        // as keeping the last value seen, and channels in ascending order cannot tell those apart.
        AnimationChannel third = new AnimationChannel();
        third.AddKeyframe(0.0f, Float4.Zero);
        third.AddKeyframe(0.5f, Float4.Zero);
        animation.AddChannel(third);

        // Whatever the file claimed.
        animation.Duration = 99.0f;
        animation.CalculateDuration();

        Assert.True(Near(animation.Duration, 3.25f),
            string.Create(CultureInfo.InvariantCulture, $"got {animation.Duration}"));
        Assert.Equal(3, animation.ChannelCount);
    }

    [Fact]
    public void AnAnimationWithNoKeyframesHasNoDuration()
    {
        ModelAnimation animation = new ModelAnimation();
        animation.AddChannel(new AnimationChannel());
        animation.CalculateDuration();
        Assert.Equal(0.0f, animation.Duration);
    }

    /// A skin's joints and inverse bind matrices are PARALLEL, which is why they are added
    /// together: one without the other cannot pose anything.
    [Fact]
    public void ASkinKeepsItsJointsAndMatricesParallel()
    {
        ModelSkin skin = new ModelSkin
        {
            Name = "body",
        };

        skin.AddJoint(3, Float4x4.Translation(new Float3(1, 0, 0)));
        skin.AddJoint(7, Float4x4.Translation(new Float3(0, 2, 0)));

        Assert.Equal(2, skin.JointCount);
        Assert.Equal(skin.InverseBindMatrices.Length, skin.Joints.Length);
        Assert.Equal(3, skin.Joints[0]);
        Assert.Equal(7, skin.Joints[1]);
        Assert.True(Near(skin.InverseBindMatrices[0].M[3][0], 1.0f));
        Assert.True(Near(skin.InverseBindMatrices[1].M[3][1], 2.0f));
    }

    [Fact]
    public void ATextureCopiesTheDataItIsGiven()
    {
        ModelTexture texture = new ModelTexture();
        Assert.False(texture.HasEmbeddedData);
        Assert.Equal(0, texture.DataSize);

        byte[] png = [0x89, 0x50, 0x4E, 0x47];
        texture.SetData(png);

        Assert.True(texture.HasEmbeddedData);
        Assert.Equal(4, texture.DataSize);
        Assert.Equal(0x89, texture.Data[0]);

        // A copy, so changing the source afterwards does not change the texture.
        png[0] = 0;
        Assert.Equal(0x89, texture.Data[0]);

        // Clearing it works.
        texture.SetData(default);
        Assert.False(texture.HasEmbeddedData);
    }

    private static ModelBone Bone(string name, int index, int parent) => new ModelBone
    {
        Name = name,
        Index = index,
        ParentIndex = parent,
    };
}
