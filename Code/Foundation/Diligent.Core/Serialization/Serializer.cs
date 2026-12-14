using System;
using System.Collections.Generic;
using System.Globalization;

namespace Diligent.Core.Serialization;

/// The concrete base backends extend, holding the mode, the data-version scopes and a sticky
/// error.
///
/// Naming and object scopes carry no information in an unkeyed format, so they default to nothing
/// here and a keyed backend overrides what it needs. BeginArray, Scalar, Text and Blob stay
/// abstract: every backend has to move data.
public abstract class Serializer : ISerializer
{
    /// A flat stack of every open scope's entries, with the start index of each scope. The
    /// concrete type is always entry zero of its scope.
    private readonly List<SerializedDataVersion> m_versions = [];
    private readonly List<int> m_scopeStarts = [];

    private bool m_failed;
    private ErrorCode m_error;

    protected Serializer(SerializeMode mode)
    {
        Mode = mode;
    }

    public SerializeMode Mode { get; }

    public bool IsReading => Mode == SerializeMode.Read;

    public bool IsWriting => Mode == SerializeMode.Write;

    public bool IsOk => !m_failed;

    public bool IsPayloadOk => IsOk;

    public Result Status => m_failed ? Result.Fail(m_error) : Result.Ok;

    /// True for a backend whose structure is discoverable from the data, meaning keyed or text.
    /// False for a positional one, which needs explicit framing and versioning. A store uses this
    /// to add a format-version field only where the layout is not already self describing.
    public virtual bool IsSelfDescribing => false;

    public virtual bool BulkScalarArrays => false;

    public uint Version
    {
        get
        {
            if (m_scopeStarts.Count == 0)
            {
                return 0;
            }

            int start = m_scopeStarts[^1];
            return start < m_versions.Count ? m_versions[start].Version : 0;
        }
    }

    public uint VersionOf(ulong typeId)
    {
        if (m_scopeStarts.Count == 0)
        {
            return 0;
        }

        for (int i = m_scopeStarts[^1]; i < m_versions.Count; i++)
        {
            if (m_versions[i].TypeId == typeId)
            {
                return m_versions[i].Version;
            }
        }

        return 0;
    }

    public virtual void PushVersionScope(ReadOnlySpan<SerializedDataVersion> chain)
    {
        m_scopeStarts.Add(m_versions.Count);
        foreach (SerializedDataVersion entry in chain)
        {
            m_versions.Add(entry);
        }
    }

    public void PopVersionScope()
    {
        if (m_scopeStarts.Count == 0)
        {
            return;
        }

        int start = m_scopeStarts[^1];
        m_scopeStarts.RemoveAt(m_scopeStarts.Count - 1);
        if (m_versions.Count > start)
        {
            m_versions.RemoveRange(start, m_versions.Count - start);
        }
    }

    /// Routed into the serializer's status, so a failed payload surfaces exactly as a short read
    /// does. The first failure wins, since later ones are its consequences.
    public void FailPayload(ErrorCode code) => Fail(code);

    /// Where the first failure happened, in words, for a backend that can say (a text one knows
    /// the key it looked for and the scopes it was in); empty otherwise.
    public virtual string DescribeFailure() => string.Empty;

    /// See <see cref="ISerializer.HasKey"/>: a positional backend cannot tell, and says yes.
    public virtual bool HasKey(ReadOnlySpan<char> name) => true;

    public virtual void Key(ReadOnlySpan<char> name)
    {
    }

    public virtual void BeginObject()
    {
    }

    public virtual void EndObject()
    {
    }

    public virtual void EndArray()
    {
    }

    public abstract void BeginArray(ref uint count);

    public abstract void Scalar(Span<byte> value, ScalarKind kind);

    public abstract void Text(ref string value);

    public abstract void Blob(Span<byte> data);

    /// The canonical string, which is what a text backend wants. BinarySerializer overrides this
    /// with the compact raw form.
    ///
    /// A guid that does not parse leaves the value alone rather than zeroing it, and fails the
    /// payload: a malformed guid is corrupt data, not an empty one.
    public virtual void GuidValue(ref Guid value)
    {
        string text = Mode == SerializeMode.Write
            ? value.ToString("D", CultureInfo.InvariantCulture)
            : string.Empty;

        Text(ref text);

        if (Mode != SerializeMode.Read)
        {
            return;
        }

        if (Guid.TryParseExact(text, "D", out Guid parsed))
        {
            value = parsed;
        }
        else
        {
            Fail(ErrorCode.InvalidArgument);
        }
    }

    /// Brackets a self-delimiting sub-region (<see cref="ISerializer"/>'s), so a payload whose
    /// type this build cannot instantiate can be captured or skipped uniformly. Binary
    /// length-prefixes the enclosed bytes; a self-describing format leans on its own element
    /// boundaries and does nothing. Regions may nest.
    public virtual void BeginFramedRegion()
    {
    }

    public virtual void EndFramedRegion()
    {
    }

    public virtual bool RawRemainder(List<byte> blob) => false;

    /// True for a text format (ISerializer's).
    public virtual bool IsText => false;

    protected void Fail(ErrorCode code)
    {
        if (!m_failed)
        {
            m_failed = true;
            m_error = code;
        }
    }
}
