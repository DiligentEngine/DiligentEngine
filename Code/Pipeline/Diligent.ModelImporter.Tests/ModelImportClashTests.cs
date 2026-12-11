using Diligent.Content;
using Diligent.Core;
using Diligent.Pipeline.Importer;
using Xunit;

namespace Diligent.ModelImporter.Tests;

/// A model claims its folder by the import's clash rule (ImportPaths.FindImportClash): the same file
/// again is a re-import in place (its manifest's guid kept); another folder's file of the same name
/// is refused, or kept beside in the next folder ("character.2") with its own copy in that folder
/// under the sources tree, the first model's untouched.
[Collection("ModelImporter")]
public sealed class ModelImportClashTests
{
    [Fact]
    public void TheSameFileReimportsInPlaceAnotherFileOfItsNameIsRefusedOrKeptBeside()
    {
        using ImportFixture fixture = new ImportFixture("scratch_model_clash");
        fixture.Context.LedgerPath = ImportPaths.ImportLedgerPath(fixture.SubPath(".cache"));
        string dropped = fixture.WriteDroppedFile("character.glb",
            "not read: the model arrives prepared");

        // Another folder's character.glb: another file (a different model) of the same name.
        fixture.WriteBeside("elsewhere/character.glb", "another model");
        string other = fixture.SubPath("elsewhere/character.glb");

        IFileImporter importer = new ModelFileImporter();
        Group root = fixture.RootGroup;
        Result<Instance> first = ImportPrepared(importer, dropped, fixture);
        Assert.True(first.IsOk);
        System.Guid manifest = first.Value.Id;
        ImportClash reimport = new ImportClash();
        importer.FindClash(root, dropped, null, fixture.Context.LedgerPath, reimport);
        Assert.Equal(ImportClashKind.Reimport, reimport.Kind);
        Result<Instance> again = ImportPrepared(importer, dropped, fixture);
        Assert.True(again.IsOk);
        Assert.Equal(manifest, again.Value.Id);
        Assert.Null(root.GetGroup("character.2"));

        ImportClash clash = new ImportClash();
        importer.FindClash(root, other, null, fixture.Context.LedgerPath, clash);
        Assert.Equal(ImportClashKind.SameType, clash.Kind);
        Assert.False(ImportPrepared(importer, other, fixture).IsOk);
        fixture.Context.OnConflict = ImportConflictChoice.KeepBoth;
        Result<Instance> beside = ImportPrepared(importer, other, fixture);
        Assert.True(beside.IsOk);
        Assert.NotEqual(manifest, beside.Value.Id);
        Group? second = root.GetGroup("character.2");
        Assert.NotNull(second);
        Assert.Equal(second, beside.Value.OwningGroup);

        // Each in its own folder (its group's), the file keeping its name.
        Assert.Equal("character.2/character.glb", FileOf(beside.Value));
        Assert.Equal("character/character.glb", FileOf(fixture.Db.GetInstance(manifest)!));
    }

    /// The import window lists a model file by its manifest's icon; the clash check still sees no
    /// single asset type, the model keeping its own names apart.
    [Fact]
    public void AModelFileIsListedByItsManifestWhileItNamesNoSingleAssetType()
    {
        IFileImporter importer = new ModelFileImporter();
        Assert.True(importer.AssetTypeName("rider.glb").Length == 0,
            "several assets: it keeps its own names apart");
        Assert.Equal("Diligent.ModelImporter.ModelManifestAsset",
            importer.ListedTypeName("rider.glb"));
    }

    private static Result<Instance> ImportPrepared(IFileImporter importer, string path,
        ImportFixture fixture)
    {
        LoadedModel prepared = new LoadedModel();
        ModelFixture.Character(prepared.Model);
        return importer.Import(path, fixture.Context, fixture.RootGroup, null, prepared, null);
    }

    private static string FileOf(Instance instance)
    {
        ModelManifestAsset? manifest = ImportFixture.ReadManifest(instance);
        Assert.NotNull(manifest);
        return manifest.FileName.Value;
    }
}
