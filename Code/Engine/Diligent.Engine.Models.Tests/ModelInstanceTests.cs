using System.Collections.Generic;
using Diligent.Core;
using Diligent.Engine.Animation;
using Diligent.Engine.Render;
using Diligent.Models.Resource;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Models.Tests;

/// A cooked model put into a scene as entities: the hierarchy under one root, a mesh component per
/// meshed node with its own material list, a skinned mesh in its skeleton's space with the root
/// feeding it, and an unskinned mesh under a bone following that bone.
///
/// THE BEEF HAD NO SUITE HERE (Sedulous.Engine.Model shipped one file and no tests), so these
/// cases are the port's own, written against what that file does rather than translated.
public sealed class ModelInstanceTests
{
    /// The hierarchy becomes entities under the root, each where its node sits, and a meshed node
    /// draws its mesh with the material slots its submeshes index.
    [Fact]
    public void TheNodesBecomeEntitiesUnderTheRootAndAMeshedNodeDrawsItsOwnMaterials()
    {
        using ModelStage stage = new ModelStage("scratch_model_instance_nodes");
        ModelManifestSource record = new ModelManifestSource();
        record.MaterialGuid.Add(stage.CookMaterial("steel"));
        record.MaterialGuid.Add(stage.CookMaterial("glass"));

        // Two submeshes: the second one's slot, and one naming a slot nothing resolves.
        ModelStage.AddMesh(record, stage.CookMesh("body"), false, [1, 7]);
        ModelStage.AddNode(record, "root", -1, new Float3(0, 0, 0), -1);
        ModelStage.AddNode(record, "body", 0, new Float3(0, 2, 0), 0);

        ModelResource model = stage.Resolve("cart", record);
        using Scene scene = ModelStage.MakeScene();
        ModelInstance instance = new ModelInstance();
        ModelInstances.Instantiate(scene, model, "cart", new InstantiateOptions(), instance);

        Assert.True(scene.IsValid(instance.Root));
        Assert.Equal("cart", scene.GetEntityName(instance.Root));
        EntityHandle root = scene.FindChildByName(instance.Root, "root");
        Assert.True(scene.IsValid(root));
        EntityHandle body = scene.FindChildByName(root, "body");
        Assert.True(scene.IsValid(body));
        Assert.Equal(new Float3(0, 2, 0), scene.GetLocalTransform(body).Position);

        MeshComponentManager meshes = scene.GetSystem<MeshComponentManager>()!;
        Assert.False(meshes.Has(root));
        Assert.True(meshes.Has(body));
        ref readonly MeshComponent component = ref meshes.Get(body);
        Assert.Same(model.Mesh(0), component.Mesh.Get);
        Assert.Equal(2, component.Materials!.Count);
        Assert.Same(model.Materials[1].Get, component.Materials[0].Get);

        // The slot nothing resolves binds an EMPTY reference rather than shifting the one before
        // it: a submesh keeps its own slot.
        Assert.Null(component.Materials[1].Get);
        Assert.Empty(instance.Skinned);
        Assert.False(instance.Animated);
    }

    /// The root carries the caller's transform, which is how a host fits a model to a size.
    [Fact]
    public void TheRootCarriesTheOptionsTransform()
    {
        using ModelStage stage = new ModelStage("scratch_model_instance_root");
        ModelManifestSource record = new ModelManifestSource();
        ModelStage.AddMesh(record, stage.CookMesh("body"), false, []);
        ModelStage.AddNode(record, "body", -1, new Float3(0, 0, 0), 0);

        ModelResource model = stage.Resolve("prop", record);
        using Scene scene = ModelStage.MakeScene();
        ModelInstance instance = new ModelInstance();
        InstantiateOptions options = new InstantiateOptions
        {
            RootTransform = new Transform(new Float3(3, 0, 0), Quaternion.Identity,
                new Float3(2, 2, 2)),
        };
        ModelInstances.Instantiate(scene, model, "prop", options, instance);

        Transform placed = scene.GetLocalTransform(instance.Root);
        Assert.Equal(new Float3(3, 0, 0), placed.Position);
        Assert.Equal(new Float3(2, 2, 2), placed.Scale);
    }

    /// Without the scene's mesh manager nothing is made at all: the root stays invalid, so a
    /// caller cannot mistake a half placed model for a placed one.
    [Fact]
    public void WithoutTheMeshManagerNothingIsMadeAndTheRootStaysInvalid()
    {
        using ModelStage stage = new ModelStage("scratch_model_instance_bare");
        ModelManifestSource record = new ModelManifestSource();
        ModelStage.AddMesh(record, stage.CookMesh("body"), false, []);
        ModelStage.AddNode(record, "body", -1, new Float3(0, 0, 0), 0);

        ModelResource model = stage.Resolve("prop", record);
        using Scene scene = ModelStage.MakeScene(withMeshes: false);
        ModelInstance instance = new ModelInstance();
        ModelInstances.Instantiate(scene, model, "prop", new InstantiateOptions(), instance);

        Assert.False(scene.IsValid(instance.Root));
        Assert.Empty(instance.Skinned);
    }

