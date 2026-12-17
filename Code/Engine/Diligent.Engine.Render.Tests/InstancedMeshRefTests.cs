using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Materials;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;
using static Diligent.Core.Math;
using static Diligent.Core.Serialization.Serializing;
using static Diligent.Engine.Render.Tests.Near;

namespace Diligent.Engine.Render.Tests;

/// An instanced set's references and its AUTHORED placement, which is what an artist scattered
/// rather than anything composed at extract.
public sealed class InstancedMeshRefTests
{
    [Fact]
    public void RefsAndAuthoredPlacementRoundTrip()
    {
        Guid meshId = new Guid(1, 2, 3, [4, 5, 6, 7, 8, 9, 10, 11]);
        Guid materialId = new Guid(2, 3, 4, [5, 6, 7, 8, 9, 10, 11, 12]);

        // A second part: a multi material mesh.
        Guid maskId = new Guid(3, 4, 5, [6, 7, 8, 9, 10, 11, 12, 13]);

        Core.IO.MemoryStream blob = new Core.IO.MemoryStream();
        using (Scene scene = new Scene())
        {
            InstancedMeshComponentManager sets =
                scene.AddSystem<InstancedMeshComponentManager>();
            EntityHandle entity = scene.CreateEntity("Scatter");
            ref InstancedMeshComponent component = ref sets.Add(entity);
            component.Mesh.SetId(meshId);

            // One per submesh slot.
            foreach (Guid id in new[] { materialId, maskId })
            {
                component.Materials!.Add(new Ref<Material>(id));
            }

            // Replace the editor workflow seed: a fresh component starts with ONE identity
            // instance.
            Assert.Equal(1u, component.Count);
            component.SetInstances([
                Float4x4.Translation(new Float3(1, 0, 0)),
                Float4x4.Translation(new Float3(0, 2, 0)),
            ]);
            component.Tints!.Add(new Color(1, 0, 0, 1));
            component.Tints.Add(new Color(0, 1, 0, 1));

            // How the animated instances pick their poses is authored too.
            component.PoseAssignment = Diligent.Render.PoseAssignment.Unison;
            component.PoseIndices = [3, 5];
            component.InstanceClips = [0, 2];

            BinarySerializer writer = new BinarySerializer(blob, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, scene);
            Assert.True(writer.IsOk);
        }

        using Scene loaded = new Scene();
        InstancedMeshComponentManager loadedSets =
            loaded.AddSystem<InstancedMeshComponentManager>();
        _ = blob.Seek(0, System.IO.SeekOrigin.Begin);
        {
            BinarySerializer reader = new BinarySerializer(blob, SerializeMode.Read);
            SceneSerializer.SerializeScene(reader, loaded);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(1u, loadedSets.ComponentCount);
        EntityHandle owner = loadedSets.Owners[0];
        ref readonly InstancedMeshComponent read = ref loadedSets.Get(owner);
        Assert.False(Unsafe.IsNullRef(in read));
        Assert.Equal(meshId, read.Mesh.Id);
        Assert.Equal(2, read.Materials!.Count);
        Assert.Equal(materialId, read.Materials[0].Id);
        Assert.Equal(maskId, read.Materials[1].Id);
        Assert.Equal(2u, read.Count);
        Assert.True(IsNear(read.Instances![0].M[3][0], 1.0f));
        Assert.True(IsNear(read.Instances[1].M[3][1], 2.0f));
        Assert.Equal(2, read.Tints!.Count);
        Assert.True(IsNear(read.Tints[1].G, 1.0f));
        Assert.Equal(Diligent.Render.PoseAssignment.Unison, read.PoseAssignment);
        Assert.Equal(2, read.PoseIndices!.Length);
        Assert.Equal(5u, read.PoseIndices[1]);
        Assert.Equal(2, read.InstanceClips!.Length);
        Assert.Equal(2u, read.InstanceClips[1]);

        // The runtime state starts fresh, so the FIRST extract recomposes and re-uploads.
        Assert.True(read.Version >= 1);
        Assert.Equal(0u, read.BoundsVersion);
        Assert.True(read.PosePool.IsEmpty);
    }

    /// A version 1 record saved one material: it reads as slot 0, and the pose fields it never
    /// had keep a fresh set's.
    [Fact]
    public void AVersionOneRecordReadsItsMaterialAsSlotZero()
    {
        Guid meshId = new Guid(1, 2, 3, [4, 5, 6, 7, 8, 9, 10, 11]);
        Guid materialId = new Guid(2, 3, 4, [5, 6, 7, 8, 9, 10, 11, 12]);
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            // The version 1 fields, by hand.
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            Guid mesh = meshId;
            SerializeValue(writer, "mesh", ref mesh);
            Guid material = materialId;
            SerializeValue(writer, "material", ref material);
            List<Float4x4> instances = [Float4x4.Translation(new Float3(4, 0, 0))];
            writer.Key("instances");
            SerializeList(writer, instances);
            Color color = new Color(1, 1, 1, 1);
            writer.Key("color");
            Serialize(writer, ref color);
            List<Color> tints = [];
            writer.Key("tints");
            SerializeList(writer, tints);
            bool visible = true;
            SerializeValue(writer, "visible", ref visible);
            uint written = 77;
            SerializeValue(writer, "trailing", ref written);
            Assert.True(writer.IsOk);
        }

        using Scene scene = new Scene();
        InstancedMeshComponentManager sets = scene.AddSystem<InstancedMeshComponentManager>();
        EntityHandle entity = scene.CreateEntity("Scatter");
        _ = sets.Add(entity);
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        reader.PushVersionScope([new SerializedDataVersion(TypeId.Of("instanced_mesh"), 1)]);
        sets.Edit(entity).Serialize(reader);
        uint trailing = 0;
        SerializeValue(reader, "trailing", ref trailing);
        reader.PopVersionScope();
        Assert.True(reader.IsOk);

        ref readonly InstancedMeshComponent component = ref sets.Get(entity);
        Assert.Equal(meshId, component.Mesh.Id);

        // The one material is slot 0.
        Assert.Single(component.Materials!);
        Assert.Equal(materialId, component.Materials![0].Id);
        Assert.Equal(1u, component.Count);
        Assert.True(IsNear(component.Instances![0].M[3][0], 4.0f));
        Assert.Equal(Diligent.Render.PoseAssignment.Hashed, component.PoseAssignment);

        // Nothing past the version 1 fields was consumed.
        Assert.Equal(77u, trailing);
    }

