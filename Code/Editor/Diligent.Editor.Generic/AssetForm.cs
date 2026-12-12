using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;

namespace Diligent.Editor.Generic;

/// The serialize-driven form model: assets are not reflected, their fields exist only in
/// Serialize, so a scanning serializer runs the object's own Serialize in write mode and records
/// every named value as an ordinal field list; edits replay Serialize in read mode feeding the
/// recorded values back with one field patched. The versioned envelope a type writes first carries
/// its own version scope, so a version-gated field scans and replays naturally. A patch that
/// changes Serialize's control flow desyncs the replay fail-safe and the caller re-scans.
public static class AssetForm
{
    /// Runs the object's Serialize in write mode into a field list.
    public static Result Scan(ISerializable value, List<AssetFormField> outFields)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(outFields);

        outFields.Clear();
        FormScanSerializer scanner = new FormScanSerializer(outFields);
        value.Serialize(scanner);
        return scanner.Status;
    }

    /// Replays the fields through Serialize in read mode with fields[index] replaced by the new
    /// value. On a shape mismatch the replay goes inert from that point; callers re-scan
    /// afterwards regardless.
    public static Result ApplyField(ISerializable value, List<AssetFormField> fields, int index,
        AssetFormField newValue)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(fields);

        if ((index < 0) || (index >= fields.Count))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        FormReplaySerializer replayer = new FormReplaySerializer(fields, index, newValue);
        value.Serialize(replayer);
        return replayer.Status;
    }

    /// True when two scans have the same shape (count, kinds, labels): a shape change after a
    /// patch means a conditional branch flipped and the grid must rebuild.
    public static bool ShapeEquals(List<AssetFormField> a, List<AssetFormField> b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);

        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if ((a[i].Kind != b[i].Kind) || (a[i].ScalarKind != b[i].ScalarKind)
                || (a[i].Label != b[i].Label))
            {
                return false;
            }
        }

        return true;
    }

    /// The index of the field with this label, or -1.
    public static int IndexOf(List<AssetFormField> fields, string label)
    {
        ArgumentNullException.ThrowIfNull(fields);

        for (int i = 0; i < fields.Count; i++)
        {
            if (fields[i].Label == label)
            {
                return i;
            }
        }

        return -1;
    }
}
