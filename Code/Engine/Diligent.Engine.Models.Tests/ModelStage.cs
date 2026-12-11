using System;
using System.Collections.Generic;
using Diligent.Animation;
using Diligent.Animation.Resource;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Engine.Animation;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.Materials.Resource;
using Diligent.Models.Resource;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.VFS;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Engine.Models.Tests;

/// A scratch database that cooks a model manifest and resolves it, and a scene with the managers
/// an instantiated model reaches for.
///
/// Every leaf (mesh, material, skeleton, clip) is cooked and bound through the manager, because
/// what this module does is read a RESOLVED model: a fixture holding the parts directly would
/// measure the walk without the resources it walks.
public sealed class ModelStage : IDisposable
{
    private readonly string m_root;

    public ModelStage(string root)
    {
        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);

        ModelResources.RegisterAll(Serializables);
        GeometryResources.RegisterAll(Serializables);
        AnimationResources.RegisterAll(Serializables);
        MaterialResources.RegisterAll(Serializables);

        Mount = new NativeFileSystem(m_root);
        Serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(Mount, Serializers, "asset", Serializables);
        Manager = new ResourceManager(Database);

        ModelResources.AddFactories(Manager, new ModelFactory());
        Manager.AddFactory(new StaticMeshFactory());
        Manager.AddFactory(new SkinnedMeshFactory());
        Manager.AddFactory(new SkeletonFactory());
        Manager.AddFactory(new AnimationClipFactory());
        Manager.AddFactory(new MaterialFactory());
    }

    public SerializableRegistry Serializables { get; } = new SerializableRegistry();

    public NativeFileSystem Mount { get; }

    public SerializerFactory Serializers { get; }

    public ContentDatabase Database { get; }

    public ResourceManager Manager { get; }

    public Guid CookMesh(string name)
    {
        StaticMeshSource record = new StaticMeshSource();
        StaticMeshSource.FromMesh(Primitives.Cube(1.0f), record);
        return Write(name, "Diligent.Geometry.StaticMeshSource", record);
    }

    /// A skinned cube, every vertex on joint zero: a model's skinned mesh binds a SkinnedMesh, not
    /// a StaticMesh, so a skinned slot has to be cooked as one.
    public Guid CookSkinnedMesh(string name)
    {
        SkinnedMesh mesh = new SkinnedMesh();
        foreach (StaticMeshVertex vertex in Primitives.Cube(1.0f).Vertices)
        {
            mesh.Vertices.Add(vertex);
            mesh.Skinning.Add(VertexSkinning.Create());
        }

        mesh.Bounds = mesh.CalculateBounds();
        mesh.CalculateJointBounds();

        SkinnedMeshSource record = new SkinnedMeshSource();
        SkinnedMeshSource.FromMesh(mesh, record);
        return Write(name, "Diligent.Geometry.SkinnedMeshSource", record);
    }

    public Guid CookMaterial(string name)
    {
        MaterialSource record = new MaterialSource
        {
            Name = name,
            ShaderName = "lit",
        };
        return Write(name, "Diligent.Materials.Resource.MaterialSource", record);
    }

    /// Two bones, `root` and `hand`.
    public Guid CookSkeleton(string name)
    {
        Skeleton skeleton = new Skeleton(2);
        skeleton.Bones[0].ParentIndex = -1;
        skeleton.Bones[0].Name = "root";
        skeleton.Bones[1].ParentIndex = 0;
        skeleton.Bones[1].Name = "hand";
        skeleton.BuildNameMap();
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
        skeleton.ComputeInverseBindPoses();

        SkeletonSource record = new SkeletonSource();
        SkeletonSource.FromSkeleton(skeleton, record);
        return Write(name, "Diligent.Animation.Resource.SkeletonSource", record);
    }

    public Guid CookClip(string name)
    {
        AnimationClip clip = new AnimationClip(name, 1.0f, true);
        clip.GetOrCreatePositionTrack(0).AddKeyframe(0.0f, new Float3(0, 0, 0));
        clip.GetOrCreatePositionTrack(0).AddKeyframe(1.0f, new Float3(0, 1, 0));

        AnimationClipSource record = new AnimationClipSource();
        AnimationClipSource.FromClip(clip, record);
        return Write(name, "Diligent.Animation.Resource.AnimationClipSource", record);
    }

    public ModelResource Resolve(string name, ModelManifestSource record)
    {
        Proxy<ModelResource> model = Manager.Bind<ModelResource>(
            Write(name, "Diligent.Models.Resource.ModelManifestSource", record));
        Xunit.Assert.NotNull(model.Get);
        return model.Get;
    }

    /// A scene with the mesh manager and the animation managers, as a host that puts a model into
    /// a scene has.
    public static Scene MakeScene(bool withMeshes = true, bool withAnimation = true)
    {
        Scene scene = new Scene("models");
        if (withMeshes)
        {
            _ = scene.AddSystem<MeshComponentManager>();
        }

        if (withAnimation)
        {
            AnimationScene.AddAnimationSceneManagers(scene);
        }

        return scene;
    }

    public void Dispose()
    {
        Manager.Dispose();
        _ = RemoveDirectoryRecursive(m_root);
    }

    /// One node on `record`: its name, its parent, where it sits and the mesh it draws.
    public static void AddNode(ModelManifestSource record, string name, int parent,
        Float3 translation, int mesh)
    {
        ArgumentNullException.ThrowIfNull(record);
        record.NodeName.Add(name);
        record.NodeParent.Add(parent);
        record.NodeTranslation.Add(translation);
        record.NodeRotation.Add(Quaternion.Identity);
        record.NodeScale.Add(new Float3(1, 1, 1));
        record.NodeMesh.Add(mesh);
    }

    /// One mesh on `record`: its cooked geometry, whether it is skinned, and the material slots
    /// its submeshes index (empty naming none).
    public static void AddMesh(ModelManifestSource record, Guid mesh, bool skinned,
        ReadOnlySpan<int> slots)
    {
        ArgumentNullException.ThrowIfNull(record);
        record.MeshGuid.Add(mesh);
        record.MeshSkinned.Add(skinned);
        record.MeshMaterial.Add(slots.Length > 0 ? slots[0] : -1);
        record.CollisionGuid.Add(default);
        record.AddMeshMaterialSlots(slots);
    }

    public static List<string> NamesOf(Scene scene, List<EntityHandle> entities)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(entities);

        List<string> names = [];
        foreach (EntityHandle entity in entities)
        {
            names.Add(scene.GetEntityName(entity));
        }

        return names;
    }

    private Guid Write(string name, string typeName, ISerializable record)
    {
        Instance? instance = Database.RootGroup.CreateInstance(name, typeName);
        Xunit.Assert.NotNull(instance);
        _ = instance.WriteObject(record);
        return instance.Id;
    }
}
