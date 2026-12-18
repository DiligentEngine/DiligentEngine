using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Engine.Project;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Render.Pipeline;
using Xunit;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project.Tests;

/// An asset whose file names the files that go with it, one per line, as a .gltf names its buffers
/// and images.
[Serialized]
public sealed partial class CompanionedAsset : Asset
{
    public override void CompanionFiles(string fileOnDisk, List<string> outFiles)
    {
        ArgumentNullException.ThrowIfNull(outFiles);
        if (!File.Exists(fileOnDisk))
        {
            return;
        }

        foreach (string line in File.ReadAllText(fileOnDisk, Encoding.UTF8).Split('\n'))
        {
            if (line.Length > 0)
            {
                outFiles.Add(line.TrimEnd('\r'));
            }
        }
    }
}

/// An asset that counts its reads: each read makes one. It names no file in the test that uses it
/// (a model's clip), so placing the files must make none.
[Serialized]
public sealed partial class CountedAsset : Asset
{
    public CountedAsset() => Made++;

    public static int Made { get; set; }
}

/// A code asset: its file lives in the project's Code/ folder.
///
/// THE BEEF USED ITS SCRIPT ASSETS for this (`ScriptClassAsset`, `ScriptAssemblyAsset`), which were
/// the only assets with `IsCode`. This engine has none yet, so the suite declares the smallest one
/// that is: what is under test is the PLACEMENT, which asks the asset and nothing more.
[Serialized]
public sealed partial class CodeAsset : Asset
{
    public override bool IsCode => true;
}

/// An importer of `.ad` code files for the adoption case: it imports where the file lies, as a
/// code importer does, and writes a CodeAsset naming it.
public sealed class AdoptedCodeImporter : IFileImporter
{
    public string Label => "Adopted code";

    public bool ImportsCode => true;

    public bool Accepts(string extension) => extension == "ad";

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Writes an asset through the serializable registry; see open question 6.")]
    public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
        ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(group);
        string name = IoPath.GetFileNameWithoutExtension(sourcePath);
        if (group.GetInstance(name) != null)
        {
            return Result<Instance>.Fail(ErrorCode.AlreadyExists);
        }

        Instance? instance = group.CreateInstance(name, typeof(CodeAsset).FullName!);
        if (instance == null)
        {
            return Result<Instance>.Fail(ErrorCode.Internal);
        }

        // Where it lies, under the project's Code folder: an adopted file is never copied.
        CodeAsset asset = new CodeAsset();
        string codeRoot = context.FileOf(SourceGroups.Code);
        asset.FileName.Set(
            $"{SourceGroups.Code}/{IoPath.GetRelativePath(codeRoot, sourcePath).Replace('\\', '/')}");
        Result written = instance.WriteObject(asset);
        return written.IsOk ? Result<Instance>.Ok(instance) : Result<Instance>.Fail(written.Error);
    }
}

