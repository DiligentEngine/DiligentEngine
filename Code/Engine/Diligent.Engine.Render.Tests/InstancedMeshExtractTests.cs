using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Geometry;
using Diligent.Render;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.Math;
using static Diligent.Engine.Render.Tests.Near;

namespace Diligent.Engine.Render.Tests;

/// Instanced sets: seeded, composed with their entity, and recomposed only when something
/// actually moved.
public sealed class InstancedMeshExtractTests
{
    [Fact]
    public void ASeededSetComposesWithItsEntityAndRecomposesOnlyOnAChange()
    {
        using Scene scene = new Scene("world");
        InstancedMeshComponentManager sets = scene.AddSystem<InstancedMeshComponentManager>();
        StaticMesh cube = Primitives.Cube(1.0f);

        // A fresh component is seeded with ONE identity instance, which is the editor
        // workflow: assign a mesh and see it render at the entity.
        EntityHandle entity = scene.CreateEntity("scatter");
        scene.SetLocalPosition(entity, new Float3(5, 0, 0));
        ref InstancedMeshComponent component = ref sets.Add(entity);
        Assert.Equal(1u, component.Count);
        component.Mesh.SetDirect(cube);
        scene.UpdateTransforms();

        uint firstVersion;
        using (ExtractedScene snapshot = new ExtractedScene())
        {
            RenderExtract.ExtractInstancedMeshesInto(scene, snapshot);
            Assert.Equal(1, snapshot.Size);
            MultiMeshRenderData data = (MultiMeshRenderData)snapshot.Items[0]!;
            Assert.Equal(1u, data.InstanceCount);

            // The identity instance times the entity's world matrix.
            Assert.True(IsNear(data.Transforms.Span[0].M[3][0], 5.0f));
            Assert.True(IsNear(data.WorldCenter.X, 5.0f));
            firstVersion = data.Version;
        }

        // Moving the ENTITY moves the set: the composed transforms change and the renderer's
        // upload key bumps, even though the authored set did not change.
        scene.SetLocalPosition(entity, new Float3(5, 7, 0));
        scene.UpdateTransforms();

        uint movedVersion;
        using (ExtractedScene snapshot = new ExtractedScene())
        {
            RenderExtract.ExtractInstancedMeshesInto(scene, snapshot);
            MultiMeshRenderData data = (MultiMeshRenderData)snapshot.Items[0]!;
            Assert.True(IsNear(data.Transforms.Span[0].M[3][1], 7.0f));
            Assert.NotEqual(firstVersion, data.Version);
            movedVersion = data.Version;
        }

        // Unmoved and unchanged: no recompose, so a static set stays free.
        using (ExtractedScene snapshot = new ExtractedScene())
        {
            RenderExtract.ExtractInstancedMeshesInto(scene, snapshot);
            MultiMeshRenderData data = (MultiMeshRenderData)snapshot.Items[0]!;
            Assert.Equal(movedVersion, data.Version);
        }

        // Authored instances are ENTITY RELATIVE: replace the seed with two local offsets.
        sets.Edit(entity).SetInstances([
            Float4x4.Translation(new Float3(1, 0, 0)),
            Float4x4.Translation(new Float3(-1, 0, 0)),
        ]);

        using (ExtractedScene snapshot = new ExtractedScene())
        {
            RenderExtract.ExtractInstancedMeshesInto(scene, snapshot);
            MultiMeshRenderData data = (MultiMeshRenderData)snapshot.Items[0]!;
            Assert.Equal(2u, data.InstanceCount);
            Assert.True(IsNear(data.Transforms.Span[0].M[3][0], 6.0f));
            Assert.True(IsNear(data.Transforms.Span[1].M[3][0], 4.0f));
        }
    }

