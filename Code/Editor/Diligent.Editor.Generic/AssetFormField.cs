using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core.Serialization;

namespace Diligent.Editor.Generic;

/// One recorded value of an asset's Serialize: the label is the last Key before it (or "key[i]"
/// inside an unkeyed array), the category the outermost enclosing array's key, empty for top-level
/// fields. The grid groups each array's rows under a default-collapsed expander, so a bulk section
/// costs no layout until opened.
public sealed class AssetFormField
{
    /// The array key of the version envelope every versioned type writes first; structural, never
    /// shown or edited.
    public const string VersionsKey = "dataVersions";

    public string Label = string.Empty;

    public string Category = string.Empty;

    public AssetFormFieldKind Kind = AssetFormFieldKind.Scalar;

    /// When Kind is Scalar or ArrayCount.
    public ScalarKind ScalarKind = ScalarKind.Float32;

    /// Bool and integer scalars, array counts.
    public long IntValue;

    /// Float scalars.
    public double FloatValue;

    public string TextValue = string.Empty;

    public Guid GuidValue = Guid.Empty;

    public List<byte> BlobValue { get; } = [];

    public bool Editable => (Kind != AssetFormFieldKind.Blob)
        && (Kind != AssetFormFieldKind.ArrayCount) && (Category != VersionsKey);

    public void CopyTo(AssetFormField other)
    {
        ArgumentNullException.ThrowIfNull(other);

        other.Label = Label;
        other.Category = Category;
        other.Kind = Kind;
        other.ScalarKind = ScalarKind;
        other.IntValue = IntValue;
        other.FloatValue = FloatValue;
        other.TextValue = TextValue;
        other.GuidValue = GuidValue;
        other.BlobValue.Clear();
        other.BlobValue.AddRange(BlobValue);
    }

    /// Widens a raw scalar into the field's storage.
    ///
    /// The Beef read through a `void*`; the port's serializer surface passes the value's own
    /// bytes, as everywhere else in it, so the widening reads the span.
    public void ReadScalar(ReadOnlySpan<byte> value, ScalarKind kind)
    {
        ScalarKind = kind;
        switch (kind)
        {
            case ScalarKind.Bool:
                IntValue = (value[0] != 0) ? 1 : 0;
                break;

            case ScalarKind.Int8:
                IntValue = (sbyte)value[0];
                break;

            case ScalarKind.UInt8:
                IntValue = value[0];
                break;

            case ScalarKind.Int16:
                IntValue = MemoryMarshal.Read<short>(value);
                break;

            case ScalarKind.UInt16:
                IntValue = MemoryMarshal.Read<ushort>(value);
                break;

            case ScalarKind.Int32:
                IntValue = MemoryMarshal.Read<int>(value);
                break;

            case ScalarKind.UInt32:
                IntValue = MemoryMarshal.Read<uint>(value);
                break;

            case ScalarKind.Int64:
                IntValue = MemoryMarshal.Read<long>(value);
                break;

            case ScalarKind.UInt64:
                IntValue = (long)MemoryMarshal.Read<ulong>(value);
                break;

            case ScalarKind.Float32:
                FloatValue = MemoryMarshal.Read<float>(value);
                break;

            case ScalarKind.Float64:
                FloatValue = MemoryMarshal.Read<double>(value);
                break;

            default:
                break;
        }
    }

    /// Narrows the field's storage back out into a raw scalar.
    public void WriteScalar(Span<byte> value, ScalarKind kind)
    {
        switch (kind)
        {
            case ScalarKind.Bool:
                value[0] = (byte)((IntValue != 0) ? 1 : 0);
                break;

            case ScalarKind.Int8:
                value[0] = (byte)(sbyte)IntValue;
                break;

            case ScalarKind.UInt8:
                value[0] = (byte)IntValue;
                break;

            case ScalarKind.Int16:
                MemoryMarshal.Write(value, (short)IntValue);
                break;

            case ScalarKind.UInt16:
                MemoryMarshal.Write(value, (ushort)IntValue);
                break;

            case ScalarKind.Int32:
                MemoryMarshal.Write(value, (int)IntValue);
                break;

            case ScalarKind.UInt32:
                MemoryMarshal.Write(value, (uint)IntValue);
                break;

            case ScalarKind.Int64:
                MemoryMarshal.Write(value, IntValue);
                break;

            case ScalarKind.UInt64:
                MemoryMarshal.Write(value, (ulong)IntValue);
                break;

            case ScalarKind.Float32:
                MemoryMarshal.Write(value, (float)FloatValue);
                break;

            case ScalarKind.Float64:
                MemoryMarshal.Write(value, FloatValue);
                break;

            default:
                break;
        }
    }

    /// The guid as its row shows it, and as it is saved.
    public string GuidText() => GuidValue.ToString("D", CultureInfo.InvariantCulture);
}
