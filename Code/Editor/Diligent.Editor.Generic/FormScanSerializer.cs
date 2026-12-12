using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core.Serialization;

namespace Diligent.Editor.Generic;

/// Records every value a Serialize produces, in write mode, as an ordinal field list.
internal sealed class FormScanSerializer : Serializer
{
    /// Borrowed; the list owns the fields.
    private readonly List<AssetFormField> m_fields;

    private readonly List<string> m_arrayKeys = [];
    private readonly List<uint> m_arrayIndices = [];

    private string m_lastKey = string.Empty;

    internal FormScanSerializer(List<AssetFormField> fields)
        : base(SerializeMode.Write) => m_fields = fields;

    public override void Key(ReadOnlySpan<char> name) => m_lastKey = name.ToString();

    public override void BeginArray(ref uint count)
    {
        AssetFormField field = NewField(AssetFormFieldKind.ArrayCount);
        field.ScalarKind = ScalarKind.UInt32;
        field.IntValue = count;
        m_arrayKeys.Add(CurrentLabel());
        m_arrayIndices.Add(0);
    }

    public override void EndArray()
    {
        if (m_arrayKeys.Count != 0)
        {
            m_arrayKeys.RemoveAt(m_arrayKeys.Count - 1);
            m_arrayIndices.RemoveAt(m_arrayIndices.Count - 1);
        }
    }

    public override void Scalar(Span<byte> value, ScalarKind kind)
    {
        NewField(AssetFormFieldKind.Scalar).ReadScalar(value, kind);
        BumpArrayIndex();
    }

    public override void Text(ref string value)
    {
        NewField(AssetFormFieldKind.Text).TextValue = value;
        BumpArrayIndex();
    }

    public override void GuidValue(ref Guid value)
    {
        NewField(AssetFormFieldKind.Guid).GuidValue = value;
        BumpArrayIndex();
    }

    public override void Blob(Span<byte> data)
    {
        AssetFormField field = NewField(AssetFormFieldKind.Blob);
        if (data.Length > 0)
        {
            field.BlobValue.AddRange(data);
        }

        BumpArrayIndex();
    }

    /// A field labelled and stamped with the outermost array's key as its category.
    private AssetFormField NewField(AssetFormFieldKind kind)
    {
        AssetFormField field = new AssetFormField
        {
            Kind = kind,
            Label = CurrentLabel(),
        };

        if (m_arrayKeys.Count != 0)
        {
            field.Category = m_arrayKeys[0];
        }

        m_fields.Add(field);
        return field;
    }

    /// Inside an unkeyed array, where elements serialize without Key calls, elements label as
    /// "arrayKey[i]"; a keyed field inside an array keeps its own key.
    private string CurrentLabel()
    {
        if ((m_arrayKeys.Count != 0)
            && ((m_lastKey.Length == 0) || (m_arrayKeys[^1] == m_lastKey)))
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{m_arrayKeys[^1]}[{m_arrayIndices[^1]}]");
        }

        return m_lastKey;
    }

    private void BumpArrayIndex()
    {
        if (m_arrayIndices.Count != 0)
        {
            m_arrayIndices[^1]++;
        }
    }
}
