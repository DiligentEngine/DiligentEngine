using System;
using System.Collections.Generic;
using System.Threading;
using Diligent.Animation;
using Diligent.Animation.Resource;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Geometry;
using Diligent.Materials.Resource;
using Diligent.Models;
using Diligent.Models.Resource;
using Diligent.Resource;
using Diligent.Textures.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.IO.Path;
using static Diligent.Core.Math;

namespace Diligent.ModelImporter.Tests;

/// The direct cook: a loaded model straight into cooked resources, and back out through the
/// resource system.
///
/// The chain end to end, because each half can be right on its own and still not meet: a converter
/// that writes a mesh the factory cannot read passes every converter case there is.
///
/// The Beef's cases called the cook with NO token where they did not mean to cancel; here that is
/// the test's own token, which is never cancelled while the case runs (xUnit asks for it).
[Collection("ModelImporter")]
public sealed class ModelCookTests
{
    /// A cooked model binds back as a hierarchy whose meshes carry real geometry, whose skinned mesh
    /// is skinned, and whose clips have a duration.
    ///
    /// No material or texture factory here on purpose: a model resolves what it can and leaves the
    /// rest empty, so the geometry half of the chain is measured on its own.
    [Fact]
    public void ACookedModelBindsBackAsItsHierarchy()
    {
        using Fixture fixture = new Fixture("scratch_model_cook");

        Models.Model model = new Models.Model();
        ModelFixture.Character(model);

        Result<Guid> cooked = ModelCook.Cook(model, fixture.Database, "Character",
            TestContext.Current.CancellationToken);
        Assert.True(cooked.IsOk);
        Guid manifestId = cooked.Value;
        Assert.NotEqual(Guid.Empty, manifestId);

        Proxy<ModelResource> bound = fixture.Manager.Bind<ModelResource>(manifestId);
        ModelResource? resource = bound.Get;
        Assert.NotNull(resource);

        Assert.Equal(4, resource.Nodes.Count);
        Assert.Equal(2, resource.Meshes.Count);
        Assert.True(resource.MeshSkinned[0]);
        Assert.False(resource.MeshSkinned[1]);

        // Every node that names a mesh resolves to one with geometry in it.
        bool sawMesh = false;
        foreach (ModelNode node in resource.Nodes)
        {
            if ((node.MeshIndex < 0) || (node.MeshIndex >= resource.Meshes.Count))
            {
                continue;
            }

            StaticMesh? mesh = resource.Mesh(node.MeshIndex);
            Assert.NotNull(mesh);
            Assert.True(mesh.VertexCount > 0);
            Assert.True(mesh.IndexCount > 0);
            sawMesh = true;
        }

        Assert.True(sawMesh);

        // The skin came through as a skeleton with bones, and its clip has a length.
        Skeleton? skeleton = resource.Skeleton.Get;
        Assert.NotNull(skeleton);
        Assert.True(skeleton.BoneCount > 0);
        Assert.Single(resource.Animations);
        AnimationClip? clip = resource.Animations[0].Get;
        Assert.NotNull(clip);
        Assert.True(clip.Duration > 0.0f);
    }

    /// A mesh, a texture and a material of one name all cook (some exports name them alike).
    ///
    /// The direct cook named meshes, clips, the skeleton and the manifest without making them
    /// unique: a mesh called as its texture was handed the texture's instance and the model came
    /// without its body.
    [Fact]
    public void AMeshATextureAndAMaterialOfOneNameAllCook()
    {
        using Fixture fixture = new Fixture("scratch_model_cook_names");

        Models.Model model = new Models.Model();
        ModelFixture.Character(model);

        // The occlusion texture has no file, so its cooked name is its own: give the first mesh and
        // the material the same.
        Assert.True((model.Textures.Length > 1) && (model.Textures[1].Uri.Length == 0));
        string shared = model.Textures[1].Name;
        model.Meshes[0].Name = shared;
        model.Materials[0].Name = shared;

        Result<Guid> cooked = ModelCook.Cook(model, fixture.Database, "Character",
            TestContext.Current.CancellationToken);
        Assert.True(cooked.IsOk);
        Proxy<ModelResource> bound = fixture.Manager.Bind<ModelResource>(cooked.Value);
        ModelResource? resource = bound.Get;
        Assert.NotNull(resource);
        Assert.Equal(model.Meshes.Length, resource.Meshes.Count);
        for (int i = 0; i < resource.Meshes.Count; i++)
        {
            StaticMesh? mesh = resource.Mesh(i);
            Assert.True(mesh != null, "every mesh cooked as its own instance");
            Assert.True(mesh.VertexCount > 0);
        }

        // And the texture kept its instance, a texture still.
        Instance? texture = fixture.Database.RootGroup.GetInstance($"Character.{shared}");
        Assert.NotNull(texture);
        Assert.Equal("Diligent.Textures.Resource.TextureResource", texture.TypeName);
    }

