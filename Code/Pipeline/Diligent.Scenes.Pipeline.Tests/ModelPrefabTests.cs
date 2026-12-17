using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Animation.Pipeline;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Engine.Animation;
using Diligent.Engine.Physics;
using Diligent.Engine.Render;
using Diligent.Materials;
using Diligent.ModelImporter;
using Diligent.Models.Resource;
using Diligent.Physics;
using Diligent.Physics.Pipeline;
using Diligent.Resource;
using Diligent.Scenes.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.IO.Path;
using static Diligent.Core.Math;

namespace Diligent.Scenes.Pipeline.Tests;

/// A model manifest becoming a spawnable prefab or a standalone scene beside it, and a regeneration
/// refreshing the same instance.
public sealed class ModelPrefabTests
{
    [Fact]
    public void AManifestBecomesASpawnablePrefabAndRegenerationReusesTheInstance()
    {
        using Fixture fx = new Fixture("scratch_model_prefab_test_db");
        Guid meshStatic = G(0x51, 1);
        Guid meshSkinned = G(0x52, 2);
        Guid matA = G(0x61, 1);
        Guid matB = G(0x62, 2);
        Guid skeleton = G(0x71, 1);
        Guid clip = G(0x72, 1);

        ModelManifestAsset asset = new ModelManifestAsset();
        asset.Manifest.MeshGuid.Add(meshStatic);
        asset.Manifest.MeshGuid.Add(meshSkinned);
        asset.Manifest.MeshSkinned.Add(false);
        asset.Manifest.MeshSkinned.Add(true);
        asset.Manifest.MeshMaterial.Add(1);
        asset.Manifest.MeshMaterial.Add(0);
        asset.Manifest.MaterialGuid.Add(matA);
        asset.Manifest.MaterialGuid.Add(matB);
        asset.Manifest.SkeletonGuid = skeleton;
        asset.Manifest.AnimationGuid.Add(clip);
        AddNode(asset, "Armature", -1, -1, new Float3(0, 0, 0));
        AddNode(asset, "Body", 0, 0, new Float3(1, 2, 3));
        AddNode(asset, "Skin", 0, 1, new Float3(0, 0, 0));

        Group? group = fx.Database.RootGroup.CreateGroup("Fox");
        Assert.NotNull(group);
        Instance? manifest = group.CreateInstance("Fox",
            typeof(ModelManifestAsset).FullName ?? string.Empty);
        Assert.NotNull(manifest);
        Assert.True(manifest.WriteObject(asset).IsOk);

        ModelPrefabResult generated = ModelPrefab.GenerateModelPrefab(manifest);
        Assert.NotNull(generated.Instance);
        Assert.False(generated.Regenerated);
        Assert.Equal("Prefab", generated.Instance.Name);
        Assert.EndsWith(".PrefabDocument", generated.Instance.TypeName,
            StringComparison.Ordinal);
        Guid prefabId = generated.Instance.Id;

        // The payload spawns: the root named after the model, the node tree under it.
        IStream? payload = generated.Instance.ReadData("scene");
        Assert.NotNull(payload);
        try
        {
            using Scene level = new Scene("level");
            MeshComponentManager meshes = level.AddSystem<MeshComponentManager>();
            SkeletalAnimationComponentManager anims =
                level.AddSystem<SkeletalAnimationComponentManager>();
            EntityHandle root = PrefabSpawn.Spawn(level, payload, prefabId);
            Assert.True(root.IsAssigned);
            Assert.Equal("Fox", level.GetEntityName(root));
            EntityHandle armature = level.GetFirstChild(root);
            Assert.True(armature.IsAssigned);
            Assert.Equal("Armature", level.GetEntityName(armature));

            int meshCount = 0;
            bool sawStatic = false;
            bool sawSkinned = false;
            meshes.ForEach((in MeshComponent c, EntityHandle e) =>
            {
                meshCount++;
                if (c.Mesh.Id == meshStatic)
                {
                    sawStatic = true;

                    // The unified material list.
                    Assert.Equal(2, c.Materials!.Count);
                    Assert.Equal(matA, c.Materials![0].Id);
                    Assert.Equal(matB, c.Materials[1].Id);
                    Assert.Equal(1.0f, level.GetLocalTransform(e).Position.X);
                }

                if (c.Mesh.Id == meshSkinned)
                {
                    sawSkinned = true;
                    Assert.Equal(2, c.Materials!.Count);
                }
            });
            Assert.True((meshCount == 2) && sawStatic && sawSkinned);

            // One animator for the whole model, on the root, feeding the skinned mesh only.
            int animCount = 0;
            anims.ForEach((in SkeletalAnimationComponent c, EntityHandle e) =>
            {
                animCount++;
                Assert.Equal(skeleton, c.Skeleton.Id);
                Assert.Equal(clip, c.Clip.Id);
                Assert.Equal(root, e);
                Assert.Single(c.MeshEntities!);
                EntityHandle fed = level.FindEntity(c.MeshEntities![0].Id);
                Assert.True(fed.IsAssigned);
                ref readonly MeshComponent fedMesh = ref meshes.Get(fed);
                Assert.False(Unsafe.IsNullRef(in fedMesh));
                Assert.Equal(meshSkinned, fedMesh.Mesh.Id);
            });
            Assert.Equal(1, animCount);
        }
        finally
        {
            (payload as IDisposable)?.Dispose();
        }

        ModelPrefabResult again = ModelPrefab.GenerateModelPrefab(manifest);
        Assert.NotNull(again.Instance);
        Assert.True(again.Regenerated);
        Assert.Equal(prefabId, again.Instance.Id);
    }

