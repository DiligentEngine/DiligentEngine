using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Engine.Animation;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Models.Resource;
using Diligent.Scenes;

namespace Diligent.Engine.Models;

// A cooked model (ModelResource) put into a scene as entities, outside any project's prefabs: what a
// host that cooks a model file at run time does with it (the import window's model preview). One
// entity per model node under a root, and a mesh component per node with a mesh (its own material
// list, from the manifest's slots). When the model is skinned, the root gets a skeletal animation
// component feeding its skinned meshes: the first clip playing, or none (the rig's rest pose; a
// skinned mesh fed nothing draws its raw vertices). Each unskinned mesh gets a bone attachment on
// the nearest bone node above it, which moves it with the animation (ModelPlacement.RigidMeshBone).
// A skinned mesh sits in its skeleton's space, as the project's model prefab puts it
// (ModelPlacement.SkinnedMeshParent). The model's resources stay alive while the caller keeps them.

/// What ModelInstances.Instantiate made: the root every node hangs from, the entities with a skinned
/// mesh, and whether the root plays a clip.
public sealed class ModelInstance
{
    public EntityHandle Root = EntityHandle.Invalid;

    public List<EntityHandle> Skinned { get; } = [];

    public bool Animated;
}

public struct InstantiateOptions
{
    /// The root's own transform (its scale fits the model to a size, as the caller wants).
    public Transform RootTransform = new Transform();

    /// The root's skeletal animation component plays the first clip (a skinned model with clips);
    /// off, it holds the rest pose. Either way a skinned model gets the component, which the caller
    /// may drive itself.
    public bool Animate = true;

    public InstantiateOptions()
    {
    }
}

public static class ModelInstances
{
    /// Puts `model` into `scene` under a new root named `name`, into `outInstance`. Needs the
    /// scene's mesh component manager (and the skeletal animation one to animate); without the mesh
    /// manager it makes nothing and the root stays invalid.
    public static void Instantiate(Scene scene, ModelResource model, string name,
        InstantiateOptions options, ModelInstance outInstance)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(outInstance);

        MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();
        if (meshes == null)
        {
            return;
        }

        outInstance.Root = scene.CreateEntity(name);
        scene.SetLocalTransform(outInstance.Root, options.RootTransform);

        List<EntityHandle> entities = [];
        foreach (ModelNode node in model.Nodes)
        {
            EntityHandle entity = scene.CreateEntity(node.Name);
            scene.SetLocalTransform(entity, node.LocalTransform);
            entities.Add(entity);
        }

        List<int> slots = [];
        List<Material?> materials = [];
        for (int i = 0; i < model.Nodes.Count; i++)
        {
            ModelNode node = model.Nodes[i];
            bool hasParent = (node.ParentIndex >= 0) && (node.ParentIndex < entities.Count);
            scene.SetParent(entities[i], hasParent
                ? entities[node.ParentIndex]
                : outInstance.Root);
            if ((node.MeshIndex < 0) || (node.MeshIndex >= model.Meshes.Count))
            {
                continue;
            }

            StaticMesh? mesh = model.Mesh(node.MeshIndex);
            if (mesh == null)
            {
                continue;
            }

            ref MeshComponent component = ref meshes.Add(entities[i]);
            component.Mesh.SetDirect(mesh);
            component.Color = new Color(1.0f, 1.0f, 1.0f, 1.0f);

            // The mesh's own material list: its submeshes index it, slot 0 covering anything out of
            // range.
            model.MeshMaterialIndices(node.MeshIndex, slots);
            materials.Clear();
            foreach (int slot in slots)
            {
                materials.Add(((slot >= 0) && (slot < model.Materials.Count))
                    ? model.Materials[slot].Get
                    : null);
            }

            component.SetMaterials(CollectionsMarshal.AsSpan(materials));
            if (model.MeshSkinned[node.MeshIndex])
            {
                // In the skeleton's space: under its parent node at identity (SkinnedMeshParent).
                int parent = ModelPlacement.SkinnedMeshParent(model.Nodes,
                    model.SkeletonParentNode, i);
                if (parent != ModelPlacement.SkinnedMeshKeepsPlace)
                {
                    scene.SetParent(entities[i], (parent >= 0)
                        ? entities[parent]
                        : outInstance.Root);
                    scene.SetLocalTransform(entities[i], new Transform());
                }

                outInstance.Skinned.Add(entities[i]);
            }
        }

        // An unskinned mesh under a bone (a weapon in a hand) follows that bone: one attachment on
        // the nearest bone node above it, its children riding along.
        Skeleton? skeleton = model.Skeleton.Get;
        BoneAttachmentComponentManager? attachments =
            scene.GetSystem<BoneAttachmentComponentManager>();
        if ((skeleton != null) && (attachments != null))
        {
            for (int i = 0; i < model.Nodes.Count; i++)
            {
                int meshIndex = model.Nodes[i].MeshIndex;
                if ((meshIndex < 0) || (meshIndex >= model.Meshes.Count)
                    || (model.Mesh(meshIndex) == null) || model.MeshSkinned[meshIndex])
                {
                    continue;
                }

                int bone = ModelPlacement.RigidMeshBone(model.Nodes, i,
                    boneName => skeleton.FindBone(boneName) >= 0);
                if ((bone >= 0) && !attachments.Has(entities[bone]))
                {
                    attachments.Add(entities[bone]).Bone = model.Nodes[bone].Name;
                }
            }
        }

        // A skinned model: the root feeds its skinned meshes, playing the first clip when asked and
        // there is one, else holding the rest pose.
        if ((skeleton != null) && (outInstance.Skinned.Count != 0))
        {
            SkeletalAnimationComponentManager? animators =
                scene.GetSystem<SkeletalAnimationComponentManager>();
            if (animators != null)
            {
                ref SkeletalAnimationComponent animator = ref animators.Add(outInstance.Root);
                animator.Skeleton.SetDirect(skeleton);
                if (options.Animate && (model.Animations.Count != 0)
                    && (model.Animations[0].Get != null))
                {
                    animator.Clip.SetDirect(model.Animations[0].Get);
                    outInstance.Animated = true;
                }

                animator.MeshEntities ??= [];
                foreach (EntityHandle entity in outInstance.Skinned)
                {
                    animator.MeshEntities.Add(new EntityRef(scene.GetEntityId(entity)));
                }
            }
        }
    }
}
