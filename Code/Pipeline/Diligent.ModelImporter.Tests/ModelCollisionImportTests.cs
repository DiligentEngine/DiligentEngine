using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Models.Resource;
using Diligent.Physics.Pipeline;
using Xunit;

namespace Diligent.ModelImporter.Tests;

/// Collision shapes beside the meshes they are cooked from.
[Collection("ModelImporter")]
public sealed class ModelCollisionImportTests
{
    /// The collision array PARALLELS the meshes: a static mesh gets a shape, a skinned one stays
    /// empty, because a shape cooked from the bind pose is wrong the moment anything animates.
    [Fact]
    public void OnlyStaticMeshesGetAShape()
    {
        using ImportFixture fixture = new ImportFixture("scratch_model_collision");
        string dropped = fixture.WriteDroppedFile("character.glb", "x");

        LoadedModel prepared = new LoadedModel();
        ModelFixture.Character(prepared.Model);

        ModelImportOptions options = new ModelImportOptions
        {
            GenerateCollision = true,
            CollisionConvex = true,
        };

        ModelFileImporter importer = new ModelFileImporter();
        Result<Instance> imported = importer.Import(dropped, fixture.Context, fixture.RootGroup,
            options, prepared, null);
        Assert.True(imported.IsOk);

        ModelManifestAsset? manifest = ImportFixture.ReadManifest(imported.Value);
        Assert.NotNull(manifest);

        ModelManifestSource source = manifest.Manifest;
        Assert.Equal(source.MeshGuid.Count, source.CollisionGuid.Count);

        int shapeCount = 0;
        for (int i = 0; i < source.CollisionGuid.Count; i++)
        {
            if (source.MeshSkinned[i])
            {
                Assert.Equal(Guid.Empty, source.CollisionGuid[i]);
                continue;
            }

            Assert.NotEqual(Guid.Empty, source.CollisionGuid[i]);
            shapeCount++;

            Instance? instance = fixture.Db.GetInstance(source.CollisionGuid[i]);
            Assert.NotNull(instance);
            CollisionShapeAsset? shape = instance.ReadObject() as CollisionShapeAsset;
            Assert.NotNull(shape);
            Assert.Equal(source.MeshGuid[i], shape.SourceMesh);
            Assert.Equal(CollisionCookKind.ConvexHull, shape.Cook);
        }

        Assert.Equal(1, shapeCount);
    }
}