    /// The animator starts on the model's idle, found among the manifest's sibling clips by name,
    /// not on whichever clip sorts first (a kit's "Death" or "Bite_Front").
    [Fact]
    public void TheAnimatorStartsOnTheModelsIdle()
    {
        using Fixture fx = new Fixture("scratch_model_resting_clip_db");
        Group group = fx.Database.RootGroup.CreateGroup("Hero")!;
        Instance manifest = group.CreateInstance("Hero",
            typeof(ModelManifestAsset).FullName ?? string.Empty)!;
        ModelManifestAsset asset = new ModelManifestAsset();
        const string ClipType = "Diligent.Animation.Pipeline.AnimationClipAsset";
        void Clip(byte tag, string name)
        {
            Guid id = G(tag, 1);
            _ = group.CreateInstanceWithId(id, name, ClipType);
            asset.Manifest.AnimationGuid.Add(id);
        }

        Clip(0x81, "Death");
        Clip(0x82, "Idle_Gun");
        Clip(0x83, "Idle");
        Assert.True(ModelPrefab.RestingClip(manifest, asset.Manifest) == 2, "the exact name");
        asset.Manifest.AnimationGuid.RemoveAt(2);
        Assert.True(ModelPrefab.RestingClip(manifest, asset.Manifest) == 1,
            "else one containing it");
        asset.Manifest.AnimationGuid.RemoveAt(1);
        Assert.True(ModelPrefab.RestingClip(manifest, asset.Manifest) == 0, "else the first");
    }

    /// A rigged model without clips still gets its animator, with no clip: a skinned mesh fed
    /// nothing draws its raw vertices, which some files keep lying in their authoring tool's axes,
    /// so the animator feeds it the rig's rest pose. A model without a skeleton gets none.
    [Fact]
    public void ARiggedModelWithoutClipsGetsAnAnimatorWithNoClip()
    {
        using Fixture fx = new Fixture("scratch_model_prefab_rest_pose_db");
        Guid meshSkinned = G(0x52, 1);
        Guid skeleton = G(0x71, 3);
        ModelManifestAsset asset = new ModelManifestAsset();
        asset.Manifest.MeshGuid.Add(meshSkinned);
        asset.Manifest.MeshSkinned.Add(true);
        asset.Manifest.MeshMaterial.Add(-1);
        asset.Manifest.SkeletonGuid = skeleton;
        AddNode(asset, "Armature", -1, -1, new Float3(0, 0, 0));
        AddNode(asset, "Skin", 0, 0, new Float3(0, 0, 0));

        Group group = fx.Database.RootGroup.CreateGroup("Statue")!;
        Instance? manifest = group.CreateInstance("Statue",
            typeof(ModelManifestAsset).FullName ?? string.Empty);
        Assert.NotNull(manifest);
        Assert.True(manifest.WriteObject(asset).IsOk);

        int Animators()
        {
            ModelPrefabResult generated = ModelPrefab.GenerateModelPrefab(manifest);
            Assert.NotNull(generated.Instance);
            IStream? payload = generated.Instance.ReadData("scene");
            Assert.NotNull(payload);
            try
            {
                using Scene level = new Scene("level");
                MeshComponentManager meshes = level.AddSystem<MeshComponentManager>();
                SkeletalAnimationComponentManager anims =
                    level.AddSystem<SkeletalAnimationComponentManager>();
                EntityHandle root = PrefabSpawn.Spawn(level, payload, generated.Instance.Id);
                Assert.True(root.IsAssigned);
                int count = 0;
                anims.ForEach((in SkeletalAnimationComponent c, EntityHandle e) =>
                {
                    count++;
                    Assert.Equal(root, e);
                    Assert.Equal(skeleton, c.Skeleton.Id);
                    Assert.True(c.Clip.Id == Guid.Empty, "no clip: the rest pose");
                    Assert.Single(c.MeshEntities!);
                    ref readonly MeshComponent fed =
                        ref meshes.Get(level.FindEntity(c.MeshEntities![0].Id));
                    Assert.False(Unsafe.IsNullRef(in fed));
                    Assert.Equal(meshSkinned, fed.Mesh.Id);
                });
                return count;
            }
            finally
            {
                (payload as IDisposable)?.Dispose();
            }
        }

        Assert.Equal(1, Animators());

        asset.Manifest.SkeletonGuid = Guid.Empty;
        Assert.True(manifest.WriteObject(asset).IsOk);
        Assert.True(Animators() == 0, "no skeleton, no animator");
    }