    /// A skinned mesh goes into its skeleton's space (under the skeleton's parent node at
    /// identity, wherever the file put the mesh node), and the ROOT gets the one animator feeding
    /// it, playing the model's first clip.
    [Fact]
    public void ASkinnedMeshSitsInItsSkeletonsSpaceAndTheRootFeedsItTheFirstClip()
    {
        using ModelStage stage = new ModelStage("scratch_model_instance_skinned");
        ModelManifestSource record = new ModelManifestSource();
        ModelStage.AddMesh(record, stage.CookSkinnedMesh("skin"), true, []);
        record.SkeletonGuid = stage.CookSkeleton("rig");
        record.AnimationGuid.Add(stage.CookClip("walk"));

        // The rig hangs under the root, and the skinned mesh node sits off to one side: the walk
        // up from it reaches the skeleton's parent, which is node 0.
        ModelStage.AddNode(record, "armature", -1, new Float3(0, 0, 0), -1);
        ModelStage.AddNode(record, "pivot", 0, new Float3(0, 0, 0), -1);
        ModelStage.AddNode(record, "skin", 1, new Float3(5, 5, 5), 0);
        record.SkeletonParentNode = 0;

        ModelResource model = stage.Resolve("hero", record);
        using Scene scene = ModelStage.MakeScene();
        ModelInstance instance = new ModelInstance();
        ModelInstances.Instantiate(scene, model, "hero", new InstantiateOptions(), instance);

        EntityHandle armature = scene.FindChildByName(instance.Root, "armature");
        EntityHandle skin = Assert.Single(instance.Skinned);
        Assert.Equal("skin", scene.GetEntityName(skin));

        // Reparented onto the skeleton's parent node and put at identity: its own place in the
        // file does not move the skin.
        Assert.Equal(armature, scene.GetParent(skin));
        Assert.Equal(new Float3(0, 0, 0), scene.GetLocalTransform(skin).Position);

        SkeletalAnimationComponentManager animators =
            scene.GetSystem<SkeletalAnimationComponentManager>()!;
        Assert.True(animators.Has(instance.Root));
        ref readonly SkeletalAnimationComponent animator = ref animators.Get(instance.Root);
        Assert.Same(model.Skeleton.Get, animator.Skeleton.Get);
        Assert.Same(model.Animations[0].Get, animator.Clip.Get);
        Assert.True(instance.Animated);
        Assert.Equal(scene.GetEntityId(skin), Assert.Single(animator.MeshEntities!).Id);
    }

    /// Asked not to animate, the skinned model STILL gets its animator (the caller may drive it):
    /// it holds the rest pose, with no clip.
    [Fact]
    public void AskedNotToAnimateTheAnimatorIsThereHoldingTheRestPose()
    {
        using ModelStage stage = new ModelStage("scratch_model_instance_rest");
        ModelManifestSource record = new ModelManifestSource();
        ModelStage.AddMesh(record, stage.CookSkinnedMesh("skin"), true, []);
        record.SkeletonGuid = stage.CookSkeleton("rig");
        record.AnimationGuid.Add(stage.CookClip("walk"));
        ModelStage.AddNode(record, "skin", -1, new Float3(0, 0, 0), 0);
        record.SkeletonParentNode = -1;

        ModelResource model = stage.Resolve("hero", record);
        using Scene scene = ModelStage.MakeScene();
        ModelInstance instance = new ModelInstance();
        InstantiateOptions options = new InstantiateOptions { Animate = false };
        ModelInstances.Instantiate(scene, model, "hero", options, instance);

        SkeletalAnimationComponentManager animators =
            scene.GetSystem<SkeletalAnimationComponentManager>()!;
        Assert.True(animators.Has(instance.Root));
        ref readonly SkeletalAnimationComponent animator = ref animators.Get(instance.Root);
        Assert.Same(model.Skeleton.Get, animator.Skeleton.Get);
        Assert.Null(animator.Clip.Get);
        Assert.False(instance.Animated);
    }

