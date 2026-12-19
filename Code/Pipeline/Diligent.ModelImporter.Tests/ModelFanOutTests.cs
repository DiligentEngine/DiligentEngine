using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Materials.Pipeline;
using Diligent.Models;
using Diligent.Textures.Pipeline;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.ModelImporter.Tests;

/// Dropping a model file: what lands in the project.
[Collection("ModelImporter")]
public sealed class ModelFanOutTests
{
    /// A small glTF naming its mesh, its material and its node, with one triangle in a data buffer.
    private const string GemDocument = """
        {"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0]}],
        "nodes":[{"name":"Gem","mesh":0}],
        "meshes":[{"name":"Gem","primitives":[{"attributes":{"POSITION":0},"material":0}]}],
        "materials":[{"name":"Gem","pbrMetallicRoughness":{"baseColorFactor":[0.1,0.5,0.7,1]}}],
        "buffers":[{"byteLength":36,"uri":"data:application/octet-stream;base64,AAAAAAAAAAAAAAAAAACAPwAAAAAAAAAAAAAAAAAAgD8AAAAA"}],
        "bufferViews":[{"buffer":0,"byteLength":36}],
        "accessors":[{"bufferView":0,"componentType":5126,"count":3,"type":"VEC3","min":[0,0,0],"max":[1,1,0]}]}
        """;

    [Fact]
    public void TheImporterClaimsTheModelExtensions()
    {
        ModelFileImporter importer = new ModelFileImporter();
        Assert.True(importer.Accepts("glb"));
        Assert.True(importer.Accepts("gltf"));
        Assert.True(importer.Accepts("fbx"));
        Assert.True(importer.Accepts("obj"));
        Assert.False(importer.Accepts("png"));
    }

    /// Everything inside the file becomes its own asset in a subgroup named after the file, and the
    /// manifest records what they are and how the hierarchy arranges them.
    [Fact]
    public void EverythingInTheModelFansOutIntoItsOwnSubgroup()
    {
        using ImportFixture fixture = new ImportFixture("scratch_model_fanout");
        string dropped = fixture.WriteDroppedFile("character.glb",
            "not read: the model arrives prepared");

        LoadedModel prepared = new LoadedModel();
        ModelFixture.Character(prepared.Model);

        ModelFileImporter importer = new ModelFileImporter();
        Result<Instance> imported = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, null, prepared, null);
        Assert.True(imported.IsOk);
        Instance instance = imported.Value;
        Assert.Equal("Diligent.ModelImporter.ModelManifestAsset", instance.TypeName);

        Assert.NotNull(fixture.RootGroup.GetGroup("character"));

        ModelManifestAsset? manifest = ImportFixture.ReadManifest(instance);
        Assert.NotNull(manifest);

        Assert.Equal(2, manifest.Manifest.MeshGuid.Count);
        Assert.Single(manifest.Manifest.MaterialGuid);
        Assert.NotEqual(Guid.Empty, manifest.Manifest.SkeletonGuid);
        Assert.Single(manifest.Manifest.AnimationGuid);
        Assert.Equal(4, manifest.Manifest.NodeParent.Count);

        // The skinned mesh is flagged as one, and the prop beside it is not.
        Assert.True(manifest.Manifest.MeshSkinned[0]);
        Assert.False(manifest.Manifest.MeshSkinned[1]);

