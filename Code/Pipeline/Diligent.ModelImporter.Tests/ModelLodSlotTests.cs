using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Models.Resource;
using Xunit;

namespace Diligent.ModelImporter.Tests;

/// A folded level still holds its manifest slot.
[Collection("ModelImporter")]
public sealed class ModelLodSlotTests
{
    /// A node names its mesh by MODEL mesh index. Dropping a folded level's entry shifted every
    /// later slot, so the node pointed at the wrong mesh or off the end of the array, and a
    /// generated prefab silently lost meshes on any model with authored levels.
    [Fact]
    public void AFoldedLevelHoldsAnEmptySlotSoNodeIndicesStayValid()
    {
        using ImportFixture fixture = new ImportFixture("scratch_model_lodslot");
        string dropped = fixture.WriteDroppedFile("lodtest.glb", "x");

        LoadedModel prepared = new LoadedModel();
        ModelFixture.LevelBeforeBase(prepared.Model);

        ModelFileImporter importer = new ModelFileImporter();
        Result<Instance> imported = importer.Import(dropped, fixture.Context, fixture.RootGroup,
            null, prepared, null);
        Assert.True(imported.IsOk);

        ModelManifestAsset? manifest = ImportFixture.ReadManifest(imported.Value);
        Assert.NotNull(manifest);

        ModelManifestSource source = manifest.Manifest;
        Assert.Equal(2, source.MeshGuid.Count);

        // The level, folded away.
        Assert.Equal(Guid.Empty, source.MeshGuid[0]);

        // The base, a real asset.
        Assert.NotEqual(Guid.Empty, source.MeshGuid[1]);
        Assert.Single(source.NodeParent);
        Assert.Equal(1, source.NodeMesh[0]);

        Group group = imported.Value.OwningGroup;
        Instance? part = group.GetInstance("Part");
        Assert.NotNull(part);
        Assert.Equal(source.MeshGuid[1], part.Id);
        Assert.Null(group.GetInstance("Part_LOD1"));
    }
}