    /// Each mesh keeps its material slots, the materials its submeshes index.
    ///
    /// A cooked submesh's material index is a position in its mesh's own slots, and the bound model
    /// dropped them, so a runtime user (the samples) bound the model's whole list to every mesh and
    /// drew a sample character's face and eyes in the wrong materials. The model keeps them now, and
    /// MeshMaterialIndices gives the model's material each slot is.
    [Fact]
    public void EachMeshKeepsItsMaterialSlotsTheMaterialsItsSubmeshesIndex()
    {
        string dataRoot = DataRoot.FindDataRoot();
        if (dataRoot.Length == 0)
        {
            return;
        }

        string path = Join(dataRoot,
            "Samples/Models/QuaterniusCharacter/glTF/Character.gltf");

        using Fixture fixture = new Fixture("scratch_model_slots");
        Models.Model model = new Models.Model();
        Assert.True(ModelFileLoad.Load(path, model) == ModelLoadResult.Ok,
            "the character loaded");
        Result<Guid> cooked = ModelCook.Cook(model, fixture.Database, "Character",
            TestContext.Current.CancellationToken);
        Assert.True(cooked.IsOk);

        ModelResource? resource = fixture.Manager.Bind<ModelResource>(cooked.Value).Get;
        Assert.NotNull(resource);
        Assert.True(resource.MeshSlotStart.Count == resource.Meshes.Count,
            "a slot run per mesh");

        // Every mesh's submeshes index within its own list, and its list names the model's
        // materials.
        bool sawSeveral = false;
        List<int> indices = [];
        for (int m = 0; m < resource.Meshes.Count; m++)
        {
            StaticMesh? mesh = resource.Mesh(m);
            Assert.NotNull(mesh);
            resource.MeshMaterialIndices(m, indices);
            Assert.NotEmpty(indices);
            sawSeveral |= indices.Count > 1;
            foreach (int index in indices)
            {
                Assert.True((index >= 0) && (index < resource.Materials.Count));
            }

            foreach (SubMesh sub in mesh.SubMeshes)
            {
                Assert.True(sub.MaterialIndex < indices.Count,
                    "a submesh indexes within its mesh's list");
            }
        }

        Assert.True(sawSeveral, "the character's body draws several of its materials");
    }

    /// Told to stop, a cook returns Cancelled and makes no model; untold, it cooks. It leaves the
    /// model's own bounds alone: the manifest's box is worked out from the meshes'.
    [Fact]
    public void ToldToStopItReturnsCancelledAndMakesNoModelUntoldItCooks()
    {
        using Fixture fixture = new Fixture("scratch_model_cook_cancel");
        Models.Model model = new Models.Model();
        ModelFixture.Character(model);
        AABB bounds = model.Bounds;

        // What a cook must not write over.
        model.Bounds = new AABB(new Float3(-9.0f, -9.0f, -9.0f), new Float3(9.0f, 9.0f, 9.0f));

        using CancellationTokenSource cancel = new CancellationTokenSource();
        cancel.Cancel();
        Result<Guid> stopped = ModelCook.Cook(model, fixture.Database, "Character",
            cancel.Token);
        Assert.False(stopped.IsOk);
        Assert.Equal(ErrorCode.Cancelled, stopped.Error);

        Result<Guid> cooked = ModelCook.Cook(model, fixture.Database, "Character",
            TestContext.Current.CancellationToken);
        Assert.True(cooked.IsOk);
        Assert.NotEqual(Guid.Empty, cooked.Value);
        Assert.True(model.Bounds.Max.X == 9.0f, "the model only read");
        Proxy<ModelResource> manifest = fixture.Manager.Bind<ModelResource>(cooked.Value);
        ModelResource? bound = manifest.Get;
        Assert.NotNull(bound);
        Assert.True(NearlyEqual(bound.BoundsMax.X, bounds.Max.X),
            "the box from the meshes'");
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string m_root;

        public Fixture(string root)
        {
            m_root = root;
            _ = RemoveDirectoryRecursive(m_root);
            _ = CreateDirectory(m_root);

            ModelResources.RegisterAll();
            GeometryResources.RegisterAll();
            AnimationResources.RegisterAll();
            MaterialResources.RegisterAll();
            TextureResources.RegisterAll();

            Mount = new NativeFileSystem(m_root);
            Serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
            Database = new ContentDatabase(Mount, Serializers, "asset");
            Manager = new ResourceManager(Database);

            Manager.AddFactory(Models);
            Manager.AddFactory(Meshes);
            Manager.AddFactory(Skinned);
            Manager.AddFactory(Skeletons);
            Manager.AddFactory(Clips);
        }

        public NativeFileSystem Mount { get; }

        public SerializerFactory Serializers { get; }

        public ContentDatabase Database { get; }

        public ResourceManager Manager { get; }

        public ModelFactory Models { get; } = new ModelFactory();

        public StaticMeshFactory Meshes { get; } = new StaticMeshFactory();

        public SkinnedMeshFactory Skinned { get; } = new SkinnedMeshFactory();

        public SkeletonFactory Skeletons { get; } = new SkeletonFactory();

        public AnimationClipFactory Clips { get; } = new AnimationClipFactory();

        public void Dispose()
        {
            Manager.Dispose();
            _ = RemoveDirectoryRecursive(m_root);
        }
    }
}
