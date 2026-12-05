using System;
using Diligent.Core.IO;
using Diligent.Core.Serialization;

namespace Diligent.Core.Tests;

/// A backend that takes Serializer's DEFAULT guid handling, which is the canonical string.
///
/// BinarySerializer overrides GuidValue with the compact raw form, so the default is otherwise
/// unreachable until a text backend exists. Everything else is delegated, since only the guid
/// path is under test.
internal sealed class StringGuidSerializer : Serializer
{
    private readonly BinarySerializer m_inner;

    public StringGuidSerializer(IStream stream, SerializeMode mode)
        : base(mode)
    {
        m_inner = new BinarySerializer(stream, mode);
    }

    public override void BeginArray(ref uint count) => m_inner.BeginArray(ref count);

    public override void Scalar(Span<byte> value, ScalarKind kind) => m_inner.Scalar(value, kind);

    public override void Text(ref string value) => m_inner.Text(ref value);

    public override void Blob(Span<byte> data) => m_inner.Blob(data);
}
