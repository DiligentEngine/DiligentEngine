using System;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Render;
using Diligent.Resource;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Render.Tests;

/// The per submesh material cache, which extraction refreshes from the refs EVERY frame.
public sealed class MaterialCacheTests
{
    /// The multi material symptom: slots that resolve AFTER the first frame, a cook finishing
    /// in the background, must not stay null. The cache is not a one shot resolve time
    /// snapshot, so a late bind heals without reopening anything.
    [Fact]
    public void ExtractionRefreshesTheCacheFromTheRefsEveryFrame()
    {
        using Scene scene = new Scene("world");
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();

        StaticMesh cube = Primitives.Cube(1.0f);
        Material matA = new MaterialBuilder("a").Shader("forward").Build();
        Material matB = new MaterialBuilder("b").Shader("forward").Build();

        EntityHandle entity = scene.CreateEntity("multi");
        ref MeshComponent component = ref meshes.Add(entity);
        component.Mesh.SetDirect(cube);

        // Two slots: the first resolved, the second a bare id, which is the pre cook state.
        Ref<Material> resolved = new Ref<Material>(Guid.Empty);
        resolved.SetDirect(matA);
        component.Materials!.Add(resolved);

        Ref<Material> late = new Ref<Material>(Guid.Empty);
        late.SetId(new Guid(1, 2, 3, [4, 5, 6, 7, 8, 9, 10, 11]));
        component.Materials.Add(late);

        scene.UpdateTransforms();

        using (ExtractedScene first = new ExtractedScene())
        {
            RenderExtract.ExtractSceneInto(scene, first);
            Assert.Equal(1, first.Size);
            MeshRenderData data = (MeshRenderData)first.Items[0]!;

            // Slot zero doubles as the whole mesh material.
            Assert.Same(matA, data.Material);
            Assert.Equal(2, data.SubmeshMaterialCount);

            // Not cooked yet.
            Assert.Null(data.SubmeshMaterials.Span[1]);
        }

        // The cook lands. A direct adopt stands in for the proxy binding.
        {
            ref MeshComponent live = ref meshes.Edit(entity);
            Ref<Material> healed = live.Materials![1];
            healed.SetDirect(matB);
            live.Materials[1] = healed;
        }

        using (ExtractedScene second = new ExtractedScene())
        {
            RenderExtract.ExtractSceneInto(scene, second);
            Assert.Equal(1, second.Size);
            MeshRenderData data = (MeshRenderData)second.Items[0]!;

            // Healed, with no reopen.
            Assert.Same(matB, data.SubmeshMaterials.Span[1]);
        }

        // A SINGLE entry list is the whole mesh path with no submesh routing, which is how the
        // older single material setup is served through the same array.
        meshes.Edit(entity).Materials!.RemoveAt(1);
        using (ExtractedScene third = new ExtractedScene())
        {
            RenderExtract.ExtractSceneInto(scene, third);
            MeshRenderData data = (MeshRenderData)third.Items[0]!;
            Assert.Same(matA, data.Material);
            Assert.Equal(0, data.SubmeshMaterialCount);
        }
    }

    /// An instanced mesh of several parts (a guest's body, gown and mask) carries a material per
    /// submesh slot, as a mesh does: slot 0 is the primary, several slots route per submesh, and
    /// the view is refreshed from the refs every frame.
    [Fact]
    public void AnInstancedMaterialListDrawsAPartPerSlotAndLateBindsHeal()
    {
        using Scene scene = new Scene("world");
        InstancedMeshComponentManager sets = scene.AddSystem<InstancedMeshComponentManager>();

        StaticMesh cube = Primitives.Cube(1.0f);
        Material matA = new MaterialBuilder("a").Shader("forward").Build();
        Material matB = new MaterialBuilder("b").Shader("forward").Build();

        EntityHandle crowd = scene.CreateEntity("crowd");
        ref InstancedMeshComponent component = ref sets.Add(crowd);
        component.Mesh.SetDirect(cube);
        Ref<Material> resolved = new Ref<Material>(Guid.Empty);
        resolved.SetDirect(matA);
        component.Materials!.Add(resolved);
        Ref<Material> late = new Ref<Material>(Guid.Empty);
        late.SetId(new Guid(1, 2, 3, [4, 5, 6, 7, 8, 9, 10, 11]));
        component.Materials.Add(late);
        scene.UpdateTransforms();

        using (ExtractedScene first = new ExtractedScene())
        {
            RenderExtract.ExtractInstancedMeshesInto(scene, first);
            Assert.Equal(1, first.Size);
            MultiMeshRenderData data = (MultiMeshRenderData)first.Items[0]!;
            Assert.Same(matA, data.Material);
            Assert.Equal(2, data.SubmeshMaterialCount);

            // Not cooked yet.
            Assert.Null(data.SubmeshMaterials.Span[1]);
        }

        {
            ref InstancedMeshComponent live = ref sets.Edit(crowd);
            Ref<Material> healed = live.Materials![1];
            healed.SetDirect(matB);
            live.Materials[1] = healed;
        }

        using (ExtractedScene second = new ExtractedScene())
        {
            RenderExtract.ExtractInstancedMeshesInto(scene, second);
            MultiMeshRenderData data = (MultiMeshRenderData)second.Items[0]!;

            // Healed, with no reopen.
            Assert.Same(matB, data.SubmeshMaterials.Span[1]);
        }

        // One material covers the whole mesh: no submesh routing.
        sets.Edit(crowd).SetMaterial(matB);
        using (ExtractedScene third = new ExtractedScene())
        {
            RenderExtract.ExtractInstancedMeshesInto(scene, third);
            MultiMeshRenderData data = (MultiMeshRenderData)third.Items[0]!;
            Assert.Same(matB, data.Material);
            Assert.Equal(0, data.SubmeshMaterialCount);
        }

        // Runtime code with the objects in hand fills a slot each.
        sets.Edit(crowd).SetMaterials([matB, matA]);
        using (ExtractedScene fourth = new ExtractedScene())
        {
            RenderExtract.ExtractInstancedMeshesInto(scene, fourth);
            MultiMeshRenderData data = (MultiMeshRenderData)fourth.Items[0]!;
            Assert.Same(matB, data.Material);
            Assert.Equal(2, data.SubmeshMaterialCount);
            Assert.Same(matA, data.SubmeshMaterials.Span[1]);
        }
    }
}
