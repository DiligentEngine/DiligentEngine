using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Pipeline.Importer;

/// Everything an import would create, in fan out order.
///
/// EMPTY means the importer offers no per resource review, so the dialog shows its toggles and
/// nothing else.
public sealed class ImportPlan : ISerializable
{
    public List<ImportPlanEntry> Entries { get; } = [];

    public bool IsEmpty => Entries.Count == 0;

    public ImportPlanEntry? Find(ImportResourceKind kind, string sourceName)
    {
        foreach (ImportPlanEntry entry in Entries)
        {
            if ((entry.Kind == kind) && (entry.SourceName == sourceName))
            {
                return entry;
            }
        }

        return null;
    }

    /// Appends an entry. The Beef TOOK OWNERSHIP of it; the collector owns it here.
    public void Add(ImportPlanEntry entry) => Entries.Add(entry);

    /// Becomes a copy of `other`, letting go of what it had: each entry copied, a part's own
    /// settings shared (ImportPlanEntry.Settings).
    public void CopyFrom(ImportPlan other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Entries.Clear();
        foreach (ImportPlanEntry entry in other.Entries)
        {
            ImportPlanEntry copy =
                new ImportPlanEntry(entry.Kind, entry.SourceName, entry.TargetName)
                {
                    Enabled = entry.Enabled,
                };
            copy.SetSettings(entry.Settings);
            Entries.Add(copy);
        }
    }

    /// Re-import memory: overlays a PREVIOUS import's stored decisions onto a freshly described
    /// plan.
    ///
    /// A matched entry, by kind and source name, takes the stored enabled state and rename; a
    /// resource that is NEW in the source keeps the defaults it was described with. So re-importing
    /// does not re-ask what was already settled, and does not silently settle what has not been.
    public void MergeStoredSelection(ImportPlan stored)
    {
        ArgumentNullException.ThrowIfNull(stored);

        foreach (ImportPlanEntry entry in Entries)
        {
            ImportPlanEntry? match = stored.Find(entry.Kind, entry.SourceName);
            if (match == null)
            {
                continue;
            }

            entry.Enabled = match.Enabled;
            if (match.TargetName.Length != 0)
            {
                entry.TargetName = match.TargetName;
            }

            if (match.Settings != null)
            {
                entry.SetSettings(match.Settings);
            }
        }
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.Key("entries");
        SerializeObjectList(ar, Entries);
        if (ar.Mode != SerializeMode.Read)
        {
            return;
        }

        // An entry of a kind not registered this run is left out.
        _ = Entries.RemoveAll(entry => !entry.Known);
    }
}
