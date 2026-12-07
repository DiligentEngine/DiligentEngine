using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.VFS;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Animation.Resource.Tests;

/// A scratch mount, a database, and the three factories cooked animation content is built through.
///
/// All three, because a graph resolves its clips through the manager and a fixture missing the clip
/// factory would test the graph in isolation from what it binds.
///
/// DISPOSABLE where the Beef had a destructor: the scratch directory is removed on the way out,
/// and a finalizer is the wrong place for file work.
public sealed class AnimationResourceFixture : IDisposable
{
    public const string SkeletonTypeName = "Diligent.Animation.Resource.SkeletonSource";
    public const string ClipTypeName = "Diligent.Animation.Resource.AnimationClipSource";
    public const string GraphTypeName = "Diligent.Animation.Resource.AnimationGraphSource";

    private readonly string m_root;

    public AnimationResourceFixture(string root)
    {
        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);

        AnimationResources.RegisterAll(Serializables);

        Mount = new NativeFileSystem(m_root);
        Serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(Mount, Serializers, "asset", Serializables);
        Manager = new ResourceManager(Database);

        AnimationResources.AddFactories(Manager, Skeletons, Clips, Graphs);
    }

    public SerializableRegistry Serializables { get; } = new SerializableRegistry();

    public NativeFileSystem Mount { get; }

    public SerializerFactory Serializers { get; }

    public ContentDatabase Database { get; }

    public ResourceManager Manager { get; }

    public SkeletonFactory Skeletons { get; } = new SkeletonFactory();

    public AnimationClipFactory Clips { get; } = new AnimationClipFactory();

    public AnimationGraphFactory Graphs { get; } = new AnimationGraphFactory();

    /// A chain of two, the second parented to the first.
    public static void BuildChain(Skeleton skeleton)
    {
        ArgumentNullException.ThrowIfNull(skeleton);

        Bone root = skeleton.Bones[0];
        root.ParentIndex = -1;
        root.Name = "root";
        root.LocalBindPose.Position = new Float3(0, 10, 0);

        Bone child = skeleton.Bones[1];
        child.ParentIndex = 0;
        child.Name = "child";
        child.LocalBindPose.Position = new Float3(0, 5, 0);

        skeleton.BuildNameMap();
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
        skeleton.ComputeInverseBindPoses();
    }

    public void Dispose() => RemoveDirectoryRecursive(m_root);

    public Guid CookSkeleton(string name)
    {
        Skeleton skeleton = new Skeleton(2);
        BuildChain(skeleton);

        SkeletonSource record = new SkeletonSource();
        SkeletonSource.FromSkeleton(skeleton, record);

        Instance instance = Database.RootGroup.CreateInstance(name, SkeletonTypeName)!;
        _ = instance.WriteObject(record);
        return instance.Id;
    }

    public Guid CookClip(string name, float duration = 1.0f, bool looping = true)
    {
        AnimationClip clip = new AnimationClip(name, duration, looping);
        AnimationTrack<Float3> track = clip.GetOrCreatePositionTrack(0);
        track.AddKeyframe(0.0f, new Float3(0, 0, 0));
        track.AddKeyframe(duration, new Float3(0, 10, 0));
        clip.GetOrCreateRotationTrack(1).AddKeyframe(0.0f, Quaternion.Identity);
        clip.AddEvent(duration * 0.5f, "Footstep");

        AnimationClipSource record = new AnimationClipSource();
        AnimationClipSource.FromClip(clip, record);

        Instance instance = Database.RootGroup.CreateInstance(name, ClipTypeName)!;
        _ = instance.WriteObject(record);
        return instance.Id;
    }
}
