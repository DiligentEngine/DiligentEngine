using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Resource;
using Xunit;

namespace Diligent.Models.Resource.Tests;

/// A cooked manifest assembled into a runtime model, with every leaf resolved through the
/// manager.
public class ModelResourceTests
{
    /// The hierarchy survives the flattening, and every leaf id resolves.
    [Fact]
    public void AManifestAssemblesIntoAModelWithItsLeavesResolved()
    {
        using ModelFixture fixture = new ModelFixture("scratch_model_resource");

        ModelManifestSource record = new ModelManifestSource();
        record.MeshGuid.Add(fixture.CookMesh("body"));
        record.MeshSkinned.Add(false);
        record.MeshMaterial.Add(-1);
        record.CollisionGuid.Add(default);

        record.SkeletonGuid = fixture.CookSkeleton("rig");
        record.SkeletonParentNode = 0;
        record.AnimationGuid.Add(fixture.CookClip("walk"));

        // A root that draws nothing, and a child that draws the mesh: a hierarchy carries
        // pivots as well as geometry.
        AddNode(record, "root", -1, new Float3(0, 0, 0), -1);
        AddNode(record, "body", 0, new Float3(0, 2, 0), 0);

        record.BoundsMin = new Float3(-1, -1, -1);
        record.BoundsMax = new Float3(1, 1, 1);

        Proxy<ModelResource> model =
            fixture.Manager.Bind<ModelResource>(fixture.CookModel("hero", record));
        Assert.NotNull(model.Get);
        Assert.Equal(ResourceState.Ready, model.State);

        Assert.Equal(2, model.Get.Nodes.Count);
        Assert.Equal("root", model.Get.Nodes[0].Name);
        Assert.Equal(-1, model.Get.Nodes[0].ParentIndex);
        Assert.Equal(-1, model.Get.Nodes[0].MeshIndex);
        Assert.Equal("body", model.Get.Nodes[1].Name);
        Assert.Equal(0, model.Get.Nodes[1].ParentIndex);
        Assert.Equal(0, model.Get.Nodes[1].MeshIndex);
        Assert.Equal(new Float3(0, 2, 0), model.Get.Nodes[1].LocalTransform.Position);

        Assert.Single(model.Get.Meshes);
        Assert.NotNull(model.Get.Mesh(0));
        Assert.False(model.Get.Mesh(0)!.IsSkinned);

        Assert.NotNull(model.Get.Skeleton.Get);
        Assert.Equal(1, model.Get.Skeleton.Get.FindBone("child"));
        Assert.Equal(0, model.Get.SkeletonParentNode);

        Assert.Single(model.Get.Animations);
        Assert.NotNull(model.Get.Animations[0].Get);

        Assert.Equal(new Float3(-1, -1, -1), model.Get.BoundsMin);
        Assert.Equal(new Float3(1, 1, 1), model.Get.BoundsMax);
    }

    /// A skinned mesh's node goes under the skeleton's parent at identity; it stays where the
    /// file put it when that parent is unknown (data before version 3), is the mesh node, or is
    /// below it; a malformed cycle ends the walk.
    [Fact]
    public void ASkinnedMeshGoesUnderTheSkeletonsParentUnlessThatIsItOrBelowIt()
    {
        // root(0) > armature(1) > bone(2); root(0) > mesh(3) > below(4)
        int[] parents = [-1, 0, 1, 0, 3];
        List<ModelNode> nodes = [];
        foreach (int parent in parents)
        {
            nodes.Add(new ModelNode { ParentIndex = parent });
        }

        Assert.Equal(1, ModelPlacement.SkinnedMeshParent(nodes, 1, 3));
        Assert.Equal(-1, ModelPlacement.SkinnedMeshParent(nodes, -1, 3));
        Assert.Equal(ModelPlacement.SkinnedMeshKeepsPlace,
            ModelPlacement.SkinnedMeshParent(nodes, -2, 3));
        Assert.Equal(ModelPlacement.SkinnedMeshKeepsPlace,
            ModelPlacement.SkinnedMeshParent(nodes, 9, 3));
        Assert.Equal(ModelPlacement.SkinnedMeshKeepsPlace,
            ModelPlacement.SkinnedMeshParent(nodes, 3, 3));
        Assert.Equal(ModelPlacement.SkinnedMeshKeepsPlace,
            ModelPlacement.SkinnedMeshParent(nodes, 4, 3));

        // The same rule over a manifest's node parents, as an editor thumbnail reads them.
        Assert.Equal(1, ModelPlacement.SkinnedMeshParent(parents, 1, 3));
        Assert.Equal(ModelPlacement.SkinnedMeshKeepsPlace,
            ModelPlacement.SkinnedMeshParent(parents, 4, 3));

        // A cycle (1 > 2 > 1) ends at the node count instead of hanging.
        nodes[1].ParentIndex = 2;
        Assert.Equal(1, ModelPlacement.SkinnedMeshParent(nodes, 1, 3));
    }

