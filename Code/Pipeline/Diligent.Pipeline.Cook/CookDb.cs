using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.VFS;

namespace Diligent.Pipeline.Cook;

/// The persisted pipeline state: what each source cooked to last time.
///
/// A missing, corrupt or differently versioned file loads as EMPTY, which re-plans everything. That
/// is the right failure: a cook that ran too much is slow, and one that ran too little is wrong.
public sealed class CookDb
{
    /// 2: a file memo records when it was hashed; 3: a record says it was skipped; 4: a record
    /// keeps its scan.
    public const uint Version = 4;

    public const string DefaultName = "cook.db";

    private readonly Dictionary<Guid, CookRecord> m_records = [];
    private readonly List<CookRecord> m_storage = [];

    public int Count => m_storage.Count;

    public CookRecord? Find(Guid source) =>
        m_records.TryGetValue(source, out CookRecord? record) ? record : null;

    public CookRecord Upsert(Guid source)
    {
        CookRecord? existing = Find(source);
        if (existing != null)
        {
            return existing;
        }

        CookRecord record = new CookRecord
        {
            Source = source,
        };
        m_storage.Add(record);
        m_records[source] = record;
        return record;
    }

    public void Remove(Guid source)
    {
        if (!m_records.Remove(source))
        {
            return;
        }

        for (int i = 0; i < m_storage.Count; i++)
        {
            if (m_storage[i].Source == source)
            {
                m_storage.RemoveAt(i);
                return;
            }
        }
    }

    public void ForEach(Action<CookRecord> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        foreach (CookRecord record in m_storage)
        {
            action(record);
        }
    }

    public void Load(IFileSystem cache, string name = DefaultName)
    {
        ArgumentNullException.ThrowIfNull(cache);

        m_storage.Clear();
        m_records.Clear();

        IStream? stream = cache.Open(name, FileMode.Read);
        if (stream == null)
        {
            return;
        }

        try
        {
            BinarySerializer serializer = new BinarySerializer(stream, SerializeMode.Read);
            uint version = 0;
            ulong count = 0;
            Serializing.SerializeValue(serializer, "version", ref version);
            if (!serializer.IsOk || (version != Version))
            {
                // Another build wrote it, so nothing here can be trusted.
                return;
            }

            Serializing.SerializeValue(serializer, "count", ref count);
            for (ulong i = 0; serializer.IsOk && (i < count); i++)
            {
                CookRecord record = new CookRecord();
                ((ISerializable)record).Serialize(serializer);
                if (!serializer.IsOk)
                {
                    break;
                }

                m_storage.Add(record);
                m_records[record.Source] = record;
            }

            if (!serializer.IsOk)
            {
                // Corrupt: everything re-plans rather than half the project cooking against
                // records that may or may not describe it.
                m_storage.Clear();
                m_records.Clear();
            }
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }

    public Result Save(IFileSystem cache, string name = DefaultName)
    {
        if (cache is not IWritableFileSystem writable)
        {
            return Result.Fail(ErrorCode.NotSupported);
        }

        Diligent.Core.IO.MemoryStream buffer = new Diligent.Core.IO.MemoryStream();
        BinarySerializer serializer = new BinarySerializer(buffer, SerializeMode.Write);
        uint version = Version;
        ulong count = (ulong)m_storage.Count;
        Serializing.SerializeValue(serializer, "version", ref version);
        Serializing.SerializeValue(serializer, "count", ref count);
        foreach (CookRecord record in m_storage)
        {
            ((ISerializable)record).Serialize(serializer);
        }

        if (!serializer.IsOk)
        {
            return Result.Fail(ErrorCode.Internal);
        }

        return writable.Save(name, buffer.Bytes);
    }
}