    /// A version 1 member record has no tint: it loads (the manager accepts version 1 as well
    /// as the current one, a whole crowd being saved at it) and reads untinted, consuming
    /// nothing past its fields.
    [Fact]
    public void AVersionOneMemberRecordReadsUntinted()
    {
        Guid crowdId = new Guid(1, 2, 3, [4, 5, 6, 7, 8, 9, 10, 11]);
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            // A version 1 record, as a scene saved before the tint holds it.
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            VersionedPayload.Begin(writer, TypeId.Of("instance_member"), 1);
            Guid id = crowdId;
            SerializeValue(writer, "instancedMesh", ref id);
            uint clip = 2;
            SerializeValue(writer, "clip", ref clip);
            VersionedPayload.End(writer);
            uint written = 77;
            SerializeValue(writer, "trailing", ref written);
            Assert.True(writer.IsOk);
        }

        using Scene scene = new Scene();
        InstanceMemberComponentManager members =
            scene.AddSystem<InstanceMemberComponentManager>();
        EntityHandle entity = scene.CreateEntity("Guest");
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        members.ReadComponent(reader, entity);
        uint trailing = 0;
        SerializeValue(reader, "trailing", ref trailing);

        // A version 1 record loads.
        Assert.True(reader.IsOk);
        ref readonly InstanceMemberComponent member = ref members.Get(entity);
        Assert.Equal(crowdId, member.InstancedMesh.Id);
        Assert.Equal(2u, member.Clip);

        // Untinted.
        Assert.True(NearlyEqual(member.Tint, new Color(1.0f, 1.0f, 1.0f, 1.0f), 1e-6f));

        // Nothing past the version 1 fields was consumed.
        Assert.Equal(77u, trailing);

        // The current version writes and reads back through the manager.
        Core.IO.MemoryStream current = new Core.IO.MemoryStream();
        {
            EntityHandle tintedOwner = scene.CreateEntity("Tinted");
            members.Add(tintedOwner).Tint = new Color(1.0f, 0.5f, 0.0f, 1.0f);
            BinarySerializer writer = new BinarySerializer(current, SerializeMode.Write);
            members.WriteComponent(writer, scene.FindEntityByName("Tinted"));
            Assert.True(writer.IsOk);
        }

        _ = current.Seek(0, System.IO.SeekOrigin.Begin);
        using Scene other = new Scene();
        InstanceMemberComponentManager otherMembers =
            other.AddSystem<InstanceMemberComponentManager>();
        EntityHandle back = other.CreateEntity("Back");
        BinarySerializer currentReader = new BinarySerializer(current, SerializeMode.Read);
        otherMembers.ReadComponent(currentReader, back);
        Assert.True(currentReader.IsOk);
        Assert.True(NearlyEqual(otherMembers.Get(back).Tint,
            new Color(1.0f, 0.5f, 0.0f, 1.0f), 1e-6f));
    }
}