    /// An unskinned mesh rides with the nearest node at or above it that is a bone of the
    /// skeleton; none when no bone is above it; a malformed cycle ends the walk.
    [Fact]
    public void AnUnskinnedMeshRidesWithTheNearestBoneAboveIt()
    {
        // Root(0) > Hips(1) > Hand(2) > Grip(3) > Sword(4); Root(0) > Prop(5)
        int[] parents = [-1, 0, 1, 2, 3, 0];
        string[] names = ["Root", "Hips", "Hand", "Grip", "Sword", "Prop"];
        List<ModelNode> nodes = [];
        for (int i = 0; i < 6; i++)
        {
            nodes.Add(new ModelNode { Name = names[i], ParentIndex = parents[i] });
        }

        static bool IsBone(string name) =>
            string.Equals(name, "Hips", StringComparison.Ordinal)
            || string.Equals(name, "Hand", StringComparison.Ordinal);

        Assert.Equal(2, ModelPlacement.RigidMeshBone(nodes, 4, IsBone));
        Assert.Equal(2, ModelPlacement.RigidMeshBone(nodes, 2, IsBone));
        Assert.Equal(-1, ModelPlacement.RigidMeshBone(nodes, 5, IsBone));
        Assert.Equal(-1, ModelPlacement.RigidMeshBone(nodes, 9, IsBone));

        // A cycle (3 > 4 > 3) with no bone on it ends at the node count instead of hanging.
        nodes[3].ParentIndex = 4;
        Assert.Equal(-1, ModelPlacement.RigidMeshBone(nodes, 4, IsBone));
    }

    /// A mesh's slots give the material indices its submeshes index; a mesh whose parts name no
    /// material, or one past the list, gives none (the default material draws it); only a model
    /// with no slot lists at all gives every material, as its submeshes index the model wide
    /// list.
    [Fact]
    public void AMeshWithoutAMaterialBindsNoneOnlyAModelWithoutSlotListsBindsAll()
    {
        ModelResource model = new ModelResource();
        model.Materials.Add(new Proxy<Materials.Material>(null));
        model.Materials.Add(new Proxy<Materials.Material>(null));
        model.MeshMaterialSlot.Add(1);
        model.MeshSlotStart.Add(0);
        model.MeshSlotCount.Add(1);
        model.MeshSlotStart.Add(1);
        model.MeshSlotCount.Add(0); // its parts name no material

        List<int> indices = [];
        model.MeshMaterialIndices(0, indices);
        Assert.Single(indices);
        Assert.Equal(1, indices[0]);
        model.MeshMaterialIndices(1, indices);
        Assert.Empty(indices);
        model.MeshMaterialIndices(5, indices);
        Assert.Empty(indices);

        model.MeshMaterialSlot.Clear();
        model.MeshSlotStart.Clear();
        model.MeshSlotCount.Clear();
        model.MeshMaterialIndices(1, indices);
        Assert.Equal(2, indices.Count);
        Assert.Equal(0, indices[0]);
        Assert.Equal(1, indices[1]);
    }

    /// A model with NO skin binds no skeleton, and a nil id in any list is a gap rather than
    /// an error.
    [Fact]
    public void ANilIdIsAGapRatherThanAFailure()
    {
        using ModelFixture fixture = new ModelFixture("scratch_model_gaps");

        ModelManifestSource record = new ModelManifestSource();
        AddNode(record, "root", -1, new Float3(0, 0, 0), -1);

        // Left nil: no skin.
        record.AnimationGuid.Add(default);

        Proxy<ModelResource> model =
            fixture.Manager.Bind<ModelResource>(fixture.CookModel("prop", record));
        Assert.NotNull(model.Get);
        Assert.Single(model.Get.Nodes);
        Assert.Null(model.Get.Skeleton.Get);
        Assert.Empty(model.Get.Animations);
        Assert.Null(model.Get.Mesh(0));
        Assert.Null(model.Get.MaterialForMesh(0));
    }

    /// A short parallel array falls back rather than truncating the hierarchy: the PARENT
    /// array is what says how many nodes there are.
    [Fact]
    public void AShortArrayFallsBackRatherThanTruncating()
    {
        using ModelFixture fixture = new ModelFixture("scratch_model_short");

        ModelManifestSource record = new ModelManifestSource();
        record.NodeParent.Add(-1);
        record.NodeParent.Add(0);
        record.NodeParent.Add(1);

        // Only the first node is named and placed.
        record.NodeName.Add("root");
        record.NodeTranslation.Add(new Float3(5, 0, 0));

        Proxy<ModelResource> model =
            fixture.Manager.Bind<ModelResource>(fixture.CookModel("partial", record));
        Assert.NotNull(model.Get);
        Assert.Equal(3, model.Get.Nodes.Count);
        Assert.Equal("root", model.Get.Nodes[0].Name);
        Assert.Empty(model.Get.Nodes[1].Name);
        Assert.Equal(1, model.Get.Nodes[2].ParentIndex);

        // The identity transform, not whatever was next in the short array.
        Assert.Equal(new Float3(0, 0, 0), model.Get.Nodes[1].LocalTransform.Position);
        Assert.Equal(new Float3(1, 1, 1), model.Get.Nodes[1].LocalTransform.Scale);
    }

    /// Something else stored under the type name is not a manifest rather than a manifest that
    /// failed to read.
    [Fact]
    public void ARecordOfTheWrongTypeBuildsNothing()
    {
        using ModelFixture fixture = new ModelFixture("scratch_model_mismatch");
        Guid id = fixture.CookMesh("body");

        Proxy<ModelResource> model = fixture.Manager.Bind<ModelResource>(id);
        Assert.Null(model.Get);
    }

    private static void AddNode(ModelManifestSource record, string name, int parent,
        Float3 translation, int mesh)
    {
        record.NodeName.Add(name);
        record.NodeParent.Add(parent);
        record.NodeTranslation.Add(translation);
        record.NodeRotation.Add(Quaternion.Identity);
        record.NodeScale.Add(new Float3(1, 1, 1));
        record.NodeMesh.Add(mesh);
    }
}
