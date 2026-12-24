using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Pipeline.Core;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Pipeline.Importer;

/// The path and plan work every importer repeats.
///
/// Hand written rather than reached for from the core path helpers: the lowercase rule for
/// extensions is the routing key rather than a formatting choice. The Beef took and gave STRING
/// VIEWS into the caller's own path so the common cases cost no allocation; here they are spans
/// where a span will do and strings where the caller keeps the answer.
public static class ImportPaths
{
    /// The data stream an import's primary asset keeps its settings in
    /// (ImportOptions.SettingsText).
    public const string ImportSettingsStream = "importSettings";

    /// The lowercased extension of a path, without the dot.
    public static string ExtensionLower(ReadOnlySpan<char> path)
    {
        int dot = path.Length;
        for (int i = path.Length; i > 0; i--)
        {
            char c = path[i - 1];
            if (c == '.')
            {
                dot = i;
                break;
            }

            if ((c == '/') || (c == '\\'))
            {
                break;
            }
        }

        return path[dot..].ToString().ToLowerInvariant();
    }

    /// The final path component: "/a/b/foo.png" gives "foo.png".
    public static ReadOnlySpan<char> FileNameOf(ReadOnlySpan<char> path)
    {
        for (int i = path.Length; i > 0; i--)
        {
            char c = path[i - 1];
            if ((c == '/') || (c == '\\'))
            {
                return path[i..];
            }
        }

        return path;
    }

    /// The stem, which is what an instance gets named: "foo.png" gives "foo".
    public static ReadOnlySpan<char> StemOf(ReadOnlySpan<char> fileName)
    {
        for (int i = fileName.Length; i > 0; i--)
        {
            if (fileName[i - 1] == '.')
            {
                return fileName[..(i - 1)];
            }
        }

        return fileName;
    }

    /// The plan of a SINGLE asset importer: one entry named after the file's stem. The shared
    /// DescribeImport for a texture, an image, audio, a font, a heightfield or a splat map.
    public static void SingleAssetPlan(string sourcePath, ImportPlan outPlan)
    {
        ArgumentNullException.ThrowIfNull(outPlan);

        string stem = StemOf(FileNameOf(sourcePath)).ToString();
        outPlan.Add(new ImportPlanEntry(ImportResourceKind.Asset, stem, stem));
    }

    /// The instance name a single asset importer should CLAIM: the user's rename when the
    /// selection carries one, and the stem otherwise.
    public static string SingleAssetName(ImportOptions? options, string stem) =>
        (options != null) ? options.SelectionName(ImportResourceKind.Asset, stem) : stem;

    /// Re-import memory for a single asset importer: the asset a PREVIOUS import of this source
    /// created in the group, with its CURRENT name as the stored rename.
    ///
    /// Matched by the typed file name back reference rather than by name, so an asset the user
    /// renamed is still found. The type name filters candidates before the envelope read, which is
    /// the expensive part.
    public static void SingleAssetStoredSelection(Group? group, string sourcePath, string typeName,
        ImportPlan outPlan)
    {
        ArgumentNullException.ThrowIfNull(outPlan);

        ReadOnlySpan<char> fileName = FileNameOf(sourcePath);
        if (fileName.IsEmpty || (group == null))
        {
            return;
        }

        foreach (Instance instance in group.Instances)
        {
            if (instance.TypeName != typeName)
            {
                continue;
            }

            if (instance.ReadObject() is not Asset asset)
            {
                continue;
            }

            // Its copy's file name, in whichever folder it went (its group's).
            if (!FileNameOf(asset.FileName.Value).SequenceEqual(fileName))
            {
                continue;
            }

            outPlan.Add(new ImportPlanEntry(ImportResourceKind.Asset,
                StemOf(fileName).ToString(), instance.Name));
            return;
        }
    }

    /// The folder under the sources a file of `group` belongs in: the group's path
    /// ("Models/Crate"), under `under` when given ("Code/Weapons" for code); empty for the root
    /// group with nothing under.
    public static string GroupFolder(Group? group, string under)
    {
        string groupPath = (group != null) ? group.GetPath() : string.Empty;
        if (string.IsNullOrEmpty(under))
        {
            return groupPath;
        }

        return (groupPath.Length == 0) ? under : Path.Join(under, groupPath);
    }