    /// A weapon hung under a hand bone stands where the file put it unless something moves it: the
    /// prefab puts one bone attachment on the nearest bone node above each unskinned mesh. Nodes:
    /// Root; Armature; Hips and Hand (bones); Grip (a plain node under the hand); Sword (a static
    /// mesh under the grip); Body (the skinned mesh); Prop (a static mesh under no bone).
    [Fact]
    public void AnUnskinnedMeshUnderABoneGetsAnAttachmentOnThatBonesNode()
    {
        using Fixture fx = new Fixture("scratch_model_prefab_bone_attachment_db");
        AnimationPipeline.RegisterAll(fx.Serializables);
        Group? group = fx.Database.RootGroup.CreateGroup("Knight");
        Assert.NotNull(group);

        SkeletonAsset skeleton = new SkeletonAsset();
        skeleton.Source.BoneName.Add("Hips");
        skeleton.Source.BoneName.Add("Hand");
        skeleton.Source.ParentIndex.Add(-1);
        skeleton.Source.ParentIndex.Add(0);
        Instance? skeletonInstance = group.CreateInstance("skeleton",
            typeof(SkeletonAsset).FullName ?? string.Empty);
        Assert.NotNull(skeletonInstance);
        Assert.True(skeletonInstance.WriteObject(skeleton).IsOk);

        ModelManifestAsset asset = new ModelManifestAsset();

        // The sword, the body, the prop.
        asset.Manifest.MeshGuid.Add(G(0x81, 1));
        asset.Manifest.MeshGuid.Add(G(0x81, 2));
        asset.Manifest.MeshGuid.Add(G(0x81, 3));
        asset.Manifest.MeshSkinned.Add(false);
        asset.Manifest.MeshSkinned.Add(true);
        asset.Manifest.MeshSkinned.Add(false);
        for (int i = 0; i < 3; i++)
        {
            asset.Manifest.MeshMaterial.Add(-1);
        }

        asset.Manifest.SkeletonGuid = skeletonInstance.Id;
        asset.Manifest.SkeletonParentNode = 1;
        AddNode(asset, "Root", -1, -1, new Float3(0, 0, 0));
        AddNode(asset, "Armature", 0, -1, new Float3(0, 0, 0));
        AddNode(asset, "Hips", 1, -1, new Float3(0, 0, 0));
        AddNode(asset, "Hand", 2, -1, new Float3(0, 0, 0));
        AddNode(asset, "Grip", 3, -1, new Float3(0, 0, 0));
        AddNode(asset, "Sword", 4, 0, new Float3(0, 0, 0));
        AddNode(asset, "Body", 0, 1, new Float3(0, 0, 0));
        AddNode(asset, "Prop", 0, 2, new Float3(0, 0, 0));
        Instance? manifest = group.CreateInstance("Knight",
            typeof(ModelManifestAsset).FullName ?? string.Empty);
        Assert.NotNull(manifest);
        Assert.True(manifest.WriteObject(asset).IsOk);

        ModelPrefabResult generated = ModelPrefab.GenerateModelPrefab(manifest);
        Assert.NotNull(generated.Instance);
        IStream? payload = generated.Instance.ReadData("scene");
        Assert.NotNull(payload);
        try
        {
            using Scene level = new Scene("level");
            _ = level.AddSystem<MeshComponentManager>();
            AnimationScene.AddAnimationSceneManagers(level);
            Assert.True(PrefabSpawn.Spawn(level, payload, generated.Instance.Id).IsAssigned);

            BoneAttachmentComponentManager? attachments =
                level.GetSystem<BoneAttachmentComponentManager>();
            Assert.NotNull(attachments);
            EntityHandle hand = level.FindEntityByName("Hand");
            Assert.True(attachments.Has(hand),
                "the nearest bone above the sword (the grip is no bone)");
            Assert.Equal("Hand", attachments.Get(hand).Bone);
            Assert.False(attachments.Has(level.FindEntityByName("Grip")));
            Assert.False(attachments.Has(level.FindEntityByName("Hips")));
            Assert.False(attachments.Has(level.FindEntityByName("Prop")),
                "under no bone: it stays put");
            Assert.False(attachments.Has(level.FindEntityByName("Body")),
                "skinned: the palette moves it");
        }
        finally
        {
            (payload as IDisposable)?.Dispose();
        }
    }