    /// Members draw after the authored instances, where they are, on their clips; a moved one
    /// follows, an inactive or stray one is not drawn, and the set's own list stays its own.
    [Fact]
    public void MembersDrawAfterTheAuthoredInstancesWhereTheyAreOnTheirClips()
    {
        using Scene scene = new Scene("world");
        InstancedMeshComponentManager sets = scene.AddSystem<InstancedMeshComponentManager>();
        InstanceMemberComponentManager members =
            scene.AddSystem<InstanceMemberComponentManager>();
        StaticMesh cube = Primitives.Cube(1.0f);

        // A crowd: the set's own entity at x = 5 with one authored instance on clip 1, and two
        // guests moved as entities, on clips 2 and 3.
        EntityHandle crowd = scene.CreateEntity("Guests");
        scene.SetLocalPosition(crowd, new Float3(5, 0, 0));
        ref InstancedMeshComponent set = ref sets.Add(crowd);
        set.Mesh.SetDirect(cube);
        set.InstanceClips = [1];

        EntityHandle a = Guest("A", new Float3(10, 0, 0), 2);
        EntityHandle b = Guest("B", new Float3(0, 0, 20), 3);
        scene.UpdateTransforms();

        uint firstVersion;
        using (ExtractedScene snapshot = new ExtractedScene())
        {
            RenderExtract.ExtractInstancedMeshesInto(scene, snapshot);
            Assert.Equal(1, snapshot.Size);
            MultiMeshRenderData data = (MultiMeshRenderData)snapshot.Items[0]!;
            Assert.Equal(3u, data.InstanceCount);

            // The authored instance, entity relative; A at its own world position; B.
            Assert.True(IsNear(data.Transforms.Span[0].M[3][0], 5.0f));
            Assert.True(IsNear(data.Transforms.Span[1].M[3][0], 10.0f));
            Assert.True(IsNear(data.Transforms.Span[2].M[3][2], 20.0f));
            Assert.False(data.InstanceClips.IsEmpty);
            Assert.Equal(1u, data.InstanceClips.Span[0]);
            Assert.Equal(2u, data.InstanceClips.Span[1]);
            Assert.Equal(3u, data.InstanceClips.Span[2]);
            firstVersion = data.Version;
        }

        // A member moves: its instance follows on the next extract (a new upload).
        scene.SetLocalPosition(a, new Float3(12, 0, 0));
        scene.UpdateTransforms();
        using (ExtractedScene snapshot = new ExtractedScene())
        {
            RenderExtract.ExtractInstancedMeshesInto(scene, snapshot);
            MultiMeshRenderData data = (MultiMeshRenderData)snapshot.Items[0]!;
            Assert.True(IsNear(data.Transforms.Span[1].M[3][0], 12.0f));
            Assert.NotEqual(firstVersion, data.Version);
        }

        // An inactive member, or one naming no instanced mesh, is not drawn.
        scene.SetActive(b, false);
        EntityHandle stray = scene.CreateEntity("Stray");
        members.Add(stray).InstancedMesh.Id = new Guid(9, 9, 9, [9, 9, 9, 9, 9, 9, 9, 9]);
        using (ExtractedScene snapshot = new ExtractedScene())
        {
            RenderExtract.ExtractInstancedMeshesInto(scene, snapshot);
            Assert.Equal(2u, ((MultiMeshRenderData)snapshot.Items[0]!).InstanceCount);
        }

        // With no authored instances the set draws its members alone.
        {
            ref InstancedMeshComponent live = ref sets.Edit(crowd);
            live.SetInstances(default);
            live.InstanceClips = [];
        }

        using (ExtractedScene snapshot = new ExtractedScene())
        {
            RenderExtract.ExtractInstancedMeshesInto(scene, snapshot);
            Assert.Equal(1, snapshot.Size);
            MultiMeshRenderData data = (MultiMeshRenderData)snapshot.Items[0]!;
            Assert.Equal(1u, data.InstanceCount);
            Assert.True(IsNear(data.Transforms.Span[0].M[3][0], 12.0f));
            Assert.Equal(2u, data.InstanceClips.Span[0]);
        }

        // Members are drawn, never authored: the set's own list stays empty for a save.
        Assert.Empty(sets.Get(crowd).Instances!);

        EntityHandle Guest(string name, Float3 at, uint clip)
        {
            EntityHandle e = scene.CreateEntity(name);
            scene.SetLocalPosition(e, at);
            ref InstanceMemberComponent member = ref members.Add(e);
            member.InstancedMesh.Id = scene.GetEntityId(crowd);
            member.Clip = clip;
            return e;
        }
    }

