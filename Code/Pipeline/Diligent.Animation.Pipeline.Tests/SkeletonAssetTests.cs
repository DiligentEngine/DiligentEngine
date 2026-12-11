using System;
using Diligent.Animation.Resource;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Animation.Pipeline.Tests;

/// The authoring to runtime path for a skeleton: cooked through the builder, read back through the
/// factory.
///
/// End to end on purpose. Each half can be right on its own and still not meet, and a skeleton that
/// cooks into something the factory rebuilds wrongly is a rig that animates wrongly.
public sealed class SkeletonAssetTests
{
    private const string Root = "scratch_anim_pipeline";
    private const string ProductType = "Diligent.Animation.Resource.SkeletonSource";

    [Fact]
    public void ACookedSkeletonBindsBackWithItsHierarchy()
    {
        _ = RemoveDirectoryRecursive(Root);
        _ = CreateDirectory(Root);
        try
        {
            AnimationResources.RegisterAll();

            NativeFileSystem mount = new NativeFileSystem(Root);
            SerializerFactory serializers =
                (stream, mode) => new BinarySerializerContext(stream, mode);

            Guid id;
            {
                ContentDatabase database = new ContentDatabase(mount, serializers, "rasset");
                Instance? instance = database.RootGroup.CreateInstance("skel", ProductType);
                Assert.NotNull(instance);
                id = instance.Id;

                Skeleton skeleton = new Skeleton(2);
                AuthorSkeleton(skeleton);

                SkeletonAsset asset = new SkeletonAsset();

                // A note about which model it came from rather than something the build reads.
                asset.FileName.Set("models/char.gltf");
                SkeletonSource.FromSkeleton(skeleton, asset.Source);

                AssetBuildContext context = new AssetBuildContext
                {
                    Output = instance,
                };
                Assert.True(new SkeletonAssetBuilder().Build(asset, context).IsOk);
            }

            // A FRESH database over the same mount, which is what a later session opens.
            ContentDatabase reopened = new ContentDatabase(mount, serializers, "rasset");
            using ResourceManager manager = new ResourceManager(reopened);
            manager.AddFactory(new SkeletonFactory());

            Skeleton? skeleton2 = manager.Bind<Skeleton>(id).Get;
            Assert.NotNull(skeleton2);
            Assert.Equal(2, skeleton2.BoneCount);
            Assert.Equal(1, skeleton2.FindBone("child"));
            Assert.Single(skeleton2.RootBones.ToArray());
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Root);
        }
    }

    private static void AuthorSkeleton(Skeleton outSkeleton)
    {
        outSkeleton.Bones[0].Index = 0;
        outSkeleton.Bones[0].ParentIndex = -1;
        outSkeleton.Bones[0].Name = "root";
        outSkeleton.Bones[1].Index = 1;
        outSkeleton.Bones[1].ParentIndex = 0;
        outSkeleton.Bones[1].Name = "child";
        outSkeleton.BuildNameMap();
        outSkeleton.FindRootBones();
        outSkeleton.BuildChildIndices();
        outSkeleton.ComputeInverseBindPoses();
    }
}