    /// An unskinned mesh under a bone node (a sword in a hand) gets ONE bone attachment on the
    /// nearest bone node above it, which moves it with the animation; a second mesh under the same
    /// bone rides the attachment already there.
    [Fact]
    public void AnUnskinnedMeshUnderABoneFollowsThatBoneThroughOneAttachment()
    {
        using ModelStage stage = new ModelStage("scratch_model_instance_attach");
        ModelManifestSource record = new ModelManifestSource();
        ModelStage.AddMesh(record, stage.CookMesh("sword"), false, []);
        ModelStage.AddMesh(record, stage.CookMesh("shield"), false, []);
        ModelStage.AddMesh(record, stage.CookSkinnedMesh("skin"), true, []);
        record.SkeletonGuid = stage.CookSkeleton("rig");

        // root (a bone) / hand (a bone) / sword and shield, plus the skin beside them.
        ModelStage.AddNode(record, "root", -1, new Float3(0, 0, 0), -1);
        ModelStage.AddNode(record, "hand", 0, new Float3(0, 1, 0), -1);
        ModelStage.AddNode(record, "sword", 1, new Float3(0, 0, 1), 0);
        ModelStage.AddNode(record, "shield", 1, new Float3(0, 0, -1), 1);
        ModelStage.AddNode(record, "skin", 0, new Float3(0, 0, 0), 2);
        record.SkeletonParentNode = 0;

        ModelResource model = stage.Resolve("knight", record);
        using Scene scene = ModelStage.MakeScene();
        ModelInstance instance = new ModelInstance();
        ModelInstances.Instantiate(scene, model, "knight", new InstantiateOptions(), instance);

        EntityHandle root = scene.FindChildByName(instance.Root, "root");
        EntityHandle hand = scene.FindChildByName(root, "hand");
        BoneAttachmentComponentManager attachments =
            scene.GetSystem<BoneAttachmentComponentManager>()!;

        // ONE attachment, on the hand, naming the hand bone: the sword and the shield under it
        // both ride it.
        Assert.True(attachments.Has(hand));
        Assert.Equal("hand", attachments.Get(hand).Bone);
        Assert.False(attachments.Has(scene.FindChildByName(hand, "sword")));
        Assert.False(attachments.Has(scene.FindChildByName(hand, "shield")));

        // The skinned mesh is not attached to anything: the animator poses it.
        Assert.Single(instance.Skinned);
        Assert.False(attachments.Has(instance.Skinned[0]));
    }

    /// A node naming a mesh the model does not have, or one whose geometry did not resolve, draws
    /// nothing and takes no component, but its place in the hierarchy stands.
    [Fact]
    public void ANodeWhoseMeshIsNotThereKeepsItsPlaceAndDrawsNothing()
    {
        using ModelStage stage = new ModelStage("scratch_model_instance_missing");
        ModelManifestSource record = new ModelManifestSource();
        ModelStage.AddMesh(record, stage.CookMesh("body"), false, []);
        ModelStage.AddNode(record, "body", -1, new Float3(0, 0, 0), 0);
        ModelStage.AddNode(record, "ghost", 0, new Float3(1, 0, 0), 4);

        ModelResource model = stage.Resolve("prop", record);
        using Scene scene = ModelStage.MakeScene();
        ModelInstance instance = new ModelInstance();
        ModelInstances.Instantiate(scene, model, "prop", new InstantiateOptions(), instance);

        EntityHandle body = scene.FindChildByName(instance.Root, "body");
        EntityHandle ghost = scene.FindChildByName(body, "ghost");
        Assert.True(scene.IsValid(ghost));
        Assert.Equal(new Float3(1, 0, 0), scene.GetLocalTransform(ghost).Position);

        MeshComponentManager meshes = scene.GetSystem<MeshComponentManager>()!;
        Assert.True(meshes.Has(body));
        Assert.False(meshes.Has(ghost));
    }

    /// Instantiated twice into one scene, each model stands on its own root with its own
    /// components: a host previewing two models shares nothing between them.
    [Fact]
    public void TwiceIntoOneSceneEachStandsOnItsOwnRoot()
    {
        using ModelStage stage = new ModelStage("scratch_model_instance_twice");
        ModelManifestSource record = new ModelManifestSource();
        ModelStage.AddMesh(record, stage.CookMesh("body"), false, []);
        ModelStage.AddNode(record, "body", -1, new Float3(0, 0, 0), 0);

        ModelResource model = stage.Resolve("prop", record);
        using Scene scene = ModelStage.MakeScene();
        ModelInstance first = new ModelInstance();
        ModelInstance second = new ModelInstance();
        ModelInstances.Instantiate(scene, model, "left", new InstantiateOptions(), first);
        ModelInstances.Instantiate(scene, model, "right", new InstantiateOptions(), second);

        Assert.NotEqual(first.Root, second.Root);
        MeshComponentManager meshes = scene.GetSystem<MeshComponentManager>()!;
        List<EntityHandle> drawn = [];
        meshes.ForEach((in MeshComponent component, EntityHandle entity) => drawn.Add(entity));
        Assert.Equal(2, drawn.Count);
        foreach (EntityHandle entity in drawn)
        {
            Assert.Same(model.Mesh(0), meshes.Get(entity).Mesh.Get);
        }
    }
}
