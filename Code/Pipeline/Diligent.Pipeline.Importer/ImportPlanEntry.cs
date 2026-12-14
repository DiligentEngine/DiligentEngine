using System;
using Diligent.Core.Serialization;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Pipeline.Importer;

/// One resource an import WOULD create.
public sealed class ImportPlanEntry : ISerializable
{
    public ImportResourceKind Kind = ImportResourceKind.Texture;

    /// The importer's deterministic base name for the resource, which is the stable key a commit
    /// matches on.
    public string SourceName = string.Empty;

    /// What the user wants it called, defaulting to the source name.
    public string TargetName = string.Empty;

    /// An unchecked entry is skipped.
    public bool Enabled = true;

    public ImportPlanEntry()
    {
    }

    public ImportPlanEntry(ImportResourceKind kind, string sourceName, string targetName)
    {
        Kind = kind;
        SourceName = sourceName;
        TargetName = targetName;
    }

    /// The part's own settings (a clip's root motion), a reflected object its importer made
    /// (IFileImporter.PartSettings), shared with the plan's copies; null while nobody asked, the
    /// part then importing as it would have. Not stored with a previous import's selection: the
    /// part's asset holds them.
    ///
    /// A PLAIN REFERENCE where the Beef held a RefCounted: the collector decides when the settings
    /// go, as everywhere else the port retired reference counting.
    public object? Settings { get; private set; }

    /// Shares `settings` (null: none), letting go of what the entry had.
    public void SetSettings(object? settings) => Settings = settings;

    /// Read from a stored plan: false when its kind is a registered one not registered this run
    /// (its plugin off), the plan then leaving it out.
    public bool Known = true;

    /// A built-in kind is stored by its value, a registered one by its id too ("kindId", empty for
    /// a built-in one), since a registered kind's value differs between runs.
    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        string kindId = string.Empty;
        if (ar.Mode != SerializeMode.Read)
        {
            ImportResourceKindInfo? info = ImportResourceKinds.Info(Kind);
            if (info != null)
            {
                kindId = info.Id;
            }
        }

        ar.Key("kind");
        SerializeEnum(ar, ref Kind);
        Serializing.Serialize(ar, "sourceName", ref SourceName);
        Serializing.Serialize(ar, "targetName", ref TargetName);
        SerializeValue(ar, "enabled", ref Enabled);

        // Before it: built-in kinds only.
        if ((ar.Mode != SerializeMode.Read) || ar.HasKey("kindId"))
        {
            Serializing.Serialize(ar, "kindId", ref kindId);
        }

        if (ar.Mode != SerializeMode.Read)
        {
            return;
        }

        if (((byte)Kind == 5) && (kindId.Length == 0))
        {
            kindId = ImportResourceKinds.FormerCollisionKindId;
        }

        if (kindId.Length == 0)
        {
            Known = (byte)Kind < (byte)ImportResourceKind.FirstRegistered;
        }
        else
        {
            Known = ImportResourceKinds.Find(kindId, out Kind);
        }
    }
}