    /// A skin draws in its skeleton's parent's space and glTF ignores a skinned mesh node's own
    /// transform: the prefab puts the mesh entity under that parent at identity, so its world is the
    /// skeleton's model space. Nodes: Root; Armature (moved and turned, the skeleton's parent); Hips
    /// (a joint); Skin (the skinned mesh, a sibling of the armature carrying an offset the file says
    /// to ignore); Rig (a node under the mesh).
    [Fact]
    public void ASkinnedMeshSitsAtIdentityUnderTheSkeletonsParentNode()
    {
        using Fixture fx = new Fixture("scratch_model_prefab_skeleton_space_db");
        int generation = 0;

        // Generates and spawns the model with `skeletonParentNode`; answers the skinned mesh.
        EntityHandle Spawn(Scene level, int skeletonParentNode)
        {
            ModelManifestAsset asset = new ModelManifestAsset();
            ModelManifestSource m = asset.Manifest;
            m.MeshGuid.Add(G(0x52, 7));
            m.MeshSkinned.Add(true);
            m.MeshMaterial.Add(-1);
            m.AddMeshMaterialSlots(default);
            m.SkeletonGuid = G(0x71, 7);
            m.AnimationGuid.Add(G(0x72, 7));
            m.SkeletonParentNode = skeletonParentNode;
            AddNode(asset, "Root", -1, -1, new Float3(0, 0, 0));
            AddNode(asset, "Armature", 0, -1, new Float3(2, 0, 1));
            m.NodeRotation[1] = Quaternion.FromAxisAngle(new Float3(0, 1, 0), 1.5707964f);
            AddNode(asset, "Hips", 1, -1, new Float3(0, 0, 0));
            AddNode(asset, "Skin", 0, 0, new Float3(5, 5, 5));
            AddNode(asset, "Rig", 3, -1, new Float3(0, 0, 0));

            string name = $"Rider{generation++}";
            Group? group = fx.Database.RootGroup.CreateGroup(name);
            Assert.NotNull(group);
            Instance? manifest = group.CreateInstance(name,
                typeof(ModelManifestAsset).FullName ?? string.Empty);
            Assert.NotNull(manifest);
            Assert.True(manifest.WriteObject(asset).IsOk);
            ModelPrefabResult generated = ModelPrefab.GenerateModelPrefab(manifest);
            Assert.NotNull(generated.Instance);
            IStream? payload = generated.Instance.ReadData("scene");
            Assert.NotNull(payload);
            try
            {
                _ = level.AddSystem<MeshComponentManager>();
                _ = level.AddSystem<SkeletalAnimationComponentManager>();
                Assert.True(PrefabSpawn.Spawn(level, payload, generated.Instance.Id)
                    .IsAssigned);
                level.UpdateTransforms();
                EntityHandle skin = level.FindEntityByName("Skin");
                Assert.True(skin.IsAssigned);
                return skin;
            }
            finally
            {
                (payload as IDisposable)?.Dispose();
            }
        }

        // Under the armature: the mesh's world is the armature's.
        {
            using Scene level = new Scene("level");
            EntityHandle skin = Spawn(level, 1);
            EntityHandle armature = level.FindEntityByName("Armature");
            Assert.Equal(armature, level.GetParent(skin));
            Assert.Equal(new Float3(0, 0, 0), level.GetLocalTransform(skin).Position);
            Assert.True(SameMatrix(level.GetWorldMatrix(skin),
                level.GetWorldMatrix(armature)));

            // The armature itself keeps the file's placement.
            Assert.Equal(2.0f, level.GetLocalTransform(armature).Position.X);
        }

        // A skeleton with no parent: the mesh sits on the prefab root.
        {
            using Scene level = new Scene("level");
            EntityHandle skin = Spawn(level, -1);
            EntityHandle root = level.GetParent(level.FindEntityByName("Root"));
            Assert.Equal(root, level.GetParent(skin));
            Assert.Equal(0.0f, level.GetLocalTransform(skin).Position.Y);
        }

        // A manifest from before the parent was recorded keeps the file's placement.
        {
            using Scene level = new Scene("level");
            EntityHandle skin = Spawn(level, -2);
            Assert.Equal(level.FindEntityByName("Root"), level.GetParent(skin));
            Assert.Equal(5.0f, level.GetLocalTransform(skin).Position.Y);
        }

        // A parent under the mesh itself is left alone: no cycle.
        {
            using Scene level = new Scene("level");
            EntityHandle skin = Spawn(level, 4);
            Assert.Equal(level.FindEntityByName("Root"), level.GetParent(skin));
            Assert.Equal(skin, level.GetParent(level.FindEntityByName("Rig")));
        }
    }

