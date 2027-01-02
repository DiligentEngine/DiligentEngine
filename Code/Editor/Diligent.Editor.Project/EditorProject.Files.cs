using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.VFS;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project;

/// One file-backed asset as PlaceInGroupFolders reads it: the file it names, the folder its group
/// asks for, and the files that move with it (a .gltf's sidecars).
public sealed class PlacedFile
{
    public Instance? Instance;

    public string File = string.Empty;

    public string Folder = string.Empty;

    public List<string> Companions { get; } = [];
}

/// A project's files follow its asset groups: each asset's file sits in its group's folder,
/// Sources/&lt;group&gt;/, or Code/&lt;group&gt;/ for code (Asset.IsCode).
///
/// THE BEEF WROTE THIS AS AN `extension EditorProject`, a retroactive addition to the type from
/// another file, which C# has no counterpart for: these are another PART of the class, which is
/// the same thing said the way C# says it, and the file keeps its name and its place.
public sealed partial class EditorProject
{
    /// Puts the files of `assets` in their groups' folders (Sources/&lt;group&gt;/, Code/&lt;group&gt;/ for
    /// code): each file not there moves, with its companions (a .gltf's sidecars), and every asset
    /// naming it or a companion follows (ids kept, the import ledger's origins carried). A file
    /// assets in different groups share stays where it is, and so does another asset's companion,
    /// which moves only with that asset's file; a name taken in the folder takes the next free one
    /// ("a.2.png"). Folders a move leaves empty go. Run for the assets a move or a group rename
    /// touched, and for all of an older project's at open. Answers how many files moved.
    public int PlaceInGroupFolders(ReadOnlySpan<Instance> assets)
    {
        string ledger = ImportPaths.ImportLedgerPath(CacheRoot());

        // Every asset's file and the folder its group asks for, across the whole project: a file
        // moves only when every asset naming it asks for the same folder. Only an asset whose
        // header names a file is read: most (a model's clips, meshes and materials) name none, and
        // reading them all held each open and each group rename for minutes in a large project.
        List<PlacedFile> placed = [];
        List<Instance> all = [];
        ExportStaging.CollectAllInstances(SourceDb.RootGroup, all);
        foreach (Instance instance in all)
        {
            // Names no file: nothing to place, and no read.
            if (instance.SourceName.Length == 0)
            {
                continue;
            }

            if (instance.ReadObject() is not Asset asset)
            {
                continue;
            }

            if (asset.FileName.Value.Length == 0)
            {
                continue;
            }

            PlacedFile entry = new PlacedFile
            {
                Instance = instance,
                File = asset.FileName.Value,
                Folder = ImportPaths.GroupFolder(instance.OwningGroup,
                    asset.IsCode ? SourceGroups.Code : string.Empty),
            };
            asset.CompanionFiles(SourceFile(entry.File), entry.Companions);
            placed.Add(entry);
        }

        // Another file's companions, beside it: they keep their places relative to it, so they move
        // with it and never on their own (a model's texture in its tex/ folder). Each companion
        // once per file it belongs to, however many assets name that file.
        List<string> pinned = [];

        // The file each pinned companion belongs to.
        List<string> pinnedBy = [];
        foreach (PlacedFile entry in placed)
        {
            string folder = ParentOf(entry.File);
            foreach (string companion in entry.Companions)
            {
                string path = InFolder(folder, companion);
                bool known = false;
                for (int i = 0; i < pinned.Count; i++)
                {
                    if ((pinned[i] == path) && (pinnedBy[i] == entry.File))
                    {
                        known = true;
                    }
                }

                if (known)
                {
                    continue;
                }

                pinned.Add(path);
                pinnedBy.Add(entry.File);
            }
        }

        // Files already placed (or left) by this call.
        List<string> moved = [];
        int count = 0;
        foreach (Instance instance in assets)
        {
            PlacedFile? entry = null;
            foreach (PlacedFile candidate in placed)
            {
                if (ReferenceEquals(candidate.Instance, instance))
                {
                    entry = candidate;
                    break;
                }
            }

            if (entry == null)
            {
                continue;
            }

            string file = entry.File;
            if (moved.Contains(file))
            {
                continue;
            }

            moved.Add(file);
            if (pinned.Contains(file))
            {
                continue;
            }

            string folder = entry.Folder;
            bool agreed = true;
            foreach (PlacedFile other in placed)
            {
                if ((other.File == file) && (other.Folder != folder))
                {
                    agreed = false;
                }
            }

            string oldFolder = ParentOf(file);

            // Shared across groups, or in its folder already.
            if (!agreed || (oldFolder == folder))
            {
                continue;
            }

            string fromDisk = SourceFile(file);

            // A missing file: its asset says so, nothing to move.
            if (!FileSystem.FileExists(fromDisk))
            {
                continue;
            }

            // Its name in the folder, the next free one when another file has it.
            string name = ImportPaths.FileNameOf(file).ToString();
            string stem = ImportPaths.StemOf(name).ToString();

            // With its dot.
            string extension = name[stem.Length..];
            string target = InFolder(folder, name);
            for (int n = 2; FileSystem.FileExists(SourceFile(target)); n++)
            {
                target = InFolder(folder, $"{stem}.{n}{extension}");
            }

            // Its companions, which keep their places relative to it; none may land on a file, and
            // none may be another file's too (two models sharing a texture), which would leave that
            // file without it.
            bool clear = true;
            bool sharedCompanion = false;
            foreach (string companion in entry.Companions)
            {
                if (FileSystem.FileExists(SourceFile(InFolder(folder, companion))))
                {
                    clear = false;
                }

                if (Count(pinned, InFolder(oldFolder, companion)) > 1)
                {
                    sharedCompanion = true;
                }
            }

            if (!clear)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Project: {file} stays: a file beside it would land on another in {folder}");
                continue;
            }

            if (sharedCompanion)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Project: {file} stays: a file beside it belongs to another file too");
                continue;
            }