/// A project's files follow its asset groups: Sources/&lt;group&gt;/, Code/&lt;group&gt;/ for code.
[Collection("EditorProjectContent")]
public sealed class ProjectFilePlacementTests
{
    /// A project from before its files followed their groups: everything flat under Sources/, code
    /// too. Opened, each file moves into its group's folder, code under Code/, and its asset
    /// follows (id kept, the import ledger's origin carried); a folder already at Sources/Code,
    /// which Code/ would hide, is renamed and the asset naming a file in it follows; opening again
    /// moves nothing more. The host places them (PlaceAllFiles) once its types are registered.
    [Fact]
    public void AnOlderProjectsFilesMoveIntoTheirGroupsFoldersWhenItOpens()
    {
        Register();
        using Scratch scratch = new Scratch("scratch_editor_code_move");
        string dir = scratch.Path;
        Assert.True(EditorProject.Create(dir, "P").IsOk);
        string sources = IoPath.Join(dir, ProjectLayout.SourcesDir);
        string code = IoPath.Join(dir, ProjectLayout.CodeDir);
        string ledger = ImportPaths.ImportLedgerPath(IoPath.Join(dir, ProjectLayout.CacheDir));

        Guid heroId;
        Guid projectId;
        Guid notesId;
        Guid tilesId;
        {
            // As an older editor left it: the assets naming files under Sources/, a folder Code
            // there.
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            Group root = project.SourceDb.RootGroup;
            Group? quality = root.CreateGroup("Quality");
            Assert.NotNull(quality);
            heroId = Add(root, "Hero", new CodeAsset(), "Hero.ad");
            projectId = Add(root, "Game", new CodeAsset(), "Game/Game.adproj");

            // A file in the folder Code/ will hide.
            notesId = Add(root, "Notes", new CodeAsset(), "Code/Notes.ad");

            // Not code.
            tilesId = Add(quality, "Tiles", new RenderQualityAsset(), "Tiles.png");
            WriteText(IoPath.Join(sources, "Hero.ad"), "class Hero {}");
            WriteText(IoPath.Join(sources, "Game", "Game.adproj"), "project");
            WriteText(IoPath.Join(sources, "Code", "Notes.ad"), "older");
            WriteText(IoPath.Join(sources, "Tiles.png"), "png");
            ImportPaths.RecordImportOrigin(ledger, "Hero.ad", "/elsewhere/Hero.ad");
        }

        {
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            project.PlaceAllFiles();
            ContentDatabase db = project.SourceDb;
            Assert.Equal("Code/Hero.ad", FileNameOf(db.GetInstance(heroId)));
            Assert.True(FileSystem.FileExists(IoPath.Join(code, "Hero.ad")));
            Assert.False(FileSystem.FileExists(IoPath.Join(sources, "Hero.ad")));
            Assert.Equal("/elsewhere/Hero.ad", ImportPaths.ImportOriginOf(ledger, "Code/Hero.ad"));

            // In the root group: Code/ itself (its folder under Sources/, Game/, left empty and
            // gone).
            Assert.Equal("Code/Game.adproj", FileNameOf(db.GetInstance(projectId)));
            Assert.True(FileSystem.FileExists(IoPath.Join(code, "Game.adproj")));
            Assert.False(FileSystem.DirectoryExists(IoPath.Join(sources, "Game")));

            // Not code, in the Quality group: Sources/Quality/.
            Assert.Equal("Quality/Tiles.png", FileNameOf(db.GetInstance(tilesId)));
            Assert.True(FileSystem.FileExists(IoPath.Join(sources, "Quality", "Tiles.png")));

            // The older folder, renamed; its file followed it and then moved into Code/ as any
            // other (the renamed folder, left empty, gone).
            Assert.Equal("Code/Notes.ad", FileNameOf(db.GetInstance(notesId)));
            Assert.True(FileSystem.FileExists(IoPath.Join(code, "Notes.ad")));
            Assert.False(FileSystem.DirectoryExists(IoPath.Join(sources, "Code")));
            Assert.False(FileSystem.DirectoryExists(IoPath.Join(sources, "Code.moved")));
            // The engine's own Path.Join, which spells a path with forward slashes on every host,
            // is what SourceFile answers with.
            Assert.Equal(Core.IO.Path.Join(code, "Hero.ad"), project.SourceFile("Code/Hero.ad"));
        }

        // Again: nothing left to move.
        using EditorProject? again = EditorProject.Open(dir);
        Assert.NotNull(again);
        again.PlaceAllFiles();
        Assert.Equal("Code/Hero.ad", FileNameOf(again.SourceDb.GetInstance(heroId)));
        Assert.Equal(0, again.PlaceInGroupFolders(
            [again.SourceDb.GetInstance(heroId)!, again.SourceDb.GetInstance(tilesId)!]));
    }