    /// A manifest that records slots binds only what each mesh draws, and a mesh whose parts name no
    /// material (an empty entry) binds none: the default material draws it, not the model's first.
    [Fact]
    public void ASlottedMeshBindsOnlyItsOwnMaterials()
    {
        using Fixture fx = new Fixture("scratch_model_prefab_slot_db");
        Guid meshNarrow = G(0x53, 1);
        Guid meshWhole = G(0x54, 2);
        Guid matA = G(0x61, 1);
        Guid matB = G(0x62, 2);
        Guid matC = G(0x63, 3);

        ModelManifestAsset asset = new ModelManifestAsset();
        ModelManifestSource m = asset.Manifest;
        m.MeshGuid.Add(meshNarrow);
        m.MeshGuid.Add(meshWhole);
        m.MeshSkinned.Add(false);
        m.MeshSkinned.Add(false);
        m.MaterialGuid.Add(matA);
        m.MaterialGuid.Add(matB);
        m.MaterialGuid.Add(matC);

        // The third material, then the first.
        m.AddMeshMaterialSlots([2, 0]);

        // The second's parts name no material.
        m.AddMeshMaterialSlots(default);
        AddNode(asset, "Root", -1, -1, new Float3(0, 0, 0));
        AddNode(asset, "Narrow", 0, 0, new Float3(0, 0, 0));
        AddNode(asset, "Whole", 0, 1, new Float3(0, 0, 0));

        Group? group = fx.Database.RootGroup.CreateGroup("Slots");
        Assert.NotNull(group);
        Instance? manifest = group.CreateInstance("Slots",
            typeof(ModelManifestAsset).FullName ?? string.Empty);
        Assert.NotNull(manifest);
        Assert.True(manifest.WriteObject(asset).IsOk);

        ModelPrefabResult generated = ModelPrefab.GenerateModelPrefab(manifest);
        Assert.NotNull(generated.Instance);
        IStream? payload = generated.Instance.ReadData("scene");
        Assert.NotNull(payload);
        try
        {
            using Scene level = new Scene("level");
            MeshComponentManager meshes = level.AddSystem<MeshComponentManager>();
            Assert.True(PrefabSpawn.Spawn(level, payload, generated.Instance.Id).IsAssigned);

            bool sawNarrow = false;
            bool sawWhole = false;
            meshes.ForEach((in MeshComponent c, EntityHandle e) =>
            {
                if (c.Mesh.Id == meshNarrow)
                {
                    sawNarrow = true;

                    // The slots in their own order, which is what its submeshes index.
                    Assert.Equal(2, c.Materials!.Count);
                    Assert.Equal(matC, c.Materials[0].Id);
                    Assert.Equal(matA, c.Materials[1].Id);
                }

                if (c.Mesh.Id == meshWhole)
                {
                    sawWhole = true;
                    Assert.True((c.Materials == null) || (c.Materials.Count == 0),
                        "no material named: none bound");
                }
            });
            Assert.True(sawNarrow && sawWhole);
        }
        finally
        {
            (payload as IDisposable)?.Dispose();
        }
    }

