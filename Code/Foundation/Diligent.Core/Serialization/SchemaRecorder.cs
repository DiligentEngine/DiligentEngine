using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Diligent.Core.Serialization;

public enum SchemaNodeKind : byte
{
    /// BeginObject .. EndObject (the root is one).
    Object,

    /// BeginArray .. EndArray; the children are the elements written, in order.
    Array,

    /// One typed scalar; Scalar says which, Value its text.
    Scalar,

    /// A string; Value is it.
    Text,

    /// A guid; Value is its canonical thirty six character text.
    Guid,

    /// Opaque bytes; BlobSize is how many.
    Blob,
}

/// One thing a Serialize body wrote, in the order it wrote it.
public sealed class SchemaNode
{
    /// The Key that preceded it; empty for an array element or the root.
    public string Key { get; set; } = string.Empty;

    public SchemaNodeKind Kind { get; set; } = SchemaNodeKind.Object;

    /// For <see cref="SchemaNodeKind.Scalar"/>.
    public ScalarKind Scalar { get; set; } = ScalarKind.Bool;

    /// The value written, as text: a default constructed instance's default.
    public string Value { get; set; } = string.Empty;

    /// For <see cref="SchemaNodeKind.Array"/>: the element count written.
    public uint Count { get; set; }

    /// For <see cref="SchemaNodeKind.Blob"/>.
    public int BlobSize { get; set; }

    /// For Object and Array.
    public List<SchemaNode> Children { get; } = [];

    /// The first child with <paramref name="name"/> (an object's field by key); null when none.
    public SchemaNode? Find(string name)
    {
        foreach (SchemaNode child in Children)
        {
            if (string.Equals(child.Key, name, StringComparison.Ordinal))
            {
                return child;
            }
        }

        return null;
    }

    public SchemaNode? At(int index) =>
        index >= 0 && index < Children.Count ? Children[index] : null;
}

/// A serializer backend in WRITE mode that stores nothing and records what a Serialize body DID:
/// each Key with the scalar kind and the value that followed it, the nesting of objects and
/// arrays, text, guid and blob fields, and the data version chain a versioned payload pushed.
/// Driven through the real write path over a default constructed instance, the recording IS the
/// wire format: the order, keys, kinds and defaults the reader will expect, taken from the code
/// that writes real files rather than from reflection, which differs from the wire in field set,
/// order, encoding and defaults. The scene format reference is built from it.
public sealed class SchemaRecorder : Serializer
{
    /// The open object or array; the nodes are owned by the tree.
    private readonly List<SchemaNode> m_stack = [];
    private readonly List<SerializedDataVersion> m_chain = [];

    private string m_pendingKey = string.Empty;
    private bool m_chainTaken;

    public SchemaRecorder()
        : base(SerializeMode.Write)
    {
        Root = new SchemaNode { Kind = SchemaNodeKind.Object };
        m_stack.Add(Root);
    }

    /// The recording: an implicit root object holding what the body wrote at its top level.
    public SchemaNode Root { get; }

    /// The data version chain of the OUTERMOST versioned payload recorded (the concrete type
    /// first, then every versioned base), as VersionedPayload.Begin pushed it;
    /// empty when the body was not versioned.
    public ReadOnlySpan<SerializedDataVersion> VersionChain => CollectionsMarshal.AsSpan(m_chain);

    public override bool IsSelfDescribing => true;

    /// A scalar's text the way the schema shows a default: booleans as true and false, integers
    /// as decimal, floats as their shortest round trip decimal.
    ///
    /// The span is the value's own bytes, as everywhere else in this interface, and the width is
    /// the kind's.
    public static string ScalarText(ReadOnlySpan<byte> value, ScalarKind kind) => kind switch
    {
        ScalarKind.Bool => value[0] != 0 ? "true" : "false",
        ScalarKind.Int8 => ((sbyte)value[0]).ToString(CultureInfo.InvariantCulture),
        ScalarKind.UInt8 => value[0].ToString(CultureInfo.InvariantCulture),
        ScalarKind.Int16 =>
            MemoryMarshal.Read<short>(value).ToString(CultureInfo.InvariantCulture),
        ScalarKind.UInt16 =>
            MemoryMarshal.Read<ushort>(value).ToString(CultureInfo.InvariantCulture),
        ScalarKind.Int32 => MemoryMarshal.Read<int>(value).ToString(CultureInfo.InvariantCulture),
        ScalarKind.UInt32 =>
            MemoryMarshal.Read<uint>(value).ToString(CultureInfo.InvariantCulture),
        ScalarKind.Int64 => MemoryMarshal.Read<long>(value).ToString(CultureInfo.InvariantCulture),
        ScalarKind.UInt64 =>
            MemoryMarshal.Read<ulong>(value).ToString(CultureInfo.InvariantCulture),
        ScalarKind.Float32 =>
            MemoryMarshal.Read<float>(value).ToString(CultureInfo.InvariantCulture),
        ScalarKind.Float64 =>
            MemoryMarshal.Read<double>(value).ToString(CultureInfo.InvariantCulture),
        _ => string.Empty,
    };

    // ---- every operation records and moves nothing ----------------------------------------

    public override void Key(ReadOnlySpan<char> name) => m_pendingKey = name.ToString();

    public override void BeginObject() => m_stack.Add(Add(SchemaNodeKind.Object));

    public override void EndObject() => Pop();

    public override void BeginArray(ref uint count)
    {
        SchemaNode node = Add(SchemaNodeKind.Array);
        node.Count = count;
        m_stack.Add(node);
    }

    public override void EndArray() => Pop();

    public override void Scalar(Span<byte> value, ScalarKind kind)
    {
        SchemaNode node = Add(SchemaNodeKind.Scalar);
        node.Scalar = kind;
        node.Value = ScalarText(value, kind);
    }

    public override void Text(ref string value) => Add(SchemaNodeKind.Text).Value = value;

    public override void GuidValue(ref Guid value) =>
        Add(SchemaNodeKind.Guid).Value = value.ToString("D", CultureInfo.InvariantCulture);

    public override void Blob(Span<byte> data) =>
        Add(SchemaNodeKind.Blob).BlobSize = data.Length;

    public override void PushVersionScope(ReadOnlySpan<SerializedDataVersion> chain)
    {
        if (!m_chainTaken)
        {
            foreach (SerializedDataVersion entry in chain)
            {
                m_chain.Add(entry);
            }

            m_chainTaken = true;
        }

        base.PushVersionScope(chain);
    }

    private SchemaNode Add(SchemaNodeKind kind)
    {
        SchemaNode node = new SchemaNode { Kind = kind, Key = m_pendingKey };
        m_pendingKey = string.Empty;
        m_stack[^1].Children.Add(node);
        return node;
    }

    /// The root never pops: an unbalanced End is the body's bug, not a crash.
    private void Pop()
    {
        if (m_stack.Count > 1)
        {
            m_stack.RemoveAt(m_stack.Count - 1);
        }
    }
}
