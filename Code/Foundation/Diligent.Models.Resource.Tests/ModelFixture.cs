using System;
using Diligent.Animation;
using Diligent.Animation.Resource;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Geometry;
using Diligent.Resource;
using Diligent.VFS;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Models.Resource.Tests;

/// A scratch database and the factories a model's build reaches through.
///
/// The mesh, skeleton and clip factories are all here, because the point of the model
/// factory is partly the EDGES it records mid build: a fixture missing them would test
/// the model in isolation from everything it depends on.
public sealed class ModelFixture : IDisposable
{
    public const string ModelTypeName = "Diligent.Models.Resource.ModelManifestSource";
    public const string MeshTypeName = "Diligent.Geometry.StaticMeshSource";
    public const string SkeletonTypeName = "Diligent.Animation.Resource.SkeletonSource";
    public const string ClipTypeName = "Diligent.Animation.Resource.AnimationClipSource";

    private readonly string m_root;

    public ModelFixture(string root)
    {
        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);

        ModelResources.RegisterAll(Serializables);
        GeometryResources.RegisterAll(Serializables);
        AnimationResources.RegisterAll(Serializables);

        Mount = new NativeFileSystem(m_root);
        Serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(Mount, Serializers, "asset", Serializables);
        Manager = new ResourceManager(Database);

        ModelResources.AddFactories(Manager, Models);
        Manager.AddFactory(Meshes);
        Manager.AddFactory(Skeletons);
        Manager.AddFactory(Clips);
    }

    public SerializableRegistry Serializables { get; } = new SerializableRegistry();

    public NativeFileSystem Mount { get; }

    public SerializerFactory Serializers { get; }

    public ContentDatabase Database { get; }

    public ResourceManager Manager { get; }

    public ModelFactory Models { get; } = new ModelFactory();

    public StaticMeshFactory Meshes { get; } = new StaticMeshFactory();

    public SkeletonFactory Skeletons { get; } = new SkeletonFactory();

    public AnimationClipFactory Clips { get; } = new AnimationClipFactory();

    public void Dispose()
    {
        Manager.Dispose();
        _ = RemoveDirectoryRecursive(m_root);
    }

    public Guid CookMesh(string name)
    {
        StaticMesh mesh = Primitives.Cube(1.0f);

        StaticMeshSource record = new StaticMeshSource();
        StaticMeshSource.FromMesh(mesh, record);

        return Write(name, MeshTypeName, record);
    }

    public Guid CookSkeleton(string name)
    {
        Skeleton skeleton = new Skeleton(2);
        skeleton.Bones[0].ParentIndex = -1;
        skeleton.Bones[0].Name = "root";
        skeleton.Bones[1].ParentIndex = 0;
        skeleton.Bones[1].Name = "child";
        skeleton.BuildNameMap();
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
        skeleton.ComputeInverseBindPoses();

        SkeletonSource record = new SkeletonSource();
        SkeletonSource.FromSkeleton(skeleton, record);

        return Write(name, SkeletonTypeName, record);
    }

    public Guid CookClip(string name)
    {
        AnimationClip clip = new AnimationClip(name, 1.0f, true);
        clip.GetOrCreatePositionTrack(0).AddKeyframe(0.0f, new Float3(0, 0, 0));
        clip.GetOrCreatePositionTrack(0).AddKeyframe(1.0f, new Float3(0, 1, 0));

        AnimationClipSource record = new AnimationClipSource();
        AnimationClipSource.FromClip(clip, record);

        return Write(name, ClipTypeName, record);
    }

    public Guid CookModel(string name, ModelManifestSource record) =>
        Write(name, ModelTypeName, record);

    private Guid Write(string name, string typeName, ISerializable record)
    {
        Instance? instance = Database.RootGroup.CreateInstance(name, typeName);
        Xunit.Assert.NotNull(instance);
        _ = instance.WriteObject(record);
        return instance.Id;
    }
}
