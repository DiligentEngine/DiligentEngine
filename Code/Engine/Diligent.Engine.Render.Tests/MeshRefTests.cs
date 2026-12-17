using System;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Render;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;
using static Diligent.Engine.Render.Tests.Near;

namespace Diligent.Engine.Render.Tests;

/// A mesh component's resource references: they round trip by id and resolve through the
/// manager's PROXY handles, so a reload swaps the product behind every holder at once.
public sealed class MeshRefTests
{
    [Fact]
    public void ASceneRoundTripResolvesMeshRefsThroughProxyHandles()
    {
        using RenderResourceFixture fixture =
            new RenderResourceFixture("scratch_render_resref_db");

        // A cooked product: a unit cube baked into a mesh source.
        Guid meshId = fixture.CookStatic("Cube", Primitives.Cube(1.0f));

        // Author a scene whose component references the mesh BY ID only.
        Core.IO.MemoryStream blob = new Core.IO.MemoryStream();
        using (Scene scene = new Scene())
        {
            MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();
            EntityHandle entity = scene.CreateEntity("Box");
            ref MeshComponent component = ref meshes.Add(entity);
            component.Mesh.SetId(meshId);
            component.Color = new Color(0.5f, 0.25f, 0.125f, 1.0f);

            // An authored fade persists (data version 5).
            component.Fade = 0.75f;

            BinarySerializer writer = new BinarySerializer(blob, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, scene);
            Assert.True(writer.IsOk);
        }

        // Load into a FRESH scene, then run the post load resolve.
        using Scene loaded = new Scene();
        MeshComponentManager loadedMeshes = loaded.AddSystem<MeshComponentManager>();
        _ = blob.Seek(0, System.IO.SeekOrigin.Begin);
        {
            BinarySerializer reader = new BinarySerializer(blob, SerializeMode.Read);
            SceneSerializer.SerializeScene(reader, loaded);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(1u, loadedMeshes.ComponentCount);
        EntityHandle boxEntity = loadedMeshes.Owners[0];

        // The identity survived, and the product is not bound until the resolve runs.
        Assert.Equal(meshId, loadedMeshes.Get(boxEntity).Mesh.Id);
        Assert.Null(loadedMeshes.Get(boxEntity).Mesh.Get);
        Assert.True(IsNear(loadedMeshes.Get(boxEntity).Color.R, 0.5f));
        Assert.True(IsNear(loadedMeshes.Get(boxEntity).Fade, 0.75f));

        SceneResolve.ResolveSceneResources(loaded, fixture.Manager);
        StaticMesh? live = loadedMeshes.Get(boxEntity).Mesh.Get;
        Assert.NotNull(live);
        Assert.NotEmpty(live.Vertices);
        Assert.True(IsNear(live.Bounds.Max.X - live.Bounds.Min.X, 1.0f));

        // A retained mesh scene fed from the scene holds the mesh the reference resolves to now.
        MeshScene retained = new MeshScene();
        using MeshSceneFeeder feeder = new MeshSceneFeeder(loaded, retained, fixture.Manager);
        loaded.UpdateTransforms();
        feeder.Sync();
        Assert.True(retained.IsValid(feeder.ObjectOf(boxEntity)));
        Assert.Same(live,
            retained.Batch(retained.BatchOf(feeder.ObjectOf(boxEntity))).Mesh);
        float radiusBefore = retained.Spheres[(int)feeder.ObjectOf(boxEntity).Index].W;
        ulong generationBefore = fixture.Manager.ProductGeneration;

        // PROXY semantics: rewrite the cooked source as a bigger cube, reload, and the SAME
        // reference sees the new product through its handle with no second resolve. Reference
        // equality is not a valid signal here: the collector may hand back the freed object.
        fixture.Recook(meshId, Primitives.Cube(2.0f));
        fixture.Manager.Reload(meshId);

        StaticMesh? reloaded = loadedMeshes.Get(boxEntity).Mesh.Get;
        Assert.NotNull(reloaded);
        Assert.True(IsNear(reloaded.Bounds.Max.X - reloaded.Bounds.Min.X, 2.0f));

        // The reload marked no component, but moved the resources' product generation: the next
        // sync gives the object the new mesh, and its bounds.
        Assert.NotEqual(generationBefore, fixture.Manager.ProductGeneration);
        feeder.Sync();
        Assert.Same(reloaded, retained.Batch(retained.BatchOf(feeder.ObjectOf(boxEntity))).Mesh);
        Assert.True(IsNear(retained.Spheres[(int)feeder.ObjectOf(boxEntity).Index].W,
            radiusBefore * 2.0f));
    }

    /// A DIRECT object is the procedural path, and it wins over anything the id would
    /// resolve to. It is runtime only and never serialized.
    [Fact]
    public void DirectObjectsWinOverProxiesAndSkipSerialization()
    {
        StaticMesh procedural = Primitives.Cube(2.0f);

        MeshComponent component = new MeshComponent();
        component.Mesh.SetDirect(procedural);
        Assert.Same(procedural, component.Mesh.Get);

        // Nothing to serialize.
        Assert.Equal(Guid.Empty, component.Mesh.Id);

        // An id ALONGSIDE a direct object: the object still wins.
        component.Mesh.SetId(new Guid(1, 2, 3, [4, 5, 6, 7, 8, 9, 10, 11]));
        Assert.Same(procedural, component.Mesh.Get);
    }

    /// The editor's mesh picker offers SKINNED products for a static mesh reference, a skinned
    /// mesh being one. The factory has to build the real skinned product: building it as a
    /// plain one silently drops the skinning stream and the mesh can never animate.
    [Fact]
    public void AReferenceBoundToASkinnedProductKeepsTheSkinStream()
    {
        using RenderResourceFixture fixture =
            new RenderResourceFixture("scratch_render_skinref_db");

        // A skinned cube: the static cube's streams with one skinning entry per vertex.
        StaticMesh cube = Primitives.Cube(1.0f);
        SkinnedMesh skinned = new SkinnedMesh();
        skinned.Vertices.AddRange(cube.Vertices);
        skinned.Indices.Resize(cube.Indices.Count);
        for (uint i = 0; i < cube.Indices.Count; i++)
        {
            skinned.Indices.Set(i, cube.Indices.Get(i));
        }

        skinned.SubMeshes.AddRange(cube.SubMeshes);
        skinned.Bounds = cube.Bounds;
        for (int i = 0; i < skinned.Vertices.Count; i++)
        {
            skinned.Skinning.Add(VertexSkinning.Create());
        }

        skinned.SkeletonIndex = 0;
        Guid meshId = fixture.CookSkinned("SkinnedCube", skinned);

        MeshComponent component = new MeshComponent();
        component.Mesh.SetId(meshId);
        component.Mesh.Bind(fixture.Manager);

        StaticMesh? live = component.Mesh.Get;
        Assert.NotNull(live);
        Assert.True(live.IsSkinned);
        Assert.Equal(24, live.Vertices.Count);
        SkinnedMesh? skinnedLive = live as SkinnedMesh;
        Assert.NotNull(skinnedLive);
        Assert.Equal(24, skinnedLive.SkinningStream.Length);
    }

    /// The SHAPE of the per submesh material references: the ids round trip and the list
    /// survives the resolve. Binding itself is the mesh path above; real material products
    /// would drag the whole shader stack in, so the manager here has no material factory.
    [Fact]
    public void PerSubmeshMaterialRefsRoundTripAndSurviveTheResolve()
    {
        using RenderResourceFixture fixture =
            new RenderResourceFixture("scratch_render_submesh_ref_db");

        Guid matA = new Guid(0xA1, 1, 0, [0, 0, 0, 0, 0, 0, 0, 0]);
        Guid matB = new Guid(0xB2, 2, 0, [0, 0, 0, 0, 0, 0, 0, 0]);

        Core.IO.MemoryStream blob = new Core.IO.MemoryStream();
        using (Scene scene = new Scene())
        {
            MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();
            EntityHandle entity = scene.CreateEntity("Multi");
            ref MeshComponent component = ref meshes.Add(entity);

            Ref<Material> a = new Ref<Material>(Guid.Empty);
            a.SetId(matA);
            component.Materials!.Add(a);
            Ref<Material> b = new Ref<Material>(Guid.Empty);
            b.SetId(matB);
            component.Materials.Add(b);

            BinarySerializer writer = new BinarySerializer(blob, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, scene);
            Assert.True(writer.IsOk);
        }

        using Scene loaded = new Scene();
        MeshComponentManager loadedMeshes = loaded.AddSystem<MeshComponentManager>();
        _ = blob.Seek(0, System.IO.SeekOrigin.Begin);
        {
            BinarySerializer reader = new BinarySerializer(blob, SerializeMode.Read);
            SceneSerializer.SerializeScene(reader, loaded);
            Assert.True(reader.IsOk);
        }

        EntityHandle owner = loadedMeshes.Owners[0];
        Assert.Equal(2, loadedMeshes.Get(owner).Materials!.Count);
        Assert.Equal(matA, loadedMeshes.Get(owner).Materials![0].Id);
        Assert.Equal(matB, loadedMeshes.Get(owner).Materials![1].Id);

        // Attaches the bindings; the cache itself fills at extract.
        SceneResolve.ResolveSceneResources(loaded, fixture.Manager);
        Assert.Equal(2, loadedMeshes.Get(owner).Materials!.Count);
    }

    /// The manager's live swap pair. With no resource manager the id is set and nothing is
    /// bound, which is what a bare tool gets.
    [Fact]
    public void TheManagerSwapsAMeshAndAMaterialSlotById()
    {
        using Scene scene = new Scene();
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();
        EntityHandle entity = scene.CreateEntity("Box");
        _ = meshes.Add(entity);

        Guid meshId = new Guid(1, 2, 3, [4, 5, 6, 7, 8, 9, 10, 11]);
        Guid redId = new Guid(2, 2, 3, [4, 5, 6, 7, 8, 9, 10, 11]);
        Guid blueId = new Guid(3, 2, 3, [4, 5, 6, 7, 8, 9, 10, 11]);

        Assert.True(meshes.SetMesh(entity, meshId));
        Assert.True(meshes.SetMaterial(entity, redId));

        ref readonly MeshComponent component = ref meshes.Get(entity);
        Assert.False(Unsafe.IsNullRef(in component));
        Assert.Equal(meshId, component.Mesh.Id);

        // No manager, so nothing bound.
        Assert.Null(component.Mesh.Get);

        // Slot 0 is the whole mesh slot, and the list was empty until the set.
        Assert.Single(component.Materials!);
        Assert.Equal(redId, component.Materials![0].Id);

        // A higher slot grows the list rather than failing: a mesh may be bound before its
        // materials are.
        Assert.True(meshes.SetMaterial(entity, blueId, 2));
        Assert.Equal(3, component.Materials.Count);
        Assert.Equal(blueId, component.Materials[2].Id);

        // The slot that was already set held.
        Assert.Equal(redId, component.Materials[0].Id);

        // An entity with no component, and a nonsense slot, are clean misses.
        Assert.False(meshes.SetMaterial(scene.CreateEntity("Bare"), redId));
        Assert.False(meshes.SetMaterial(entity, redId, -1));
    }
}