    [Fact]
    public void RegenerationKeepsEachEntitysGuidWhereItsNodeStillSits()
    {
        // A scene's placed instance of the prefab refers to its members by these guids: fresh ones
        // on every re-import left each placed model referring to nothing.
        using Fixture fx = new Fixture("scratch_model_kept_ids_test_db");
        Group? group = fx.Database.RootGroup.CreateGroup("Lamp");
        Assert.NotNull(group);
        Instance? manifest = group.CreateInstance("Lamp",
            typeof(ModelManifestAsset).FullName ?? string.Empty);
        Assert.NotNull(manifest);
        Assert.True(manifest.WriteObject(KeptIdsModel("Body")).IsOk);

        ModelPrefabResult first = ModelPrefab.GenerateModelPrefab(manifest);
        Assert.NotNull(first.Instance);
        ModelPrefabResult firstScene = ModelPrefab.GenerateModelScene(manifest);
        Assert.NotNull(firstScene.Instance);
        Dictionary<string, Guid> before = ModelPrefab.PrefabEntityIds(first.Instance);
        Dictionary<string, Guid> sceneBefore = ModelPrefab.SceneEntityIds(firstScene.Instance);
        Assert.Equal(5, before.Count); // the root, Root, both Leafs and Body
        Assert.NotEqual(before["/Root/Leaf"], before["/Root/Leaf#1"]);

        // Re-import unchanged: every entity keeps its guid, in the prefab and the scene.
        ModelPrefabResult again = ModelPrefab.GenerateModelPrefab(manifest);
        Assert.NotNull(again.Instance);
        Assert.True(again.Regenerated);
        ModelPrefabResult sceneAgain = ModelPrefab.GenerateModelScene(manifest);
        Assert.NotNull(sceneAgain.Instance);
        Assert.Equal(before, ModelPrefab.PrefabEntityIds(again.Instance));
        Assert.Equal(sceneBefore, ModelPrefab.SceneEntityIds(sceneAgain.Instance));

        // A renamed node is a new place: it gets a fresh guid, and the rest keep theirs.
        Assert.True(manifest.WriteObject(KeptIdsModel("Torso")).IsOk);
        ModelPrefabResult renamed = ModelPrefab.GenerateModelPrefab(manifest);
        Assert.NotNull(renamed.Instance);
        Dictionary<string, Guid> moved = ModelPrefab.PrefabEntityIds(renamed.Instance);
        Assert.NotEqual(before["/Root/Body"], moved["/Root/Torso"]);
        Assert.Equal(before[string.Empty], moved[string.Empty]);
        Assert.Equal(before["/Root/Leaf#1"], moved["/Root/Leaf#1"]);
    }

    [Fact]
    public void AManifestBecomesAStandaloneSceneAndRegenerationReusesTheInstance()
    {
        using Fixture fx = new Fixture("scratch_model_scene_test_db");
        Guid meshStatic = G(0x51, 1);
        Guid matA = G(0x61, 1);
        ModelManifestAsset asset = new ModelManifestAsset();
        asset.Manifest.MeshGuid.Add(meshStatic);
        asset.Manifest.MeshSkinned.Add(false);
        asset.Manifest.MaterialGuid.Add(matA);
        AddNode(asset, "Root", -1, -1, new Float3(0, 0, 0));
        AddNode(asset, "Body", 0, 0, new Float3(4, 5, 6));

        Group? group = fx.Database.RootGroup.CreateGroup("Crate");
        Assert.NotNull(group);
        Instance? manifest = group.CreateInstance("Crate",
            typeof(ModelManifestAsset).FullName ?? string.Empty);
        Assert.NotNull(manifest);
        Assert.True(manifest.WriteObject(asset).IsOk);

        ModelPrefabResult generated = ModelPrefab.GenerateModelScene(manifest);
        Assert.NotNull(generated.Instance);
        Assert.False(generated.Regenerated);
        Assert.Equal("Scene", generated.Instance.Name);
        Assert.EndsWith(".SceneDocument", generated.Instance.TypeName, StringComparison.Ordinal);
        Guid sceneId = generated.Instance.Id;

        SceneDocument? sd = generated.Instance.ReadObject() as SceneDocument;
        Assert.NotNull(sd);
        Assert.Equal("Crate", sd.Name);

        using Scene loaded = new Scene();
        MeshComponentManager meshes = loaded.AddSystem<MeshComponentManager>();
        _ = loaded.AddSystem<SkeletalAnimationComponentManager>();
        Assert.True(SceneStorage.LoadScene(generated.Instance, loaded).IsOk);

        // The Crate root, Root, Body; nothing auto added.
        Assert.Equal(3u, loaded.EntityCount);

        Assert.True(loaded.FindEntityByName("Crate").IsAssigned);
        EntityHandle body = loaded.FindEntityByName("Body");
        Assert.True(body.IsAssigned);
        Assert.Equal(4.0f, loaded.GetLocalTransform(body).Position.X);

        int meshCount = 0;
        meshes.ForEach((in MeshComponent c, EntityHandle e) =>
        {
            meshCount++;
            Assert.Equal(meshStatic, c.Mesh.Id);
            Assert.Single(c.Materials!);
            Assert.Equal(matA, c.Materials![0].Id);
        });
        Assert.Equal(1, meshCount);

        ModelPrefabResult regen = ModelPrefab.GenerateModelScene(manifest);
        Assert.NotNull(regen.Instance);
        Assert.True(regen.Regenerated);
        Assert.Equal(sceneId, regen.Instance.Id);
    }