        // The provenance copy lands in the sources tree under the dropped file's own name, in the
        // model's own folder (its group's).
        Assert.True(FileExists(fixture.SubPath("Sources/character/character.glb")));
    }

    /// The asset takes the image's FILE STEM, not the name authored inside the model: the fixture's
    /// image is named after something it is not, which is the shape that once produced an asset
    /// matching neither its file nor its contents.
    [Fact]
    public void ATextureIsNamedAfterItsFileAndRecordsItsProvenance()
    {
        using ImportFixture fixture = new ImportFixture("scratch_model_texture_names");
        string dropped = fixture.WriteDroppedFile("character.glb", "x");

        LoadedModel prepared = new LoadedModel();
        ModelFixture.Character(prepared.Model);

        ModelFileImporter importer = new ModelFileImporter();
        Result<Instance> imported = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, null, prepared, null);
        Assert.True(imported.IsOk);

        Group group = imported.Value.OwningGroup;
        Assert.Null(group.GetInstance("authored_name_lies"));
        Instance? texture = group.GetInstance("Texture");
        Assert.NotNull(texture);

        TextureAsset? asset = texture.ReadObject() as TextureAsset;
        Assert.NotNull(asset);
        Assert.Equal("textures/Texture.png", asset.SourceHint);
        Assert.Equal(2u, asset.EmbeddedWidth);
        Assert.Equal(2u, asset.EmbeddedHeight);
    }

    /// Re-dropping the SAME file with the group intact REUSES every instance: the identities
    /// survive, so placed references and generated prefabs keep working, and nothing duplicates
    /// itself under a numbered name.
    [Fact]
    public void ReImportingReusesTheInstancesItAlreadyCreated()
    {
        using ImportFixture fixture = new ImportFixture("scratch_model_reimport");
        string dropped = fixture.WriteDroppedFile("character.glb", "x");

        ModelFileImporter importer = new ModelFileImporter();

        LoadedModel first = new LoadedModel();
        ModelFixture.Character(first.Model);
        Result<Instance> firstImport = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, null, first, null);
        Assert.True(firstImport.IsOk);

        Group? group = fixture.RootGroup.GetGroup("character");
        Assert.NotNull(group);
        Dictionary<string, Guid> before = [];
        foreach (Instance instance in group.Instances)
        {
            before[instance.Name] = instance.Id;
        }

        Assert.True(before.Count >= 3);

        LoadedModel second = new LoadedModel();
        ModelFixture.Character(second.Model);
        Result<Instance> secondImport = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, null, second, null);
        Assert.True(secondImport.IsOk);
        Assert.Equal(firstImport.Value.Id, secondImport.Value.Id);

        Group after = fixture.RootGroup.GetGroup("character")!;

        // Nothing duplicated.
        Assert.Equal(before.Count, after.Instances.Count);
        foreach (Instance instance in after.Instances)
        {
            Assert.True(before.TryGetValue(instance.Name, out Guid id));

            // The same identity, not a fresh one.
            Assert.Equal(instance.Id, id);
        }
    }

    /// The file changed: a re-import removes what the earlier import made that this one no longer
    /// does, the mesh, the material, the textures, the skeleton and the clip of a body the file
    /// dropped, and keeps the part it still has under the same identity. What someone else put in
    /// the model's folder stays.
    [Fact]
    public void ReImportingAChangedFileRemovesWhatItNoLongerHas()
    {
        using ImportFixture fixture = new ImportFixture("scratch_model_reimport_stale");
        string dropped = fixture.WriteDroppedFile("character.glb", "x");
        ModelFileImporter importer = new ModelFileImporter();

        LoadedModel first = new LoadedModel();
        ModelFixture.Character(first.Model);
        Result<Instance> firstImport = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, null, first, null);
        Assert.True(firstImport.IsOk);
        ModelManifestAsset firstManifest = ImportFixture.ReadManifest(firstImport.Value)!;
        Guid prop = firstManifest.Manifest.MeshGuid[1];
        List<Guid> made = [.. firstManifest.Imported];
        Assert.Contains(prop, made);
        Assert.True(made.Count >= 6); // two meshes, a material, two textures, skeleton, clip

        Group group = fixture.RootGroup.GetGroup("character")!;
        Instance? notes = group.CreateInstance("Notes", "Diligent.Materials.Pipeline.MaterialAsset");
        Assert.NotNull(notes);

        LoadedModel second = new LoadedModel();
        PropOnly(second.Model);
        Result<Instance> secondImport = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, null, second, null);
        Assert.True(secondImport.IsOk);
        Assert.Equal(firstImport.Value.Id, secondImport.Value.Id);

        ModelManifestAsset secondManifest = ImportFixture.ReadManifest(secondImport.Value)!;
        Assert.Equal([prop], secondManifest.Manifest.MeshGuid);
        foreach (Guid id in made)
        {
            Assert.Equal(secondManifest.Imported.Contains(id), fixture.Db.GetInstance(id) != null);
        }

        Assert.NotNull(fixture.Db.GetInstance(prop));
        Assert.NotNull(fixture.Db.GetInstance(notes.Id));
        Assert.NotNull(fixture.Db.GetInstance(firstImport.Value.Id));
    }

    /// A manifest written before imports recorded what they made: a re-import still removes the
    /// meshes and materials it lists and the new one does not.
    [Fact]
    public void ReImportingOverAnOlderManifestRemovesWhatItListedAndNoLongerHas()
    {
        using ImportFixture fixture = new ImportFixture("scratch_model_reimport_older");
        string dropped = fixture.WriteDroppedFile("character.glb", "x");
        ModelFileImporter importer = new ModelFileImporter();

        LoadedModel first = new LoadedModel();
        ModelFixture.Character(first.Model);
        Result<Instance> firstImport = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, null, first, null);
        Assert.True(firstImport.IsOk);
        ModelManifestAsset older = ImportFixture.ReadManifest(firstImport.Value)!;
        older.Imported.Clear();
        Assert.True(firstImport.Value.WriteObject(older).IsOk);
        Guid body = older.Manifest.MeshGuid[0];
        Guid prop = older.Manifest.MeshGuid[1];
        Guid skin = older.Manifest.MaterialGuid[0];

        LoadedModel second = new LoadedModel();
        PropOnly(second.Model);
        Assert.True(importer.Import(dropped, fixture.Context, fixture.RootGroup, null, second,
            null).IsOk);

        Assert.Null(fixture.Db.GetInstance(body));
        Assert.Null(fixture.Db.GetInstance(skin));
        Assert.NotNull(fixture.Db.GetInstance(prop));
    }

    /// A material the user changed after the import (its shader, its values) is kept by a
    /// re-import, where it was reset to the import's; one left as the import wrote it takes what
    /// the file says now. A manifest from before imports recorded what they wrote keeps a material
    /// whose shader someone chose.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReImportingKeepsAMaterialChangedSinceAndRefreshesOneThatWasNot(bool olderManifest)
    {
        using ImportFixture fixture = new ImportFixture(
            olderManifest ? "scratch_model_reimport_mat_older" : "scratch_model_reimport_mat");
        string dropped = fixture.WriteDroppedFile("character.glb", "x");
        ModelFileImporter importer = new ModelFileImporter();

        LoadedModel first = new LoadedModel();
        ModelFixture.Character(first.Model);
        Result<Instance> firstImport = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, null, first, null);
        Assert.True(firstImport.IsOk);
        ModelManifestAsset manifest = ImportFixture.ReadManifest(firstImport.Value)!;
        Instance material = fixture.Db.GetInstance(manifest.Manifest.MaterialGuid[0])!;
        string importedShader = ((MaterialAsset)material.ReadObject()!).Source.ShaderName;
        if (olderManifest)
        {
            manifest.MaterialWritten.Clear();
            Assert.True(firstImport.Value.WriteObject(manifest).IsOk);
        }

        // Left as written, it follows the file: the second import's colour reaches it.
        LoadedModel recoloured = new LoadedModel();
        ModelFixture.Character(recoloured.Model);
        recoloured.Model.Materials[0].BaseColorFactor = new Float4(1, 0, 0, 1);
        Assert.True(importer.Import(dropped, fixture.Context, fixture.RootGroup, null,
            recoloured, null).IsOk);
        MaterialAsset refreshed = (MaterialAsset)material.ReadObject()!;
        Assert.Equal(importedShader, refreshed.Source.ShaderName);
        Assert.Equal(new Float4(1, 0, 0, 1), BaseColor(refreshed));

        // Changed by the user: a shader of their choosing. A re-import keeps it, values and all.
        refreshed.Source.ShaderName = "unlit";
        Assert.True(material.WriteObject(refreshed).IsOk);
        if (olderManifest)
        {
            ModelManifestAsset again = ImportFixture.ReadManifest(firstImport.Value)!;
            again.MaterialWritten.Clear();
            Assert.True(firstImport.Value.WriteObject(again).IsOk);
        }

        LoadedModel third = new LoadedModel();
        ModelFixture.Character(third.Model);
        Assert.True(importer.Import(dropped, fixture.Context, fixture.RootGroup, null, third,
            null).IsOk);
        MaterialAsset kept = (MaterialAsset)material.ReadObject()!;
        Assert.Equal("unlit", kept.Source.ShaderName);
        Assert.Equal(new Float4(1, 0, 0, 1), BaseColor(kept));
        Assert.Equal(material.Id,
            ImportFixture.ReadManifest(firstImport.Value)!.Manifest.MaterialGuid[0]);
    }

    /// A material's base colour, from its uniform defaults.
    private static Float4 BaseColor(MaterialAsset asset)
    {
        int index = asset.Source.PropertyNames.IndexOf("BaseColor");
        Assert.True(index >= 0);
        int offset = (int)asset.Source.PropertyOffsets[index];
        byte[] bytes = [.. asset.Source.UniformDefaults];
        return new Float4(BitConverter.ToSingle(bytes, offset),
            BitConverter.ToSingle(bytes, offset + 4), BitConverter.ToSingle(bytes, offset + 8),
            BitConverter.ToSingle(bytes, offset + 12));
    }

    /// The character with its body gone: the prop alone, unmaterialled, on one node.
    private static void PropOnly(Models.Model model)
    {
        model.Name = "character";
        ModelMesh mesh = MeshFixture.Row("Prop", 10.0f, 3, [0, 1, 2]);
        mesh.AddPart(new ModelMeshPart(0, 3, 0));
        _ = model.AddMesh(mesh);
        _ = model.AddBone(new ModelBone
        {
            Name = "PropNode",
            MeshIndex = 0,
        });
        model.CalculateBounds();
    }

    /// A model whose material is named like the model itself (a kit's Gem_Blue.gltf has a material
    /// "Gem_Blue"): the material takes a suffix, and the manifest keeps the file's name and its own
    /// instance, rather than being written into the material's.
    [Fact]
    public void AMaterialNamedLikeTheModelLeavesTheManifestItsOwnInstance()
    {
        using ImportFixture fixture = new ImportFixture("scratch_gltf_samename");
        string dropped = fixture.WriteDroppedFile("Gem.gltf", GemDocument);

        ModelFileImporter importer = new ModelFileImporter();
        Result<Instance> imported = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, null, null, null);
        Assert.True(imported.IsOk);
        Instance instance = imported.Value;
        Assert.Equal("Gem", instance.Name);
        Assert.Equal("Diligent.ModelImporter.ModelManifestAsset", instance.TypeName);

        ModelManifestAsset? manifest = ImportFixture.ReadManifest(instance);
        Assert.NotNull(manifest);
        Assert.Single(manifest.Manifest.MaterialGuid);

        // The material is its own instance, a MaterialAsset under a suffixed name.
        Instance? material = fixture.Db.GetInstance(manifest.Manifest.MaterialGuid[0]);
        Assert.NotNull(material);
        Assert.NotSame(instance, material);
        Assert.Equal("Gem.2", material.Name);
        Assert.Equal("Diligent.Materials.Pipeline.MaterialAsset", material.TypeName);
    }

    /// The database holds names case aside ("Skeleton" and "skeleton" are one file on some file
    /// systems), so a part named like the model in another case takes a suffix as one named alike
    /// does: a file named Skeleton with an unnamed skin gave its skeleton "skeleton", and the
    /// manifest's "Skeleton" was then refused, failing the import. Imported again, each part keeps
    /// its instance.
    [Fact]
    public void APartNamedLikeTheModelInAnotherCaseLeavesTheManifestItsOwnName()
    {
        using ImportFixture fixture = new ImportFixture("scratch_gltf_casename");
        ModelFileImporter importer = new ModelFileImporter();

        // A skinned model whose file is named like its unnamed skin's skeleton, in another case.
        string dropped = fixture.WriteDroppedFile("Skeleton.glb",
            "not read: the model arrives prepared");
        LoadedModel first = new LoadedModel();
        ModelFixture.Character(first.Model);
        first.Model.Skins[0].Name = string.Empty;
        Result<Instance> imported = importer.Import(dropped, fixture.Context,
            fixture.RootGroup, null, first, null);
        Assert.True(imported.IsOk);
        Instance model = imported.Value;
        Assert.Equal("Skeleton", model.Name);
        ModelManifestAsset? manifest = ImportFixture.ReadManifest(model);
        Assert.NotNull(manifest);
        Instance? skeleton = fixture.Db.GetInstance(manifest.Manifest.SkeletonGuid);
        Assert.NotNull(skeleton);
        Assert.Equal("skeleton.2", skeleton.Name);

        // A material named like the model in another case takes a suffix the same way, and so does a
        // mesh whose name the model's folder already holds in another case, from before (a mesh too:
        // one held in another case is another entry's, whatever its type).
        Instance? stray = fixture.RootGroup.CreateGroup("Gem")!
            .CreateInstance("SHARD", "Diligent.Geometry.Pipeline.StaticMeshAsset");
        Assert.NotNull(stray);
        string gemFile = fixture.WriteDroppedFile("Gem.gltf", """
            {"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0]}],
            "nodes":[{"name":"Gem","mesh":0}],
            "meshes":[{"name":"Shard","primitives":[{"attributes":{"POSITION":0},"material":0}]}],
            "materials":[{"name":"gem","pbrMetallicRoughness":{"baseColorFactor":[0.1,0.5,0.7,1]}}],
            "buffers":[{"byteLength":36,"uri":"data:application/octet-stream;base64,AAAAAAAAAAAAAAAAAACAPwAAAAAAAAAAAAAAAAAAgD8AAAAA"}],
            "bufferViews":[{"buffer":0,"byteLength":36}],
            "accessors":[{"bufferView":0,"componentType":5126,"count":3,"type":"VEC3","min":[0,0,0],"max":[1,1,0]}]}
            """);
        Result<Instance> gemImported = importer.Import(gemFile, fixture.Context,
            fixture.RootGroup, null, null, null);
        Assert.True(gemImported.IsOk);
        Instance gem = gemImported.Value;
        Assert.Equal("Gem", gem.Name);
        ModelManifestAsset? gemManifest = ImportFixture.ReadManifest(gem);
        Assert.NotNull(gemManifest);
        Assert.Single(gemManifest.Manifest.MaterialGuid);
        Instance? material = fixture.Db.GetInstance(gemManifest.Manifest.MaterialGuid[0]);
        Assert.NotNull(material);
        Assert.Equal("gem.2", material.Name);
        Assert.Single(gemManifest.Manifest.MeshGuid);
        Instance? mesh = fixture.Db.GetInstance(gemManifest.Manifest.MeshGuid[0]);
        Assert.NotNull(mesh);
        Assert.Equal("Shard.2", mesh.Name);
        Assert.NotSame(stray, mesh);

        // A model whose own name its folder holds in another case, a manifest left from before: the
        // new manifest takes the next free name and leaves that one as it was.
        Instance? held = fixture.RootGroup.CreateGroup("Lamp")!
            .CreateInstance("LAMP", "Diligent.ModelImporter.ModelManifestAsset");
        Assert.NotNull(held);
        string lampFile = fixture.WriteDroppedFile("Lamp.gltf", """
            {"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0]}],
            "nodes":[{"name":"Lamp","mesh":0}],
            "meshes":[{"name":"Shade","primitives":[{"attributes":{"POSITION":0}}]}],
            "buffers":[{"byteLength":36,"uri":"data:application/octet-stream;base64,AAAAAAAAAAAAAAAAAACAPwAAAAAAAAAAAAAAAAAAgD8AAAAA"}],
            "bufferViews":[{"buffer":0,"byteLength":36}],
            "accessors":[{"bufferView":0,"componentType":5126,"count":3,"type":"VEC3","min":[0,0,0],"max":[1,1,0]}]}
            """);
        Result<Instance> lampImported = importer.Import(lampFile, fixture.Context,
            fixture.RootGroup, null, null, null);
        Assert.True(lampImported.IsOk);
        Assert.NotSame(held, lampImported.Value);
        Assert.Equal("Lamp.2", lampImported.Value.Name);
        Assert.Equal("LAMP", held.Name);

        // Imported again, each part keeps its instance.
        LoadedModel second = new LoadedModel();
        ModelFixture.Character(second.Model);
        second.Model.Skins[0].Name = string.Empty;
        Result<Instance> again = importer.Import(dropped, fixture.Context, fixture.RootGroup,
            null, second, null);
        Assert.True(again.IsOk);
        Assert.Equal(model.Id, again.Value.Id);
        ModelManifestAsset? againManifest = ImportFixture.ReadManifest(again.Value);
        Assert.NotNull(againManifest);
        Assert.Equal(manifest.Manifest.SkeletonGuid, againManifest.Manifest.SkeletonGuid);
    }
}
