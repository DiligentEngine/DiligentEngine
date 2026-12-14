using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Diligent.Editor.Project;

/// Why an instance seeds the reachable closure.
public enum ExportRootReason
{
    /// ProjectSettings.DefaultSceneId.
    DefaultScene,

    /// The startup behaviour's own imported asset; the source file ships regardless.
    StartupScript,

    /// An instance flagged "Always Export".
    Flag,

    /// An instance under a group flagged "Always export contents".
    Group,

    /// A manifest default reference: input map, bus layout, UI font, loading screen.
    ManifestDefault,

    /// A record of the project's own: an export that does not prune ships them all, and a plugin's
    /// content only when they reach it.
    Own,
}

/// The reasons' wire names, as a report writes them.
///
/// The Beef put this on the enum as a `Name` property, which C# has no place for: an enum carries
/// no members. An extension method keeps the call reading the same (`reason.Name()`).
public static class ExportRootReasonNames
{
    public static string Name(this ExportRootReason reason) => reason switch
    {
        ExportRootReason.DefaultScene => "default-scene",
        ExportRootReason.StartupScript => "startup-script",
        ExportRootReason.Flag => "always-export",
        ExportRootReason.Group => "always-export-group",
        ExportRootReason.Own => "own",
        _ => "manifest-default",
    };
}

/// One seed entry point of the reachable closure.
public sealed class ExportRoot
{
    public Guid Id;

    /// The instance's source path, for the report; empty when unresolved.
    public string Name = string.Empty;

    public ExportRootReason Reason = ExportRootReason.DefaultScene;

    public ExportRoot Clone() => new ExportRoot
    {
        Id = Id,
        Name = Name,
        Reason = Reason,
    };
}

/// The cook, stage and pack totals of one export.
public sealed class ExportStats
{
    public int Cooked;

    public int CookFailed;

    public int ScenesStaged;

    public int FilesPacked;

    /// The project's custom shaders the dist ships (their cooked ShaderSource products): the shader
    /// pack step cooks each into the dist's pack, as bytecode.
    public List<Guid> Shaders { get; } = [];

    public void CopyTo(ExportStats other)
    {
        ArgumentNullException.ThrowIfNull(other);
        other.Cooked = Cooked;
        other.CookFailed = CookFailed;
        other.ScenesStaged = ScenesStaged;
        other.FilesPacked = FilesPacked;
        other.Shaders.Clear();
        other.Shaders.AddRange(Shaders);
    }
}

/// What the closure pruning kept and dropped, with the roots and their reasons.
public sealed class PruningReport
{
    public bool Pruned;

    public List<ExportRoot> Roots { get; } = [];

    /// Scenes plus cooked products in the closure, the size on disk.
    public int KeptCount;

    /// The instance paths excluded: unreferenced, or unfinished.
    public List<string> Dropped { get; } = [];

    public void CopyTo(PruningReport other)
    {
        ArgumentNullException.ThrowIfNull(other);
        other.Pruned = Pruned;
        other.Roots.Clear();
        foreach (ExportRoot root in Roots)
        {
            other.Roots.Add(root.Clone());
        }

        other.KeptCount = KeptCount;
        other.Dropped.Clear();
        other.Dropped.AddRange(Dropped);
    }

    public void Format(StringBuilder text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _ = text.Append("Export reachability pruning report\n");
        _ = text.Append("==================================\n");
        _ = text.AppendFormat(CultureInfo.InvariantCulture, "kept: {0} instance(s) in the closure\n",
            KeptCount);
        _ = text.AppendFormat(CultureInfo.InvariantCulture, "roots: {0}\n", Roots.Count);
        foreach (ExportRoot root in Roots)
        {
            _ = text.AppendFormat(CultureInfo.InvariantCulture, "  - {0}  [{1}]\n",
                (root.Name.Length == 0) ? "(unresolved)" : root.Name, root.Reason.Name());
        }

        _ = text.AppendFormat(CultureInfo.InvariantCulture, "dropped: {0} instance(s)\n",
            Dropped.Count);
        foreach (string dropped in Dropped)
        {
            _ = text.AppendFormat(CultureInfo.InvariantCulture, "  - {0}\n", dropped);
        }
    }
}

/// What one export produced.
public sealed class ExportResult
{
    public ExportStats Content { get; } = new ExportStats();

    /// The player, the template's sidecars and the preset's additional files copied.
    public int FilesStaged;

    public string OutputDirectory = string.Empty;

    /// Set when the resolved template was built against another engine version.
    public string EngineVersionWarning = string.Empty;

    public PruningReport Pruning { get; } = new PruningReport();

    /// Which player the dist runs (the template's or the project's own) and why.
    public string PlayerReason = string.Empty;

    /// Why the export stopped short (the project's plugins, a failing export hook); empty when it
    /// did not.
    public string Refusal = string.Empty;

    public void CopyTo(ExportResult other)
    {
        ArgumentNullException.ThrowIfNull(other);
        other.PlayerReason = PlayerReason;
        other.Refusal = Refusal;
        Content.CopyTo(other.Content);
        other.FilesStaged = FilesStaged;
        other.OutputDirectory = OutputDirectory;
        other.EngineVersionWarning = EngineVersionWarning;
        Pruning.CopyTo(other.Pruning);
    }
}

/// How New Project's check line reads: green, amber (it goes ahead), or red (Create waits).
public enum NewProjectCheckLevel
{
    Ok,

    Warning,

    Error,
}

/// What New Project's folder is for: a new project made there, or a sample downloaded into it.
public enum NewProjectAction
{
    Create,

    Download,
}

/// New Project's check, kept current as the fields change: where the project goes, and what to say
/// about it (ProjectManagerController.CheckNewProject).
public sealed class NewProjectCheck
{
    public NewProjectCheckLevel Level = NewProjectCheckLevel.Error;

    public string Message = string.Empty;

    /// The project's folder; empty when there is none yet.
    public string Target = string.Empty;

    /// The project's name, its spaces at either end trimmed.
    public string Name = string.Empty;
}