    /// Placing the files reads only the assets whose header names one: a project of thousands of a
    /// model's clips, meshes and materials, which name none, read them all at each open and each
    /// group rename, for minutes.
    [Fact]
    public void PlacingFilesReadsNoAssetThatNamesNone()
    {
        Register();
        using Scratch scratch = new Scratch("scratch_editor_place_reads");
        string dir = scratch.Path;
        Assert.True(EditorProject.Create(dir, "P").IsOk);
        string sources = IoPath.Join(dir, ProjectLayout.SourcesDir);
        Guid loneId;
        {
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            Group? clips = project.SourceDb.RootGroup.CreateGroup("Clips");
            Assert.NotNull(clips);
            for (int i = 0; i < 20; i++)
            {
                Instance? clip = clips.CreateInstance(
                    string.Format(CultureInfo.InvariantCulture, "Clip {0}", i),
                    typeof(CountedAsset).FullName!);
                Assert.NotNull(clip);
                Assert.True(clip.WriteObject(new CountedAsset()).IsOk);
            }

            // One asset whose file is out of its group's folder, which the next open places.
            Group? art = project.SourceDb.RootGroup.CreateGroup("Art");
            Assert.NotNull(art);
            loneId = Add(art, "Lone", new RenderQualityAsset(), "Lone.png");
            WriteText(IoPath.Join(sources, "Lone.png"), "png");

            // A folder Code/ would hide, so the open's rename pass runs over every asset too.
            WriteText(IoPath.Join(sources, "Code", "Old.txt"), "older");
        }

        // Opened again, as a project is: each asset's header is read by the scan, and only the one
        // naming a file is read whole.
        CountedAsset.Made = 0;
        using EditorProject? reopened = EditorProject.Open(dir);
        Assert.NotNull(reopened);
        reopened.PlaceAllFiles();
        Assert.True(FileSystem.FileExists(IoPath.Join(sources, "Art", "Lone.png")),
            "the named one was placed");
        Assert.Equal("Art/Lone.png", FileNameOf(reopened.SourceDb.GetInstance(loneId)));
        Assert.Equal(0, CountedAsset.Made);

        // A rename of the clips' group reads none of them either.
        Group? clipGroup = reopened.SourceDb.RootGroup.GetGroup("Clips");
        Assert.NotNull(clipGroup);
        List<Instance> all = [.. clipGroup.Instances];
        Assert.Equal(20, all.Count);
        Assert.Equal(0, reopened.PlaceInGroupFolders(all.ToArray()));
        Assert.Equal(0, CountedAsset.Made);
    }

    /// Opening a project reads no asset and moves no file: its assets' types may not be registered
    /// yet (a plugin's, the pipeline's), and an asset of an unknown type does not read. The host
    /// places the files once they are.
    [Fact]
    public void OpeningReadsNoAssetAndTheHostPlacesTheFiles()
    {
        Register();
        using Scratch scratch = new Scratch("scratch_editor_place_on_open");
        string dir = scratch.Path;
        Assert.True(EditorProject.Create(dir, "P").IsOk);
        string sources = IoPath.Join(dir, ProjectLayout.SourcesDir);
        Guid loneId;
        {
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            Group? art = project.SourceDb.RootGroup.CreateGroup("Art");
            loneId = Add(art, "Lone", new CountedAsset(), "Lone.png");
            WriteText(IoPath.Join(sources, "Lone.png"), "png");
        }

        CountedAsset.Made = 0;
        using EditorProject? reopened = EditorProject.Open(dir);
        Assert.NotNull(reopened);
        Assert.Equal(0, CountedAsset.Made);
        Assert.True(FileSystem.FileExists(IoPath.Join(sources, "Lone.png")));

        reopened.PlaceAllFiles();
        Assert.True(CountedAsset.Made > 0);
        Assert.True(FileSystem.FileExists(IoPath.Join(sources, "Art", "Lone.png")));
        Assert.Equal("Art/Lone.png", FileNameOf(reopened.SourceDb.GetInstance(loneId)));
    }