    // === the import ledger ===

    /// Where a project keeps its import ledger: `&lt;cacheRoot&gt;/imports.txt`, the project's
    /// cache, ignored by version control (an OS path is the importing machine's, never the
    /// project's).
    public static string ImportLedgerPath(string cacheRoot) => Path.Join(cacheRoot, "imports.txt");

    /// The OS file `sourcesName` (a file under the sources tree) was last imported from; empty
    /// when the ledger does not say (no ledger, a file from before it, or one copied in by hand).
    public static string ImportOriginOf(string ledgerPath, string sourcesName)
    {
        if (string.IsNullOrEmpty(ledgerPath))
        {
            return string.Empty;
        }

        List<byte> bytes = [];
        if (!ReadFile(ledgerPath, bytes).IsOk)
        {
            return string.Empty;
        }

        string found = string.Empty;
        foreach (string line in Text(bytes).Split('\n'))
        {
            int tab = line.IndexOf('\t', StringComparison.Ordinal);
            if ((tab >= 0) && (line[..tab] == sourcesName))
            {
                // The last line for it wins.
                found = line[(tab + 1)..];
            }
        }

        return found;
    }

    /// Records `options`' settings with `primary` (the asset an import made first), so a reimport
    /// starts from them; nothing when the importer has no settings.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ImportOptions.HasSettings and ImportOptions.SettingsText, which reflect; see open question 6.")]
    public static void RecordImportSettings(Instance? primary, ImportOptions? options)
    {
        if ((primary == null) || (options == null) || !options.HasSettings())
        {
            return;
        }

        _ = primary.WriteData(ImportSettingsStream,
            Encoding.UTF8.GetBytes(options.SettingsText()), StreamEncoding.Text);
    }