    /// A member's tint: its instance's colour (decoded to linear), times the set's colour when
    /// the set authors no tints; untinted members leave the set drawing with its one shared
    /// colour.
    [Fact]
    public void AMemberDrawsWithItsOwnTintTimesTheSetsColour()
    {
        using Scene scene = new Scene("world");
        InstancedMeshComponentManager sets = scene.AddSystem<InstancedMeshComponentManager>();
        InstanceMemberComponentManager members =
            scene.AddSystem<InstanceMemberComponentManager>();
        StaticMesh cube = Primitives.Cube(1.0f);
        EntityHandle crowd = scene.CreateEntity("Guests");

        // Seeded with one authored instance.
        ref InstancedMeshComponent set = ref sets.Add(crowd);
        set.Mesh.SetDirect(cube);
        set.Color = new Color(0.5f, 1.0f, 1.0f, 1.0f);
        EntityHandle a = scene.CreateEntity("A");
        members.Add(a).InstancedMesh.Id = scene.GetEntityId(crowd);
        EntityHandle b = scene.CreateEntity("B");
        members.Add(b).InstancedMesh.Id = scene.GetEntityId(crowd);
        scene.UpdateTransforms();

        // Untinted: one shared colour, no per instance list.
        using (ExtractedScene snapshot = new ExtractedScene())
        {
            RenderExtract.ExtractInstancedMeshesInto(scene, snapshot);
            Assert.Equal(1, snapshot.Size);
            Assert.True(((MultiMeshRenderData)snapshot.Items[0]!).Tints.IsEmpty);
        }

        // B glows red: every instance gets a tint, the authored one and A the set's colour, B
        // its red times it.
        members.Edit(b).Tint = new Color(1.0f, 0.0f, 0.0f, 1.0f);
        Color shared = ToLinear(sets.Get(crowd).Color);
        using (ExtractedScene snapshot = new ExtractedScene())
        {
            RenderExtract.ExtractInstancedMeshesInto(scene, snapshot);
            MultiMeshRenderData data = (MultiMeshRenderData)snapshot.Items[0]!;
            Assert.Equal(3u, data.InstanceCount);
            Assert.False(data.Tints.IsEmpty);
            Assert.True(NearlyEqual(data.Tints.Span[0], shared, 1e-4f));
            Assert.True(NearlyEqual(data.Tints.Span[1], shared, 1e-4f));
            Assert.True(NearlyEqual(data.Tints.Span[2],
                new Color(shared.R, 0.0f, 0.0f, 1.0f), 1e-4f));
        }

        // With authored tints the set's colour steps aside: B is its own red, decoded.
        {
            ref InstancedMeshComponent live = ref sets.Edit(crowd);
            live.Tints!.Add(new Color(0.0f, 0.0f, 1.0f, 1.0f));
            live.Version++;
        }

        members.Edit(b).Tint = new Color(0.5f, 0.0f, 0.0f, 1.0f);
        using (ExtractedScene snapshot = new ExtractedScene())
        {
            RenderExtract.ExtractInstancedMeshesInto(scene, snapshot);
            MultiMeshRenderData data = (MultiMeshRenderData)snapshot.Items[0]!;
            Assert.False(data.Tints.IsEmpty);
            Assert.True(NearlyEqual(data.Tints.Span[0],
                new Color(0.0f, 0.0f, 1.0f, 1.0f), 1e-4f));
            Assert.True(NearlyEqual(data.Tints.Span[1],
                new Color(1.0f, 1.0f, 1.0f, 1.0f), 1e-4f));
            Assert.True(NearlyEqual(data.Tints.Span[2],
                ToLinear(new Color(0.5f, 0.0f, 0.0f, 1.0f)), 1e-4f));
        }
    }