    /// A mesh binds its own material slots, the whole list only in a manifest recording none: the
    /// rule the prefab and the editor's model thumbnail share (ModelPrefab.BindMeshMaterials).
    [Fact]
    public void AMeshBindsItsOwnMaterialSlotsTheWholeListOnlyWhenTheManifestRecordsNone()
    {
        ModelManifestSource manifest = new ModelManifestSource();
        Guid a = new Guid(1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        Guid b = new Guid(2, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        Guid c = new Guid(3, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        manifest.MaterialGuid.Add(a);
        manifest.MaterialGuid.Add(b);
        manifest.MaterialGuid.Add(c);

        // 7 is out of range: nil, never another mesh's material.
        manifest.AddMeshMaterialSlots([2, 0, 7]);
        manifest.AddMeshMaterialSlots(default);

        List<Ref<Material>> ids = [];
        ModelPrefab.BindMeshMaterials(manifest, 0, ids);
        Assert.Equal(3, ids.Count);
        Assert.True(ids[0].Id == c, "submesh 0 draws slot 0, the model's third material");
        Assert.Equal(a, ids[1].Id);
        Assert.Equal(Guid.Empty, ids[2].Id);

        // A mesh whose parts name no material (a shadow plane) binds none: the default material
        // draws it, not the model's first (the plane drew the character's texture).
        ids.Clear();
        ModelPrefab.BindMeshMaterials(manifest, 1, ids);
        Assert.Empty(ids);
        ids.Clear();
        ModelPrefab.BindMeshMaterials(manifest, 5, ids);
        Assert.Empty(ids);

        // A manifest recording no slot lists at all cooked model wide submesh indices: the whole
        // list.
        manifest.MeshSlotStart.Clear();
        manifest.MeshSlotCount.Clear();
        manifest.MeshMaterialSlot.Clear();
        ids.Clear();
        ModelPrefab.BindMeshMaterials(manifest, 1, ids);
        Assert.True((ids.Count == 3) && (ids[0].Id == a));
    }

    /// What a contributor recorded becomes what it builds; a record of one not registered (a
    /// plugin turned off) is left out of the prefab and kept in the manifest.
    [Fact]
    public void AContributorsRecordsBecomeWhatItBuildsOneNotRegisteredIsLeftOutAndKept()
    {
        using Fixture fx = new Fixture("scratch_model_prefab_contributors_db");
        Group? group = fx.Database.RootGroup.CreateGroup("Crate");
        Assert.NotNull(group);

        // Three static meshes: the first and the third with a collision shape, the second with a
        // record of a contributor that is not registered.
        Guid shapeA = G(0x91, 1);
        Guid shapeC = G(0x93, 3);
        ModelManifestAsset asset = new ModelManifestAsset();
        for (int i = 0; i < 3; i++)
        {
            asset.Manifest.MeshGuid.Add(G(0x51, (byte)(i + 1)));
            asset.Manifest.MeshSkinned.Add(false);
            asset.Manifest.MeshMaterial.Add(-1);
        }

        asset.Manifest.AddExtra(PhysicsModelContributors.Id, 0, shapeA);
        asset.Manifest.AddExtra("test.absent", 1, G(0x92, 2));
        asset.Manifest.AddExtra(PhysicsModelContributors.Id, 2, shapeC);
        AddNode(asset, "Root", -1, -1, new Float3(0, 0, 0));
        AddNode(asset, "A", 0, 0, new Float3(0, 0, 0));
        AddNode(asset, "B", 0, 1, new Float3(0, 0, 0));
        AddNode(asset, "C", 0, 2, new Float3(0, 0, 0));
        Instance? manifest = group.CreateInstance("Crate",
            typeof(ModelManifestAsset).FullName ?? string.Empty);
        Assert.NotNull(manifest);
        Assert.True(manifest.WriteObject(asset).IsOk);

        // Without physics (whatever ran before registered it): nothing of it in the prefab, and
        // the manifest keeps its records.
        PhysicsModelContributors.Unregister();
        try
        {
            SpawnedPhysics none = SpawnPhysics(manifest);
            Assert.Equal(0, none.ColliderCount);
            Assert.Equal(0, none.BodyCount);
            ModelManifestAsset? kept = manifest.ReadObject() as ModelManifestAsset;
            Assert.NotNull(kept);
            Assert.Equal(3, kept.Manifest.ExtraCount);

            // With physics: each node drawing a shape's mesh gets a collider of it, built once,
            // and the root one static body; the other contributor's record is still left alone.
            PhysicsModelContributors.Register();
            SpawnedPhysics built = SpawnPhysics(manifest);
            Assert.Equal(2, built.ColliderCount);
            Assert.True(built.ColliderShape == shapeC, "the last collider seen: C's");
            Assert.Equal("C", built.ColliderNode);
            Assert.Equal(1, built.BodyCount);
            Assert.True(built.BodyOnRoot);
        }
        finally
        {
            PhysicsModelContributors.Unregister();
        }
    }

    // The prefab's colliders and bodies, spawned into a level: how many, the one collider's shape
    // and node, and whether the body is the root's and static.
    private static SpawnedPhysics SpawnPhysics(Instance manifest)
    {
        SpawnedPhysics seen = new SpawnedPhysics();
        ModelPrefabResult generated = ModelPrefab.GenerateModelPrefab(manifest);
        Assert.NotNull(generated.Instance);
        IStream? payload = generated.Instance.ReadData("scene");
        Assert.NotNull(payload);
        try
        {
            using Scene level = new Scene("level");
            _ = level.AddSystem<MeshComponentManager>();
            ColliderComponentManager colliders = level.AddSystem<ColliderComponentManager>();
            RigidBodyComponentManager bodies = level.AddSystem<RigidBodyComponentManager>();
            EntityHandle root = PrefabSpawn.Spawn(level, payload, generated.Instance.Id);
            Assert.True(root.IsAssigned);
            colliders.ForEach((in ColliderComponent c, EntityHandle e) =>
            {
                seen.ColliderCount++;
                seen.ColliderShape = c.CollisionShape.Id;
                seen.ColliderNode = level.GetEntityName(e);
            });
            bodies.ForEach((in RigidBodyComponent b, EntityHandle e) =>
            {
                seen.BodyCount++;
                seen.BodyOnRoot = (e == root) && (b.Motion == MotionKind.Static);
            });
        }
        finally
        {
            (payload as IDisposable)?.Dispose();
        }

        return seen;
    }

    private static Guid G(byte a, byte b) => new Guid(a, 0, 0, 0, 0, 0, 0, 0, 0, 0, b);

    /// A model of Root over two same named Leaf nodes and a Body mesh node, Body named `body`.
    private static ModelManifestAsset KeptIdsModel(string body)
    {
        ModelManifestAsset asset = new ModelManifestAsset();
        asset.Manifest.MeshGuid.Add(G(0x51, 1));
        asset.Manifest.MeshSkinned.Add(false);
        asset.Manifest.MaterialGuid.Add(G(0x61, 1));
        AddNode(asset, "Root", -1, -1, new Float3(0, 0, 0));
        AddNode(asset, "Leaf", 0, -1, new Float3(0, 0, 0));
        AddNode(asset, "Leaf", 0, -1, new Float3(0, 0, 0));
        AddNode(asset, body, 0, 0, new Float3(0, 0, 0));
        return asset;
    }

    private static void AddNode(ModelManifestAsset asset, string name, int parent, int mesh,
        Float3 position)
    {
        ModelManifestSource m = asset.Manifest;
        m.NodeName.Add(name);
        m.NodeParent.Add(parent);
        m.NodeTranslation.Add(position);
        m.NodeRotation.Add(Quaternion.Identity);
        m.NodeScale.Add(new Float3(1, 1, 1));
        m.NodeMesh.Add(mesh);
    }

    private static bool SameMatrix(Float4x4 a, Float4x4 b)
    {
        for (int r = 0; r < 4; r++)
        {
            for (int c = 0; c < 4; c++)
            {
                if (Abs(a[r, c] - b[r, c]) > 1e-5f)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private sealed class SpawnedPhysics
    {
        public int ColliderCount;

        public int BodyCount;

        public Guid ColliderShape;

        public string ColliderNode = string.Empty;

        public bool BodyOnRoot;
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string m_root;

        public Fixture(string name)
        {
            m_root = Join(CurrentDirectory, name);
            _ = RemoveDirectoryRecursive(m_root);
            _ = CreateDirectory(m_root);
            SceneResources.RegisterAll(Serializables);
            ModelImporterPipeline.RegisterAll(Serializables);
            Mount = new NativeFileSystem(m_root);
            Factory = (stream, mode) => new BinarySerializerContext(stream, mode);
            Database = new ContentDatabase(Mount, Factory, "asset", Serializables);
        }

        public NativeFileSystem Mount { get; }

        public SerializerFactory Factory { get; }

        public SerializableRegistry Serializables { get; } = new SerializableRegistry();

        public ContentDatabase Database { get; }

        public void Dispose() => _ = RemoveDirectoryRecursive(m_root);
    }
}