    /// The settings `instance` recorded (RecordImportSettings); empty when it has none.
    public static string RecordedImportSettings(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        IStream? stream = instance.ReadData(ImportSettingsStream);
        if (stream == null)
        {
            return string.Empty;
        }

        try
        {
            int size = (int)stream.Size();
            if (size <= 0)
            {
                return string.Empty;
            }

            byte[] bytes = new byte[size];
            if (stream.Read(bytes) != size)
            {
                return string.Empty;
            }

            return Encoding.UTF8.GetString(bytes);
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }

    /// Notes that `sourcesName` came from `origin`, its line replaced.
    public static void RecordImportOrigin(string ledgerPath, string sourcesName, string origin)
    {
        if (string.IsNullOrEmpty(ledgerPath))
        {
            return;
        }

        StringBuilder text = new StringBuilder();
        List<byte> bytes = [];
        if (ReadFile(ledgerPath, bytes).IsOk)
        {
            foreach (string line in Text(bytes).Split('\n'))
            {
                int tab = line.IndexOf('\t', StringComparison.Ordinal);
                if ((line.Length == 0) || ((tab >= 0) && (line[..tab] == sourcesName)))
                {
                    continue;
                }

                _ = text.Append(line).Append('\n');
            }
        }

        _ = text.Append(sourcesName).Append('\t').Append(origin).Append('\n');
        string folder = Path.Parent(ledgerPath).ToString();
        if ((folder.Length != 0) && !DirectoryExists(folder))
        {
            _ = CreateDirectory(folder);
        }

        _ = WriteFile(ledgerPath, Encoding.UTF8.GetBytes(text.ToString()));
    }

    /// The name under the sources tree a copy of `sourcePath` takes, from what is there and the
    /// ledger alone: its own file name when that is free or this file's own copy (`mayOverwrite`,
    /// or the ledger saying it came from `sourcePath`); else, when that name is ANOTHER file's (the
    /// ledger names another origin, or the caller says it may not overwrite), the next free one
    /// ("a.2.png"), unless the bytes there are `bytes` (shared, nothing lost). Noted in the ledger
    /// as `sourcePath`'s. For a copy made later (a deferred write); CopyIntoSources copies at once.
    /// The copy goes in the context's folder (its group's: Models/Crate/Crate.gltf,
    /// Code/Weapons/Weapon.cs).
    public static string SourcesNameFor(ImportContext context, string sourcePath,
        bool mayOverwrite = true, List<byte>? bytes = null)
    {
        ArgumentNullException.ThrowIfNull(context);

        ReadOnlySpan<char> fileName = FileNameOf(sourcePath);
        ReadOnlySpan<char> stem = StemOf(fileName);

        // With its dot.
        string extension = fileName[stem.Length..].ToString();
        string name = context.InFolder(fileName.ToString());
        for (int n = 2; ; n++)
        {
            string target = context.FileOf(name);
            if (!FileExists(target))
            {
                break;
            }

            string origin = ImportOriginOf(context.LedgerPath, name);
            if ((origin.Length == 0) ? mayOverwrite : (origin == sourcePath))
            {
                // This file's own copy.
                break;
            }

            if (bytes != null)
            {
                List<byte> existing = [];
                if (ReadFile(target, existing).IsOk && SameBytes(existing, bytes))
                {
                    // The very same bytes: shared, nothing lost.
                    break;
                }
            }

            // Another file's: the next name.
            name = context.InFolder($"{stem}.{n}{extension}");
        }

        RecordImportOrigin(context.LedgerPath, name, sourcePath);
        return name;
    }

    /// Copies an OS file into the project's sources tree under SourcesNameFor's name, answering the
    /// sources relative name the asset should reference.
    ///
    /// An existing file with the SAME bytes is left untouched, so nothing downstream re-cooks.
    /// CHANGED bytes overwrite this file's own copy (a re-import has to see the edited file; the
    /// older skip if present behaviour silently kept a stale source forever), and never another
    /// file's.
    public static Result<string> CopyIntoSources(ImportContext context, string sourcePath,
        bool mayOverwrite = true)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (FileNameOf(sourcePath).IsEmpty)
        {
            return Result<string>.Fail(ErrorCode.InvalidArgument);
        }

        List<byte> bytes = [];
        Result read = ReadFile(sourcePath, bytes);
        if (!read.IsOk)
        {
            return Result<string>.Fail(read.Error);
        }

        string name = SourcesNameFor(context, sourcePath, mayOverwrite, bytes);
        Result written = WriteSourcesCopy(context, name, bytes);
        return written.IsOk ? Result<string>.Ok(name) : Result<string>.Fail(written.Error);
    }

    /// Copies an OS file over `sourcesName` under the sources tree, a copy the caller owns (the
    /// asset a re-import or a Replace lands on), and notes it in the ledger as `sourcePath`'s. The
    /// same bytes already there are left untouched.
    public static Result CopyIntoSourcesAs(ImportContext context, string sourcePath,
        string sourcesName)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (FileNameOf(sourcePath).IsEmpty || (sourcesName.Length == 0))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        List<byte> bytes = [];
        Result read = ReadFile(sourcePath, bytes);
        if (!read.IsOk)
        {
            return read;
        }

        Result written = WriteSourcesCopy(context, sourcesName, bytes);
        if (!written.IsOk)
        {
            return written;
        }

