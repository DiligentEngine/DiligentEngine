using System;
using Diligent.Core.IO;
using Diligent.VFS;

namespace Diligent.Pipeline.Importer;

/// Everything an import needs to know about WHERE it lands.
///
/// Deliberately not the editor's project object: the pipeline is drivable headless, from a command
/// line, from the tool protocol and from a test, so the caller supplies the facts imports consume
/// and keeps its project model to itself.
public sealed class ImportContext
{
    public ImportContext(string sourcesRoot) => SourcesRoot = sourcesRoot;

    /// The absolute path of the project's sources tree.
    public string SourcesRoot { get; set; }

    /// The absolute path of the project's Code/ folder, which a source name starting Code/ names
    /// (SourcePath.CodeFolder). Empty: such a name is a folder under the sources tree.
    public string CodeRoot { get; set; } = string.Empty;

    /// The folder under the sources this import's copies go in: its asset group's folder (a model's
    /// own group, Models/Crate), under Code/ for code. Empty: the sources' root.
    public string Folder { get; set; } = string.Empty;

    /// What the import does when the name it would take is held by an asset of its own type that
    /// ANOTHER file made. Refused unless the caller says: the editor asks the user and passes the
    /// answer.
    public ImportConflictChoice OnConflict { get; set; } = ImportConflictChoice.Refuse;

    /// The import ledger (ImportPaths.ImportLedgerPath, under the project's ignored cache): which
    /// OS file each file under the sources tree came from, so a re-import of the same file is told
    /// from another file of the same name. Empty: none is kept, and a file name alone decides.
    public string LedgerPath { get; set; } = string.Empty;

    /// Takes every setting of `other`: a copy an import narrows (its own folder) without touching
    /// the caller's.
    public void CopyFrom(ImportContext other)
    {
        ArgumentNullException.ThrowIfNull(other);

        SourcesRoot = other.SourcesRoot;
        CodeRoot = other.CodeRoot;
        Folder = other.Folder;
        OnConflict = other.OnConflict;
        LedgerPath = other.LedgerPath;
    }

    /// The file on disk a name under the sources (an asset's file name) is.
    public string FileOf(string sourcesName) =>
        SourcePath.FileOnDisk(SourcesRoot, CodeRoot, sourcesName);

    /// `file` (a name relative to the import, a .gltf's sidecar uri) as a name under the sources,
    /// in the import's folder.
    public string InFolder(string file) =>
        (Folder.Length == 0) ? file : Path.Join(Folder, file);
}