    /// A set read in place (an undo, a reload) draws what it was read as. Only SetInstances moved
    /// the version, so the composition cached before was drawn, read past its end when it held
    /// fewer.
    [Fact]
    public void ASetReadInPlaceDrawsWhatItWasReadAs()
    {
        using Scene scene = new Scene("world");
        InstancedMeshComponentManager sets = scene.AddSystem<InstancedMeshComponentManager>();
        StaticMesh cube = Primitives.Cube(1.0f);
        EntityHandle entity = scene.CreateEntity("scatter");
        sets.Add(entity).Mesh.SetDirect(cube);

        // No mesh: not drawn.
        EntityHandle donor = scene.CreateEntity("donor");
        _ = sets.Add(donor);
        scene.UpdateTransforms();
        List<float> xs = DrawnXs(scene);

        // Composed once, at one instance.
        Assert.Single(xs);

        ReadInto(sets, donor, entity, [
            Float4x4.Translation(new Float3(1, 0, 0)),
            Float4x4.Translation(new Float3(2, 0, 0)),
            Float4x4.Translation(new Float3(3, 0, 0)),
        ]);
        xs = DrawnXs(scene);
        Assert.Equal(3, xs.Count);

        // Composed again: nothing read past the old one instance cache.
        Assert.True(IsNear(xs[2], 3.0f));

        // Same size, new places.
        ReadInto(sets, donor, entity, [
            Float4x4.Translation(new Float3(7, 0, 0)),
            Float4x4.Translation(new Float3(8, 0, 0)),
            Float4x4.Translation(new Float3(9, 0, 0)),
        ]);
        xs = DrawnXs(scene);
        Assert.Equal(3, xs.Count);
        Assert.True(IsNear(xs[0], 7.0f));
    }

    /// The renderer keeps an instanced set's buffer and a reflection probe's cube per key. Two
    /// scenes drawn in one frame reuse entity handles, so the key carries the scene too; it stays
    /// the same from one extraction to the next.
    [Fact]
    public void PersistentKeysTellScenesApartAndHoldAcrossFrames()
    {
        using Scene first = new Scene("first");
        using Scene second = new Scene("second");
        StaticMesh cube = Primitives.Cube(1.0f);
        foreach (Scene scene in new[] { first, second })
        {
            EntityHandle entity = scene.CreateEntity("thing");
            _ = scene.AddSystem<ReflectionProbeComponentManager>().Add(entity);
            scene.AddSystem<InstancedMeshComponentManager>().Add(entity).Mesh.SetDirect(cube);
            scene.UpdateTransforms();
        }

        // One handle in both scenes.
        Assert.Equal(first.FindEntityByName("thing"), second.FindEntityByName("thing"));

        Assert.NotEqual(ProbeKey(first), ProbeKey(second));
        Assert.Equal(ProbeKey(first), ProbeKey(first));
        Assert.NotEqual(SetKey(first), SetKey(second));
        Assert.Equal(SetKey(first), SetKey(first));
    }

    /// The x of each instance the set draws now.
    private static List<float> DrawnXs(Scene scene)
    {
        List<float> xs = [];
        using ExtractedScene snapshot = new ExtractedScene();
        RenderExtract.ExtractInstancedMeshesInto(scene, snapshot);
        Assert.Equal(1, snapshot.Size);
        MultiMeshRenderData data = (MultiMeshRenderData)snapshot.Items[0]!;
        for (uint i = 0; i < data.InstanceCount; i++)
        {
            xs.Add(data.Transforms.Span[(int)i].M[3][0]);
        }

        return xs;
    }

    /// Reads `donor`'s set, given `instances`, over `entity`'s live one, as an undo restores it.
    private static void ReadInto(InstancedMeshComponentManager sets, EntityHandle donor,
        EntityHandle entity, ReadOnlySpan<Float4x4> instances)
    {
        sets.Edit(donor).SetInstances(instances);
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            sets.WriteComponent(writer, donor);
            Assert.True(writer.IsOk);
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        sets.ReadComponent(reader, entity);
        Assert.True(reader.IsOk);
    }

    private static ulong ProbeKey(Scene scene)
    {
        using ExtractedScene snapshot = new ExtractedScene();
        RenderExtract.ExtractReflectionProbesInto(scene, snapshot);
        Assert.Equal(1, snapshot.ReflectionProbes.Length);
        return snapshot.ReflectionProbes[0].Key;
    }

    private static ulong SetKey(Scene scene)
    {
        using ExtractedScene snapshot = new ExtractedScene();
        RenderExtract.ExtractInstancedMeshesInto(scene, snapshot);
        Assert.Equal(1, snapshot.Size);
        return ((MultiMeshRenderData)snapshot.Items[0]!).Key;
    }
}