    /// Files follow their groups: a move into another group moves the file into that group's folder
    /// (made when missing, the old one removed once empty), a file assets in two groups share stays
    /// where it is until they agree, and a name already taken in the folder takes the next free
    /// one.
    [Fact]
    public void AnAssetsFileFollowsItIntoItsGroupsFolder()
    {
        Register();
        using Scratch scratch = new Scratch("scratch_editor_group_folders");
        Assert.True(EditorProject.Create(scratch.Path, "P").IsOk);
        using EditorProject? project = EditorProject.Open(scratch.Path);
        Assert.NotNull(project);
        string sources = project.SourcesRoot();
        Group root = project.SourceDb.RootGroup;
        Group? a = root.CreateGroup("A");
        Group? b = root.CreateGroup("B");
        Assert.NotNull(a);
        Assert.NotNull(b);
        WriteText(IoPath.Join(sources, "A", "Lone.png"), "lone");
        WriteText(IoPath.Join(sources, "Shared.png"), "shared");

        // B's folder already has a Lone.png.
        WriteText(IoPath.Join(sources, "B", "Lone.png"), "B's own");
        Instance lone = project.SourceDb.GetInstance(
            Add(a, "Lone", new RenderQualityAsset(), "A/Lone.png"))!;
        Instance sharedA = project.SourceDb.GetInstance(
            Add(a, "SharedA", new RenderQualityAsset(), "Shared.png"))!;
        Instance sharedB = project.SourceDb.GetInstance(
            Add(b, "SharedB", new RenderQualityAsset(), "Shared.png"))!;

        // Moved to B: the file follows, beside B's own Lone.png under the next free name; A's
        // folder, empty now, goes.
        Assert.True(project.SourceDb.MoveInstance(lone.Id, b).IsOk);
        Assert.Equal(1, project.PlaceInGroupFolders([lone]));
        Assert.Equal("B/Lone.2.png", FileNameOf(lone));
        Assert.True(FileSystem.FileExists(IoPath.Join(sources, "B", "Lone.2.png")));
        Assert.True(FileSystem.FileExists(IoPath.Join(sources, "B", "Lone.png")));
        Assert.False(FileSystem.DirectoryExists(IoPath.Join(sources, "A")));

        // Shared by assets in A and B: stays.
        Assert.Equal(0, project.PlaceInGroupFolders([sharedA, sharedB]));
        Assert.Equal("Shared.png", FileNameOf(sharedA));
        Assert.True(FileSystem.FileExists(IoPath.Join(sources, "Shared.png")));

        // Once both are in B, it follows them there.
        Assert.True(project.SourceDb.MoveInstance(sharedA.Id, b).IsOk);
        Assert.Equal(1, project.PlaceInGroupFolders([sharedA, sharedB]));
        Assert.Equal("B/Shared.png", FileNameOf(sharedA));
        Assert.Equal("B/Shared.png", FileNameOf(sharedB));
        Assert.False(FileSystem.FileExists(IoPath.Join(sources, "Shared.png")));
    }

    /// A file's companions (a model's buffers and textures beside it) move with it, keeping their
    /// places relative to it, and an asset naming one follows; one never moves on its own, so a
    /// texture in the model's tex/ folder stays there while its model is in place; and a file whose
    /// companion another file shares stays.
    [Fact]
    public void AFilesCompanionsMoveWithItAndNeverOnTheirOwn()
    {
        Register();
        using Scratch scratch = new Scratch("scratch_editor_companions");
        Assert.True(EditorProject.Create(scratch.Path, "P").IsOk);
        using EditorProject? project = EditorProject.Open(scratch.Path);
        Assert.NotNull(project);
        string sources = project.SourcesRoot();
        Group root = project.SourceDb.RootGroup;
        Group? crate = root.CreateGroup("Crate");
        Assert.NotNull(crate);
        WriteText(IoPath.Join(sources, "Crate", "Crate.model"), "Crate.bin\ntex/wood.png\n");
        WriteText(IoPath.Join(sources, "Crate", "Crate.bin"), "bin");
        WriteText(IoPath.Join(sources, "Crate", "tex", "wood.png"), "png");
        Instance model = project.SourceDb.GetInstance(
            Add(crate, "Crate", new CompanionedAsset(), "Crate/Crate.model"))!;
        Instance wood = project.SourceDb.GetInstance(
            Add(crate, "wood", new RenderQualityAsset(), "Crate/tex/wood.png"))!;

        // In place: the texture in tex/ is the model's, and stays.
        Assert.Equal(0, project.PlaceInGroupFolders([model, wood]));
        Assert.Equal("Crate/tex/wood.png", FileNameOf(wood));

        // The model's group renamed: the model moves, its companions with it, the texture's asset
        // following.
        Assert.True(project.SourceDb.RenameGroup(crate, "Box").IsOk);
        Assert.Equal(1, project.PlaceInGroupFolders([model, wood]));
        Assert.Equal("Box/Crate.model", FileNameOf(model));
        Assert.Equal("Box/tex/wood.png", FileNameOf(wood));
        Assert.True(FileSystem.FileExists(IoPath.Join(sources, "Box", "Crate.bin")));
        Assert.True(FileSystem.FileExists(IoPath.Join(sources, "Box", "tex", "wood.png")));
        Assert.False(FileSystem.DirectoryExists(IoPath.Join(sources, "Crate")));

        // Two files sharing a companion (flat models naming one texture): neither moves, or the
        // other would lose it.
        Group? twins = root.CreateGroup("Twins");
        Assert.NotNull(twins);
        WriteText(IoPath.Join(sources, "One.model"), "shared.png\n");
        WriteText(IoPath.Join(sources, "Two.model"), "shared.png\n");
        WriteText(IoPath.Join(sources, "shared.png"), "png");
        Instance one = project.SourceDb.GetInstance(
            Add(twins, "One", new CompanionedAsset(), "One.model"))!;
        Instance two = project.SourceDb.GetInstance(
            Add(twins, "Two", new CompanionedAsset(), "Two.model"))!;
        Assert.Equal(0, project.PlaceInGroupFolders([one, two]));
        Assert.Equal("One.model", FileNameOf(one));
        Assert.True(FileSystem.FileExists(IoPath.Join(sources, "shared.png")));
    }

