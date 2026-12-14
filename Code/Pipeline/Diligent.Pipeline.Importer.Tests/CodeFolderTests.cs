using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.VFS;
using Diligent.Xml.Serialization;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using Path = Diligent.Core.IO.Path;

namespace Diligent.Pipeline.Importer.Tests;

/// Where an import's copies land: in its folder under the sources (an asset group's), and a name
/// starting Code/ in the project's code folder, beside Sources/.
[Collection(ImporterAssetCollection.Name)]
public sealed class CodeFolderTests
{
    /// A copy into Code, which the context's code folder holds: the name carries the folder
    /// (Code/Hero.as), the file lands in the code folder, a second file of that name goes beside it
    /// (Code/Hero.2.as), the ledger keys the names with their folder, a deeper folder is made when
    /// missing, and a copy with no folder still lands at the sources' root.
    [Fact]
    public void ACopyIntoCodeLandsInTheProjectsCodeFolder()
    {
        const string root = "scratch_importer_code";
        _ = RemoveDirectoryRecursive(root);
        try
        {
            string dir = Path.Join(CurrentDirectory, root);
            string sources = Path.Join(dir, "Sources");
            string code = Path.Join(dir, "Code");
            string one = Path.Join(dir, "one");
            string two = Path.Join(dir, "two");
            foreach (string folder in new[] { sources, code, one, two })
            {
                Assert.True(CreateDirectory(folder));
            }

            NativeFileSystem sourcesMount = new NativeFileSystem(sources);
            sourcesMount.MapFolder(SourceGroups.Code, code);
            ImportContext context = new ImportContext(sourcesMount)
            {
                LedgerPath = ImportPaths.ImportLedgerPath(Path.Join(dir, ".cache")),
                Folder = "Code",
            };

            string first = Write(one, "Hero.as", "first");
            Result<string> a = ImportPaths.CopyIntoSources(context, first, false);
            Assert.True(a.IsOk);
            Assert.Equal("Code/Hero.as", a.Value);
            Assert.True(FileExists(Path.Join(code, "Hero.as")));
            Assert.False(FileExists(Path.Join(sources, "Hero.as")));
            Assert.Equal(Path.Join(code, "Hero.as"), context.FileOf("Code/Hero.as"));
            Assert.Equal(first, ImportPaths.ImportOriginOf(context.LedgerPath, "Code/Hero.as"));

            string second = Write(two, "Hero.as", "second");
            Result<string> b = ImportPaths.CopyIntoSources(context, second, true);
            Assert.True(b.IsOk);
            Assert.Equal("Code/Hero.2.as", b.Value);
            Assert.True(FileExists(Path.Join(code, "Hero.2.as")));

            // In a group's folder: the name carries it, the file lands under it (made when
            // missing).
            ImportContext inGroup = new ImportContext(sourcesMount);
            inGroup.CopyFrom(context);
            inGroup.Folder = "Code/Heroes/Melee";
            Result<string> grouped = ImportPaths.CopyIntoSources(inGroup, first, true);
            Assert.True(grouped.IsOk);
            Assert.Equal("Code/Heroes/Melee/Hero.as", grouped.Value);
            Assert.True(FileExists(Path.Join(code, "Heroes/Melee/Hero.as")));
            Assert.Equal("Code", context.Folder);
            ImportContext artGroup = new ImportContext(sourcesMount)
            {
                Folder = "Textures/UI",
            };
            Assert.Equal("Textures/UI/x.png", artGroup.InFolder("x.png"));

            // A copy with no folder still lands in Sources.
            ImportContext plain = new ImportContext(sourcesMount);
            plain.CopyFrom(context);
            plain.Folder = string.Empty;
            Result<string> c = ImportPaths.CopyIntoSources(plain, second, true);
            Assert.True(c.IsOk);
            Assert.Equal("Hero.as", c.Value);
            Assert.True(FileExists(Path.Join(sources, "Hero.as")));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    /// A single asset's copy goes in its group's folder, under Code/ when the importer says code;
    /// the same file imported again into its group is its own earlier import (its file name, in the
    /// group's folder) and overwrites its copy in place.
    [Fact]
    public void AClaimedAssetsCopyGoesInItsGroupsFolder()
    {
        ImporterTestTypes.RegisterAll();
        const string root = "scratch_importer_group_folder";
        _ = RemoveDirectoryRecursive(root);
        try
        {
            string dir = Path.Join(CurrentDirectory, root);
            string sources = Path.Join(dir, "Sources");
            string code = Path.Join(dir, "Code");
            string content = Path.Join(dir, "Content");
            string outside = Path.Join(dir, "outside");
            foreach (string folder in new[] { sources, code, content, outside })
            {
                Assert.True(CreateDirectory(folder));
            }

            NativeFileSystem mount = new NativeFileSystem(content);
            SerializerFactory factory = (stream, mode) => new XmlSerializerContext(stream, mode);
            ContentDatabase database = new ContentDatabase(mount, factory, "asset");
            Group ui = database.RootGroup.CreateGroup("Textures")!.CreateGroup("UI")!;
            const string typeName = "Diligent.Pipeline.Importer.Tests.SourcedAsset";
            NativeFileSystem sourcesMount = new NativeFileSystem(sources);
            sourcesMount.MapFolder(SourceGroups.Code, code);
            ImportContext context = new ImportContext(sourcesMount)
            {
                LedgerPath = ImportPaths.ImportLedgerPath(Path.Join(dir, ".cache")),
            };

            string png = Write(outside, "icon.png", "png");
            Result<Instance> claimed = ImportPaths.ClaimSingleAsset(context, ui, null, png,
                typeName, out string fileName);
            Assert.True(claimed.IsOk);
            Instance instance = claimed.Value;
            Assert.Equal("Textures/UI/icon.png", fileName);
            Assert.True(FileExists(Path.Join(sources, "Textures/UI/icon.png")));
            Assert.Equal(string.Empty, context.Folder);
            SourcedAsset asset = new SourcedAsset();
            asset.FileName.Set(fileName);
            Assert.True(instance.WriteObject(asset).IsOk);

            // The same file again, changed: its own copy in the group's folder takes the bytes.
            _ = Write(outside, "icon.png", "png, edited");
            ImportClash clash = new ImportClash();
            Result<Instance> reclaimed = ImportPaths.ClaimSingleAsset(context, ui, null, png,
                typeName, out string again, clash);
            Assert.True(reclaimed.IsOk);
            Assert.Same(instance, reclaimed.Value);
            Assert.Equal(ImportClashKind.Reimport, clash.Kind);
            Assert.Equal("Textures/UI/icon.png", again);
            Assert.False(FileExists(Path.Join(sources, "Textures/UI/icon.2.png")));

            // Code: under Code/, in the group's folder there; at the root group, Code/ itself.
            string script = Write(outside, "Hero.as", "class Hero {}");
            Assert.True(ImportPaths.ClaimSingleAsset(context, ui, null, script, typeName,
                out string scriptName, null, SourceGroups.Code).IsOk);
            Assert.Equal("Code/Textures/UI/Hero.as", scriptName);
            Assert.True(FileExists(Path.Join(code, "Textures/UI/Hero.as")));
            string tool = Write(outside, "Tool.as", "class Tool {}");
            Assert.True(ImportPaths.ClaimSingleAsset(context, database.RootGroup, null, tool,
                typeName, out string toolName, null, SourceGroups.Code).IsOk);
            Assert.Equal("Code/Tool.as", toolName);
            Assert.True(FileExists(Path.Join(code, "Tool.as")));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    /// Before the ledger knew a file, its own earlier import was told by the file name; in a
    /// group's folder it is the name after the folder that decides.
    [Fact]
    public void AnEarlierImportInAGroupsFolderIsToldByItsFileName()
    {
        ImporterTestTypes.RegisterAll();
        const string root = "scratch_importer_clash_folder";
        _ = RemoveDirectoryRecursive(root);
        Assert.True(CreateDirectory(root));
        try
        {
            NativeFileSystem mount = new NativeFileSystem(root);
            SerializerFactory factory = (stream, mode) => new XmlSerializerContext(stream, mode);
            ContentDatabase database = new ContentDatabase(mount, factory, "asset");
            Group textures = database.RootGroup.CreateGroup("Textures")!;
            const string typeName = "Diligent.Pipeline.Importer.Tests.SourcedAsset";
            SourcedAsset asset = new SourcedAsset();
            asset.FileName.Set("Textures/stone.png");
            Assert.True(textures.CreateInstance("stone", typeName)!.WriteObject(asset).IsOk);

            ImportClash clash = new ImportClash();
            ImportPaths.FindImportClash(textures, "stone", typeName, "/elsewhere/stone.png",
                string.Empty, clash);
            Assert.Equal(ImportClashKind.Reimport, clash.Kind);
            ImportPaths.FindImportClash(textures, "stone", typeName, "/elsewhere/other.png",
                string.Empty, clash);
            Assert.Equal(ImportClashKind.SameType, clash.Kind);

            // And its stored selection is found by that name too.
            ImportPlan plan = new ImportPlan();
            ImportPaths.SingleAssetStoredSelection(textures, "/elsewhere/stone.png", typeName,
                plan);
            Assert.Single(plan.Entries);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }

    private static string Write(string folder, string name, string text)
    {
        string path = Path.Join(folder, name);
        Assert.True(WriteFile(path, Encoding.UTF8.GetBytes(text)).IsOk);
        return path;
    }
}