            string toDisk = SourceFile(target);
            CreateParent(toDisk);
            if (!FileSystem.MoveFile(fromDisk, toDisk))
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"Project: {file} could not be moved to {target}");
                continue;
            }

            Repoint(placed, ledger, file, target);
            moved.Add(target);
            foreach (string companion in entry.Companions)
            {
                string from = InFolder(oldFolder, companion);
                string to = InFolder(folder, companion);
                string companionDisk = SourceFile(from);
                if (!FileSystem.FileExists(companionDisk))
                {
                    continue;
                }

                string companionTo = SourceFile(to);
                CreateParent(companionTo);
                if (FileSystem.MoveFile(companionDisk, companionTo))
                {
                    Repoint(placed, ledger, from, to);
                    moved.Add(from);
                    moved.Add(to);
                    RemoveEmptyFolders(ParentOf(from));
                }
            }

            RemoveEmptyFolders(oldFolder);
            count++;
        }

        return count;
    }

    /// Imports where it lies each file among `changed` (source paths a watch reported) that is new
    /// code under Code/: one no asset names yet, whose importer imports code (ImportsCode). It
    /// joins the group its folder names, made if missing (Code/Enemies/Boss.cs: Enemies), so a file
    /// made in an outside editor becomes an asset by itself. A name its group already holds is left
    /// for the user, and reported. Returns how many it imported.
    public int AdoptNewCode(ReadOnlySpan<string> changed, ImporterRegistry importers)
    {
        ArgumentNullException.ThrowIfNull(importers);
        int adopted = 0;

        // Every asset's file, read once when a candidate needs it.
        HashSet<string>? named = null;
        foreach (string path in changed)
        {
            if (!SourcePath.AfterFolder(path, SourceGroups.Code, out ReadOnlySpan<char> rest)
                || rest.IsEmpty)
            {
                continue;
            }

            string restPath = rest.ToString();

            // Written here for an outside editor (a language's declarations, whose extension a code
            // importer may take): not the project's code.
            if (CodeTooling.IsToolingFile(restPath))
            {
                continue;
            }

            string onDisk = SourceFile(path);

            // Removed: its asset, if any, finds its file missing.
            if (!FileSystem.FileExists(onDisk))
            {
                continue;
            }

            IFileImporter? importer = importers.FindFor(ImportPaths.ExtensionLower(path));
            if ((importer == null) || !importer.ImportsCode)
            {
                continue;
            }

            // One an asset names already is not new (its edit is a cook's business).
            if (named == null)
            {
                named = [];
                Stack<Group> pending = new Stack<Group>();
                pending.Push(SourceDb.RootGroup);
                while (pending.Count > 0)
                {
                    Group group = pending.Pop();
                    foreach (Instance instance in group.Instances)
                    {
                        if (instance.SourceName.Length > 0)
                        {
                            _ = named.Add(instance.SourceName);
                        }
                    }

                    foreach (Group child in group.Groups)
                    {
                        pending.Push(child);
                    }
                }
            }

            if (named.Contains(path))
            {
                continue;
            }

            // Its group: the folders between Code/ and the file, made where missing.
            Group target = SourceDb.RootGroup;
            foreach (string part in ParentOf(restPath).Split('/'))
            {
                if (part.Length > 0)
                {
                    target = target.CreateGroup(part);
                }
            }

            ImportContext context = new ImportContext(SourcesMount)
            {
                LedgerPath = ImportPaths.ImportLedgerPath(CacheRoot()),
            };

            // Its copy is itself (the import's target in its group's folder is where it lies), so
            // nothing is written but its asset.
            if (importer.Import(onDisk, context, target, null, null, null).IsError)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Project: {path} is not imported: '{target.GetPath()}' has an asset of its name already");
                continue;
            }

            GlobalLogger.Log(LogLevel.Information,
                $"Project: imported new code {path} into '{target.GetPath()}'");
            _ = named.Add(path);
            adopted++;
        }

        return adopted;
    }

    /// A project made before its files followed their groups kept them flat in Sources/, its code
    /// among them. Puts every asset's file in its group's folder (PlaceInGroupFolders: code under
    /// Code/); a folder already at Sources/Code, which Code/ would hide, is renamed first and the
    /// assets naming files in it follow. Nothing to do once every file is in place.
    ///
    /// A host runs it once after opening, when the types the project's assets are read as are
    /// registered (the pipeline's and the enabled plugins'): an asset of a type not registered
    /// does not read, and its file would stay where it is.
    public void PlaceAllFiles()
    {
        EditorProject project = this;
        const string Code = SourceGroups.Code;
        string sourcesRoot = project.SourcesRoot();
        List<Instance> instances = [];
        ExportStaging.CollectAllInstances(project.SourceDb.RootGroup, instances);

        // A folder Sources/Code from before would be hidden by Code/: renamed first, and the assets
        // naming files in it follow it.
        string hidden = IoPath.Join(sourcesRoot, Code);
        if (FileSystem.DirectoryExists(hidden))
        {
            string renamed = $"{Code}.moved";
            for (int n = 2; FileSystem.DirectoryExists(IoPath.Join(sourcesRoot, renamed)); n++)
            {
                renamed = $"{Code}.moved{n}";
            }

            try
            {
                System.IO.Directory.Move(hidden, IoPath.Join(sourcesRoot, renamed));
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"Project: Sources/{Code} could not be renamed, so the project's files stay where they are for now");
                return;
            }

            GlobalLogger.Log(LogLevel.Warning,
                $"Project: Sources/{Code} is now Sources/{renamed}: Code/ is the project's code folder");
            foreach (Instance instance in instances)
            {
                // Only an asset whose header names a file in the folder is read: most name none.
                if (!SourcePath.AfterFolder(instance.SourceName, Code, out _))
                {
                    continue;
                }

                ISerializable? stored = instance.ReadObject();
                if (stored is not Asset asset)
                {
                    continue;
                }

                if (!SourcePath.AfterFolder(asset.FileName.Value, Code,
                    out ReadOnlySpan<char> rest))
                {
                    continue;
                }

                asset.FileName.Set(IoPath.Join(renamed, rest.ToString()));
                _ = instance.WriteObject(stored);
            }
        }

        int moved = project.PlaceInGroupFolders(instances.ToArray());
        if (moved > 0)
        {
            GlobalLogger.Log(LogLevel.Information,
                $"Project: moved {moved} file(s) into their groups' folders");
        }
    }

    /// Brings assets saved under an older rule up to date (IUpgradableAsset), for a host that writes
    /// sources (the editor, the MCP hosts): never a cook or an export, which read such data in
    /// memory. Run once after opening, when the types the project's assets read as are registered.
    ///
    /// Only assets of a type with an upgrade the manifest does not list are read. Each is written
    /// whole, so stopping half way is safe: the next open carries on. An upgrade every asset has had
    /// joins the manifest (AssetUpgrades), so a later open reads nothing for it. A plugin's content
    /// is its plugin's to upgrade and is left alone. Answers how many assets it wrote.
    public int UpgradeAssets()
    {
        List<Instance> instances = [];
        ExportStaging.CollectAllInstances(SourceDb.RootGroup, instances);
        List<string> done = m_settings.AssetUpgrades;
        Dictionary<string, string?> upgradeOfType = new Dictionary<string, string?>(StringComparer.Ordinal);
        Dictionary<string, int> failedOf = new Dictionary<string, int>(StringComparer.Ordinal);
        int wrote = 0;
        foreach (Instance instance in instances)
        {
            // One fresh object per type asks the type: no asset is read to learn it has nothing to do.
            if (!upgradeOfType.TryGetValue(instance.TypeName, out string? upgrade))
            {
                upgrade = (SourceDb.Serializables.Create(TypeId.Of(instance.TypeName))
                    as IUpgradableAsset)?.UpgradeName;
                if ((upgrade != null) && done.Contains(upgrade))
                {
                    upgrade = null;
                }

                upgradeOfType[instance.TypeName] = upgrade;
            }

            if ((upgrade == null) || PluginOfContent(instance.GetPath(), out _))
            {
                continue;
            }

            _ = failedOf.TryAdd(upgrade, 0);
            ISerializable? stored = instance.ReadObject();
            if ((stored is not IUpgradableAsset asset) || !asset.NeedsUpgrade)
            {
                continue;
            }

            Result result = asset.Upgrade(SourcesMount);
            if (result.IsOk)
            {
                result = instance.WriteObject(stored);
            }

            if (result.IsOk)
            {
                wrote++;
                continue;
            }

            failedOf[upgrade]++;
            GlobalLogger.Log(LogLevel.Warning,
                $"Project: {instance.GetPath()} could not be brought up to date ({upgrade}: {result.Error}); it is read as it was");
        }

        bool listed = false;
        foreach (KeyValuePair<string, int> entry in failedOf)
        {
            if (entry.Value == 0)
            {
                done.Add(entry.Key);
                listed = true;
            }
        }

        if (wrote > 0)
        {
            GlobalLogger.Log(LogLevel.Information,
                $"Project: brought {wrote} asset(s) up to date");
        }

        if (listed && SaveSettings().IsError)
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Project: the manifest could not be saved; the next open checks the upgraded assets again");
        }

        return wrote;
    }

    /// Points every asset naming `from` at `to` (its record and the placement's view of it), and
    /// carries the ledger's origin.
    private static void Repoint(List<PlacedFile> placed, string ledger, string from, string to)
    {
        foreach (PlacedFile entry in placed)
        {
            if (entry.File != from)
            {
                continue;
            }

            ISerializable? stored = entry.Instance?.ReadObject();
            if (stored == null)
            {
                continue;
            }

            if (stored is Asset asset)
            {
                asset.FileName.Set(to);
                if ((entry.Instance != null) && entry.Instance.WriteObject(stored).IsError)
                {
                    GlobalLogger.Log(LogLevel.Error,
                        $"Project: {entry.Instance.Name} could not be pointed at {to}");
                }
            }

            entry.File = to;
        }

        string origin = ImportPaths.ImportOriginOf(ledger, from);
        if (origin.Length > 0)
        {
            ImportPaths.RecordImportOrigin(ledger, to, origin);
        }
    }

    /// `file` in `folder` ("" is the root).
    private static string InFolder(string folder, string file) =>
        (folder.Length == 0) ? file : $"{folder}/{file}";

    /// A source path's parent, as the Beef's PathParent answered it for one: slash separated, empty
    /// at the root.
    private static string ParentOf(string path)
    {
        int slash = path.LastIndexOf('/');
        return (slash <= 0) ? string.Empty : path[..slash];
    }

    private static int Count(List<string> list, string path)
    {
        int count = 0;
        foreach (string item in list)
        {
            if (item == path)
            {
                count++;
            }
        }

        return count;
    }

    private static void CreateParent(string fileOnDisk)
    {
        string? parent = IoPath.GetDirectoryName(fileOnDisk);
        if (!string.IsNullOrEmpty(parent))
        {
            _ = FileSystem.CreateDirectory(parent);
        }
    }

    /// Removes `folder` (a file's old folder, as a source path) and its parents while they are
    /// empty, never the sources' root or Code/ itself.
    private void RemoveEmptyFolders(string folder)
    {
        string at = folder;
        while ((at.Length > 0) && (at != SourceGroups.Code))
        {
            string full = SourceFile(at);
            if (!FileSystem.DirectoryExists(full))
            {
                return;
            }

            bool empty = true;
            _ = FileSystem.ListDirectory(full, (name, isDirectory) => empty = false);
            if (!empty || !FileSystem.RemoveDirectory(full))
            {
                return;
            }

            at = ParentOf(at);
        }
    }
}