    /// Code made in an outside editor under Code/ becomes an asset where it lies: in the group its
    /// folder names (made), its file not copied; a second report adopts nothing more; a file no
    /// code importer takes, one outside Code/, one removed, and a tooling file written there for an
    /// outside editor are left alone.
    [Fact]
    public void NewCodeUnderCodeBecomesAnAssetWhereItLies()
    {
        Register();
        using Scratch scratch = new Scratch("scratch_editor_adopt_code");
        Assert.True(EditorProject.Create(scratch.Path, "P").IsOk);
        using EditorProject? project = EditorProject.Open(scratch.Path);
        Assert.NotNull(project);
        ImporterRegistry importers = new ImporterRegistry();
        _ = importers.Register(new AdoptedCodeImporter());

        string code = project.CodeRoot();
        Assert.True(FileSystem.CreateDirectory(code));
        WriteText(IoPath.Join(code, "Enemies", "Boss.ad"), "class Boss {}");
        WriteText(IoPath.Join(code, "Notes.txt"), "not code");
        WriteText(IoPath.Join(code, ".vscode", "settings.json"), "{ }");
        string[] changed =
        [
            "Code/Enemies/Boss.ad", "Code/Notes.txt", "Code/Gone.ad", "Models/Crate.png",
            "Code/.vscode/settings.json",
        ];
        Assert.Equal(1, project.AdoptNewCode(changed, importers));
        Assert.Null(project.SourceDb.RootGroup.GetInstance("settings"));

        Group? enemies = project.SourceDb.RootGroup.GetGroup("Enemies");
        Assert.NotNull(enemies);
        Instance? boss = enemies.GetInstance("Boss");
        Assert.NotNull(boss);
        CodeAsset? asset = boss.ReadObject() as CodeAsset;
        Assert.NotNull(asset);
        Assert.Equal("Code/Enemies/Boss.ad", asset.FileName.Value);
        Assert.False(FileSystem.FileExists(IoPath.Join(code, "Enemies", "Boss.2.ad")),
            "no copy beside it");

        // Reported again: it is an asset's now.
        Assert.Equal(0, project.AdoptNewCode(changed, importers));
    }

    private static void Register()
    {
        EditorProjectTestSerializables.RegisterAll();
        RenderPipeline.RegisterAll();
    }

    private static void WriteText(string path, string text)
    {
        string? parent = IoPath.GetDirectoryName(path);
        Assert.False(string.IsNullOrEmpty(parent));
        _ = System.IO.Directory.CreateDirectory(parent!);
        File.WriteAllText(path, text);
    }

    /// The file an instance's asset names.
    private static string FileNameOf(Instance? instance)
    {
        Assert.NotNull(instance);
        Asset? asset = instance.ReadObject() as Asset;
        Assert.NotNull(asset);
        return asset.FileName.Value;
    }

    /// A file-backed asset `asset` named `name` in `group`, naming `file`.
    private static Guid Add<T>(Group? group, string name, T asset, string file)
        where T : Asset, ISerializable
    {
        Assert.NotNull(group);
        Instance? instance = group.CreateInstance(name, typeof(T).FullName!);
        Assert.NotNull(instance);
        asset.FileName.Set(file);
        Assert.True(instance.WriteObject(asset).IsOk);
        return instance.Id;
    }

    /// A scratch folder under the working directory, gone at the end of the case.
    private sealed class Scratch : IDisposable
    {
        public Scratch(string name)
        {
            Path = IoPath.Join(FileSystem.CurrentDirectory, name);
            _ = FileSystem.RemoveDirectoryRecursive(Path);
        }

        public string Path { get; }

        public void Dispose() => FileSystem.RemoveDirectoryRecursive(Path);
    }
}
