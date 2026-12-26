using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;
using static Diligent.Core.Serialization.Serializing;
using static Diligent.Engine.Render.Tests.Near;

namespace Diligent.Engine.Render.Tests;

/// A mesh or an instanced set that casts no shadow: the switch reaches its draw, is saved with
/// the scene, and a record saved before the switch reads as casting.
[Collection(SharedGlobals.Name)]
public sealed class CastShadowsTests
{
    [Fact]
    public void AMeshAndASetThatCastNoneDrawItemsThatAreNoCasters()
    {
        using Scene scene = new Scene();
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();
        InstancedMeshComponentManager sets = scene.AddSystem<InstancedMeshComponentManager>();
        StaticMesh cube = Primitives.Cube(1.0f);
        Material lit = new MaterialBuilder("lit").Shader("forward").Build();

        EntityHandle wall = scene.CreateEntity("wall");
        ref MeshComponent casting = ref meshes.Add(wall);
        casting.Mesh.SetDirect(cube);
        casting.SetMaterial(lit);
        ref MeshComponent ghost = ref meshes.Add(scene.CreateEntity("ghost"));
        ghost.Mesh.SetDirect(cube);
        ghost.SetMaterial(lit);
        ghost.CastShadows = false;
        ref InstancedMeshComponent grass = ref sets.Add(scene.CreateEntity("grass"));
        grass.Mesh.SetDirect(cube);
        grass.CastShadows = false;
        scene.UpdateTransforms();

        using ExtractedScene snapshot = new ExtractedScene();
        RenderExtract.ExtractSceneInto(scene, snapshot);
        RenderExtract.ExtractInstancedMeshesInto(scene, snapshot);
        int casters = 0;
        int others = 0;
        foreach (RenderData? item in snapshot.Items)
        {
            Assert.NotNull(item);
            if (item.CastShadows)
            {
                casters++;
                Assert.Equal(RenderExtract.PackEntity(wall), item.EntityId);
            }
            else
            {
                others++;
            }
        }

        Assert.Equal(1, casters);
        Assert.Equal(2, others);
    }

    [Fact]
    public void TheSwitchIsSavedWithTheScene()
    {
        Core.IO.MemoryStream blob = new Core.IO.MemoryStream();
        using (Scene scene = new Scene())
        {
            scene.AddSystem<MeshComponentManager>().Add(scene.CreateEntity("ghost")).CastShadows = false;
            scene.AddSystem<InstancedMeshComponentManager>().Add(scene.CreateEntity("grass")).CastShadows = false;
            BinarySerializer writer = new BinarySerializer(blob, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, scene);
            Assert.True(writer.IsOk);
        }

        using Scene loaded = new Scene();
        MeshComponentManager meshes = loaded.AddSystem<MeshComponentManager>();
        InstancedMeshComponentManager sets = loaded.AddSystem<InstancedMeshComponentManager>();
        _ = blob.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(blob, SerializeMode.Read);
        SceneSerializer.SerializeScene(reader, loaded);
        Assert.True(reader.IsOk);
        Assert.False(meshes.Get(loaded.FindEntityByName("ghost")).CastShadows);
        Assert.False(sets.Get(loaded.FindEntityByName("grass")).CastShadows);
    }

    /// A version 5 mesh record reads as casting, and nothing past it is consumed.
    [Fact]
    public void AMeshRecordSavedBeforeTheSwitchReadsAsCasting()
    {
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            Guid mesh = Guid.Empty;
            SerializeValue(writer, "mesh", ref mesh);
            writer.Key("materials");
            uint count = 0;
            writer.BeginArray(ref count);
            writer.EndArray();
            Color color = new Color(1.0f, 1.0f, 1.0f, 1.0f);
            writer.Key("color");
            Serialize(writer, ref color);
            bool visible = true;
            SerializeValue(writer, "visible", ref visible);
            float fade = 0.25f;
            SerializeValue(writer, "fade", ref fade);
            float lodBias = 0.0f;
            SerializeValue(writer, "lodBias", ref lodBias);
            int forceLod = -1;
            SerializeValue(writer, "forceLod", ref forceLod);
            uint written = 77;
            SerializeValue(writer, "trailing", ref written);
            Assert.True(writer.IsOk);
        }

        using Scene scene = new Scene();
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();
        EntityHandle entity = scene.CreateEntity("Box");
        _ = meshes.Add(entity);
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        reader.PushVersionScope([new SerializedDataVersion(TypeId.Of("mesh"), 5)]);
        meshes.Edit(entity).Serialize(reader);
        uint trailing = 0;
        SerializeValue(reader, "trailing", ref trailing);
        reader.PopVersionScope();
        Assert.True(reader.IsOk);
        Assert.Equal(77u, trailing);
        Assert.True(meshes.Get(entity).CastShadows);
        Assert.True(IsNear(meshes.Get(entity).Fade, 0.25f));
    }

    /// A version 2 instanced record reads as casting, and nothing past it is consumed.
    [Fact]
    public void ASetRecordSavedBeforeTheSwitchReadsAsCasting()
    {
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            Guid mesh = Guid.Empty;
            SerializeValue(writer, "mesh", ref mesh);
            writer.Key("materials");
            uint count = 0;
            writer.BeginArray(ref count);
            writer.EndArray();
            List<Float4x4> instances = [Float4x4.Identity(), Float4x4.Identity()];
            writer.Key("instances");
            SerializeList(writer, instances);
            Color color = new Color(1.0f, 1.0f, 1.0f, 1.0f);
            writer.Key("color");
            Serialize(writer, ref color);
            List<Color> tints = [];
            writer.Key("tints");
            SerializeList(writer, tints);
            bool visible = true;
            SerializeValue(writer, "visible", ref visible);
            byte policy = (byte)PoseAssignment.Unison;
            SerializeValue(writer, "poseAssignment", ref policy);
            List<uint> poseIndices = [];
            writer.Key("poseIndices");
            SerializeList(writer, poseIndices);
            List<uint> instanceClips = [];
            writer.Key("instanceClips");
            SerializeList(writer, instanceClips);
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
        reader.PushVersionScope([new SerializedDataVersion(TypeId.Of("instanced_mesh"), 2)]);
        sets.Edit(entity).Serialize(reader);
        uint trailing = 0;
        SerializeValue(reader, "trailing", ref trailing);
        reader.PopVersionScope();
        Assert.True(reader.IsOk);
        Assert.Equal(77u, trailing);
        Assert.True(sets.Get(entity).CastShadows);
        Assert.Equal(2u, sets.Get(entity).Count);
        Assert.Equal(PoseAssignment.Unison, sets.Get(entity).PoseAssignment);
    }
}
