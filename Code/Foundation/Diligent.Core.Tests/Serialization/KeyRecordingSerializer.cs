using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Core.Serialization;

namespace Diligent.Core.Tests;

/// A backend that records the KEYS a body emits, and delegates everything else.
///
/// The keys are the text format. Binary ignores them, so without something that watches them the
/// name a field is stored under is unverifiable, and it is exactly the thing that has to match
/// across engines reading the same project.
internal sealed class KeyRecordingSerializer : Serializer
{
    private readonly BinarySerializer m_inner;

    public KeyRecordingSerializer(IStream stream, SerializeMode mode)
        : base(mode)
    {
        m_inner = new BinarySerializer(stream, mode);
    }

    public List<string> Keys { get; } = [];

    public override void Key(ReadOnlySpan<char> name)
    {
        Keys.Add(name.ToString());
        m_inner.Key(name);
    }

    public override void BeginObject() => m_inner.BeginObject();

    public override void EndObject() => m_inner.EndObject();

    public override void BeginArray(ref uint count) => m_inner.BeginArray(ref count);

    public override void EndArray() => m_inner.EndArray();

    public override void Scalar(Span<byte> value, ScalarKind kind) => m_inner.Scalar(value, kind);

    public override void Text(ref string value) => m_inner.Text(ref value);

    public override void Blob(Span<byte> data) => m_inner.Blob(data);

    public override void GuidValue(ref Guid value) => m_inner.GuidValue(ref value);
}