        RecordImportOrigin(context.LedgerPath, sourcesName, sourcePath);
        return Result.Ok;
    }

    /// Whether an asset other than `except`, anywhere in the database `group` belongs to, names
    /// `sourcesName` as its file: a copy two assets share (the same bytes imported from two
    /// folders) is overwritten for neither.
    public static bool SourcesCopyUsedByOther(Group group, string sourcesName, Instance? except)
    {
        ArgumentNullException.ThrowIfNull(group);

        Group root = group;
        while (root.Parent != null)
        {
            root = root.Parent;
        }

        List<Group> pending = [root];
        while (pending.Count != 0)
        {
            Group at = pending[^1];
            pending.RemoveAt(pending.Count - 1);
            foreach (Instance instance in at.Instances)
            {
                if (ReferenceEquals(instance, except))
                {
                    continue;
                }

                // The record's source name (Asset.FileName), kept by the database: no envelope
                // read.
                if (instance.SourceName == sourcesName)
                {
                    return true;
                }
            }

            foreach (Group child in at.Groups)
            {
                pending.Add(child);
            }
        }

        return false;
    }

    // === name clashes ===

    /// What taking `name` in `group` for a `typeName` asset made from `sourcePath` meets. A
    /// same-type asset whose source is this file's copy under the sources tree (the ledger saying
    /// it came from this path, or, saying nothing, the same file name) is this file's earlier
    /// import.
    public static void FindImportClash(Group? group, string name, string typeName,
        string sourcePath, string ledgerPath, ImportClash outClash)
    {
        ArgumentNullException.ThrowIfNull(outClash);

        outClash.Clear();
        outClash.Name = name;
        Instance? existing = group?.GetInstance(name);
        if (existing == null)
        {
            return;
        }

        outClash.Existing = existing;
        outClash.ExistingType = existing.TypeName;
        if (existing.TypeName != typeName)
        {
            outClash.Kind = ImportClashKind.OtherType;
            return;
        }

        outClash.Kind = ImportClashKind.SameType;

        // Its file under the sources tree: this file's name, or a name the copy took beside
        // another's ("a.2.png").
        string held = AssetFileOf(existing);
        if (held.Length == 0)
        {
            return;
        }

        string origin = ImportOriginOf(ledgerPath, held);
        if (origin.Length != 0)
        {
            if (origin == sourcePath)
            {
                outClash.Kind = ImportClashKind.Reimport;
            }

            return;
        }

        if (FileNameOf(held).SequenceEqual(FileNameOf(sourcePath)))
        {
            // Before the ledger: the file name decides, in its group's folder.
            outClash.Kind = ImportClashKind.Reimport;
        }
    }

    /// The clash said for a person: what holds the name and what to do.
    public static string DescribeImportClash(ImportClash clash)
    {
        ArgumentNullException.ThrowIfNull(clash);

        return clash.Kind switch
        {
            ImportClashKind.OtherType =>
                $"'{clash.Name}' is already a {clash.ExistingType} here: import it under another "
                + "name.",
            ImportClashKind.SameType =>
                $"'{clash.Name}' is already here, made from another file: replace it, or keep "
                + "both.",
            _ => string.Empty,
        };
    }

    /// Whether the import may go on over `clash` with `choice`.
    public static bool ImportClashAllows(ImportClash clash, ImportConflictChoice choice)
    {
        ArgumentNullException.ThrowIfNull(clash);

        return (clash.Kind == ImportClashKind.None) || (clash.Kind == ImportClashKind.Reimport)
            || ((clash.Kind == ImportClashKind.SameType)
                && (choice != ImportConflictChoice.Refuse));
    }

    /// The clash a SINGLE-ASSET importer's file meets: its Asset entry's target in `plan` (the
    /// user's rename), else the file's stem, for `typeName`. IFileImporter.FindClash's default.
    public static void SingleAssetClash(Group? group, string sourcePath, string typeName,
        ImportPlan? plan, string ledgerPath, ImportClash outClash)
    {
        string stem = StemOf(FileNameOf(sourcePath)).ToString();
        ImportPlanEntry? entry = plan?.Find(ImportResourceKind.Asset, stem);
        string name = ((entry != null) && (entry.TargetName.Length != 0))
            ? entry.TargetName
            : stem;
        FindImportClash(group, name, typeName, sourcePath, ledgerPath, outClash);
    }

    /// The asset a SINGLE-ASSET importer writes: its name (the user's, else the stem) claimed in
    /// `group` by the clash rule and the context's choice, and the file copied into the sources
    /// tree, never over another file's copy. The answer carries the instance and, in
    /// `outFileName`, the copy's name for the asset's file name. An asset the import lands on (a
    /// re-import, or Replace) keeps its own copy, which takes the new bytes, when that copy has the
    /// file's extension and no other asset uses it; else the file is copied in beside, as a new
    /// asset's is. Refused (AlreadyExists) for an asset of another type, or of its type from
    /// another file when the choice is Refuse; nothing is copied or made then. `outClash`, when
    /// given, gets what the name met (Reimport: this file's own earlier import), for an importer
    /// that keeps something across a re-import. A new copy goes in the group's folder, under
    /// `under` when given (Code for a script: Code/&lt;group&gt;/).
    public static Result<Instance> ClaimSingleAsset(ImportContext context, Group group,
        ImportOptions? options, string sourcePath, string typeName, out string outFileName,
        ImportClash? outClash = null, string under = "")
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(group);

        outFileName = string.Empty;
        ImportContext inGroup = new ImportContext(context.Sources);
        inGroup.CopyFrom(context);
        inGroup.Folder = GroupFolder(group, under);
        string stem = StemOf(FileNameOf(sourcePath)).ToString();
        string name = SingleAssetName(options, stem);
        ImportClash clash = outClash ?? new ImportClash();
        FindImportClash(group, name, typeName, sourcePath, context.LedgerPath, clash);
        if (!ImportClashAllows(clash, context.OnConflict))
        {
            return Result<Instance>.Fail(ErrorCode.AlreadyExists);
        }

        Instance? reuse = null;

        // The file's own name under the sources tree is the asset's, to be overwritten.
        bool overwriteOwn = false;

        // The reused asset's copy, when it may take the new bytes.
        string own = string.Empty;
        if ((clash.Kind == ImportClashKind.Reimport)
            || ((clash.Kind == ImportClashKind.SameType)
                && (context.OnConflict == ImportConflictChoice.Replace)))
        {
            reuse = clash.Existing;
            string held = (reuse != null) ? AssetFileOf(reuse) : string.Empty;
            overwriteOwn = held == inGroup.InFolder(FileNameOf(sourcePath).ToString());
            if ((held.Length != 0)
                && (ExtensionLower(held) == ExtensionLower(sourcePath))
                && !SourcesCopyUsedByOther(group, held, reuse))
            {
                own = held;
            }
        }
        else if (clash.Kind == ImportClashKind.SameType)
        {
            // KeepBoth.
            name = group.UniqueInstanceName(name);
        }

        if (own.Length != 0)
        {
            // Its own copy takes the new bytes in place: no copy beside it, none left behind.
            Result ownWrite = CopyIntoSourcesAs(context, sourcePath, own);
            if (!ownWrite.IsOk)
            {
                return Result<Instance>.Fail(ownWrite.Error);
            }

            outFileName = own;
            return Result<Instance>.Ok(reuse!);
        }

        Result<string> copied = CopyIntoSources(inGroup, sourcePath, overwriteOwn);
        if (!copied.IsOk)
        {
            return Result<Instance>.Fail(copied.Error);
        }

        Instance? instance = reuse ?? group.CreateInstance(name, typeName);
        if (instance == null)
        {
            return Result<Instance>.Fail(ErrorCode.Unknown);
        }

        outFileName = copied.Value;
        return Result<Instance>.Ok(instance);
    }

    /// The ledger's bytes as text, which is what its lines are read out of.
    private static string Text(List<byte> bytes) =>
        Encoding.UTF8.GetString(
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(bytes));

    private static bool SameBytes(List<byte> a, List<byte> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i])
            {
                return false;
            }
        }

        return true;
    }

    /// The sources file an asset instance names (empty when it is not an Asset).
    private static string AssetFileOf(Instance instance) =>
        (instance.ReadObject() is Asset asset) ? asset.FileName.Value : string.Empty;

    /// Writes `bytes` to `sourcesName` under the sources tree, leaving the same bytes already there
    /// untouched (no re-cook churn).
    private static Result WriteSourcesCopy(ImportContext context, string sourcesName,
        List<byte> bytes)
    {
        string target = context.FileOf(sourcesName);
        if (FileExists(target))
        {
            List<byte> existing = [];
            if (ReadFile(target, existing).IsOk && SameBytes(existing, bytes))
            {
                return Result.Ok;
            }
        }

        // A folder under the sources (a group's, Code/).
        _ = CreateDirectory(Path.Parent(target).ToString());
        return WriteFile(target,
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(bytes));
    }
}
