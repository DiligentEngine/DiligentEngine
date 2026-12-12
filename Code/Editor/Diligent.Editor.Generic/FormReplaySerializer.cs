using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.Editor.Generic;

/// Feeds recorded fields back through a Serialize, in read mode, with one field patched. A shape
/// mismatch flips the replay inert: the object keeps its live values from there.
internal sealed class FormReplaySerializer : Serializer
{
    /// Borrowed.
    private readonly List<AssetFormField> m_fields;

    private readonly int m_patchIndex;

    /// Borrowed.
    private readonly AssetFormField m_patch;

    private int m_cursor;
    private bool m_desynced;

    internal FormReplaySerializer(List<AssetFormField> fields, int patchIndex,
        AssetFormField patch)
        : base(SerializeMode.Read)
    {
        m_fields = fields;
        m_patchIndex = patchIndex;
        m_patch = patch;
    }

    public override void BeginArray(ref uint count)
    {
        AssetFormField? field = Next(AssetFormFieldKind.ArrayCount);
        if (field != null)
        {
            count = (uint)field.IntValue;
        }
    }

    public override void Scalar(Span<byte> value, ScalarKind kind)
    {
        AssetFormField? field = Next(AssetFormFieldKind.Scalar);
        if (field == null)
        {
            return;
        }

        if (field.ScalarKind == kind)
        {
            field.WriteScalar(value, kind);
        }
        else
        {
            m_desynced = true;
        }
    }

    public override void Text(ref string value)
    {
        AssetFormField? field = Next(AssetFormFieldKind.Text);
        if (field != null)
        {
            value = field.TextValue;
        }
    }

    public override void GuidValue(ref Guid value)
    {
        AssetFormField? field = Next(AssetFormFieldKind.Guid);
        if (field != null)
        {
            value = field.GuidValue;
        }
    }

    public override void Blob(Span<byte> data)
    {
        AssetFormField? field = Next(AssetFormFieldKind.Blob);
        if (field == null)
        {
            return;
        }

        if (field.BlobValue.Count == data.Length)
        {
            if (data.Length > 0)
            {
                System.Runtime.InteropServices.CollectionsMarshal.AsSpan(field.BlobValue)
                    .CopyTo(data);
            }
        }
        else
        {
            m_desynced = true;
        }
    }

    private AssetFormField? Next(AssetFormFieldKind expected)
    {
        if (m_desynced || (m_cursor >= m_fields.Count))
        {
            m_desynced = true;
            return null;
        }

        int index = m_cursor++;
        AssetFormField stored = m_fields[index];
        if (stored.Kind != expected)
        {
            m_desynced = true;
            return null;
        }

        return (index == m_patchIndex) ? m_patch : stored;
    }
}
