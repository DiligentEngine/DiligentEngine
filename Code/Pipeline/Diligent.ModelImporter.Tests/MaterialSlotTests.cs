using System;
using System.Collections.Generic;
using Diligent.Geometry;
using Diligent.Models;
using Diligent.Models.Resource;
using Xunit;

namespace Diligent.ModelImporter.Tests;

/// The per mesh material slots: what a mesh's parts claim, and what its cooked submeshes index once
/// they are remapped onto those slots.
[Collection("ModelImporter")]
public sealed class MaterialSlotTests
{
    [Fact]
    public void ASlotListNamesEachMaterialOnceInFirstAppearanceOrder()
    {
        // Three parts over two materials, one part with none.
        ModelMesh mesh = PartedMesh([7, 3, 7, -1]);

        List<int> slots = [];
        MeshConvert.CollectMaterialSlots(mesh, slots);
        Assert.Equal(2, slots.Count);

        // First appearance, not sorted.
        Assert.Equal(7, slots[0]);
        Assert.Equal(3, slots[1]);
    }

    [Fact]
    public void CookedSubmeshesIndexTheSlotsRatherThanTheModelsMaterials()
    {
        ModelMesh mesh = PartedMesh([7, 3, 7, -1]);

        StaticMeshSource source = new StaticMeshSource();
        MeshConvert.CopyParts(mesh, source);
        Assert.Equal(4, source.SubMaterial.Count);
        Assert.Equal(0, source.SubMaterial[0]);
        Assert.Equal(1, source.SubMaterial[1]);

        // The repeat reads the SAME slot.
        Assert.Equal(0, source.SubMaterial[2]);

        // No material claims no slot.
        Assert.Equal(-1, source.SubMaterial[3]);
    }

    [Fact]
    public void TheManifestCutsTheConcatenatedSlotsPerMesh()
    {
        ModelManifestSource manifest = new ModelManifestSource();
        manifest.AddMeshMaterialSlots([7, 3]);

        // A held LOD slot draws nothing.
        manifest.AddMeshMaterialSlots(default);
        manifest.AddMeshMaterialSlots([2]);

        Assert.Equal(2, manifest.MaterialSlotsOf(0).Length);
        Assert.Equal(3, manifest.MaterialSlotsOf(0)[1]);
        Assert.True(manifest.MaterialSlotsOf(1).IsEmpty);
        Assert.Equal(1, manifest.MaterialSlotsOf(2).Length);
        Assert.Equal(2, manifest.MaterialSlotsOf(2)[0]);

        // Out of range, and a manifest that recorded nothing, both read as no slots.
        Assert.True(manifest.MaterialSlotsOf(3).IsEmpty);
        Assert.True(manifest.MaterialSlotsOf(-1).IsEmpty);
        Assert.True(new ModelManifestSource().MaterialSlotsOf(0).IsEmpty);
    }

    private static ModelMesh PartedMesh(ReadOnlySpan<int> materialIndices)
    {
        ModelMesh mesh = MeshFixture.Row("parted", 0.0f, 3, [0, 1, 2, 0, 1, 2]);
        for (int i = 0; i < materialIndices.Length; i++)
        {
            mesh.AddPart(new ModelMeshPart(i * 3, 3, materialIndices[i]));
        }

        return mesh;
    }
}
