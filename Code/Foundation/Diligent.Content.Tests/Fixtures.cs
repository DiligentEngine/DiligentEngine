using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.VFS;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Xml.Serialization.XmlFormat;

namespace Diligent.Content.Tests;

/// The registry for this project's serializable types, generated from the declarations.
[SerializableRegistry]
internal static partial class TestSerializables
{
}

/// A stored object. Nothing here describes its data: the fields are the description.
[Serialized]
internal sealed partial class TestAsset
{
    public int Width;
    public int Height;
    public float Scale;
    public Float3 Tint;
}

/// Many small fields: a record whose binary envelope is read field by field.
[Serialized]
internal sealed partial class WordsRecord
{
    public List<string> Words = [];
}

/// Counts the reads of its body, so a test can tell a refused payload was never walked.
[Serialized(0, afterRead: true)]
internal sealed partial class CountedRecord
{
    public int Value;

    [NotSerialized]
    public static int Reads;

    // As SourcedRecord's: counted on the type, so the hook stays an instance method.
#pragma warning disable CA1822 // Mark members as static
    public void AfterRead(uint readVersion) => Reads++;
#pragma warning restore CA1822 // Mark members as static
}

/// Made from a file, as an asset is, and counting its payload's reads.
[Serialized(0, afterRead: true)]
internal sealed partial class SourcedRecord
{
    public string File = string.Empty;

    [NotSerialized]
    public static int Reads;

    // Counted on the TYPE, as the Beef counted it: a test asks how many payload reads happened
    // across every instance. CA1822 would make the hook static, which the generated body cannot
    // call.
#pragma warning disable CA1822 // Mark members as static
    public void AfterRead(uint readVersion) => Reads++;
#pragma warning restore CA1822 // Mark members as static

    public string SourceName() => File;
}

/// A scratch directory, a mount over it, and a database on top.
///
/// Every case builds one of these, so the whole stack is exercised end to end rather than against
/// a stand-in for the filesystem.
internal sealed class ContentFixture : IDisposable
{
    private readonly string m_root;

    public ContentFixture(string root, bool useXml)
    {
        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);

        Mount = new NativeFileSystem(m_root);
        Factory = useXml
            ? XmlSerializerFactory()
            : (stream, mode) => new BinarySerializerContext(stream, mode);
    }

    public NativeFileSystem Mount { get; }

    public SerializerFactory Factory { get; }

    /// A fresh database over the same directory, which is how a rescan is tested: whatever the
    /// previous session wrote has to be found again from the files alone.
    ///
    /// A registry may be given, which is what lets one process hold two databases resolving stored
    /// type names through different tables.
    public ContentDatabase Open(SerializableRegistry? serializables = null) =>
        new ContentDatabase(Mount, Factory, "asset", serializables);

    public void Dispose() => RemoveDirectoryRecursive(m_root);
}

/// A mount that passes everything to another and counts the reads reaching its files.
internal sealed class CountingMount : IFileSystem, IEnumerableFileSystem
{
    private readonly NativeFileSystem m_inner;

    public CountingMount(NativeFileSystem inner) => m_inner = inner;

    public int Reads { get; set; }

    public IStream? Open(string path, FileMode mode)
    {
        IStream? stream = m_inner.Open(path, mode);
        return stream is not null ? new Counted(stream, this) : null;
    }

    public bool Exists(string path) => m_inner.Exists(path);

    public Result Enumerate(string folder, List<DirEntry> outEntries) =>
        m_inner.Enumerate(folder, outEntries);

    private sealed class Counted : IStream, IDisposable
    {
        private readonly IStream m_inner;
        private readonly CountingMount m_owner;

        public Counted(IStream inner, CountingMount owner)
        {
            m_inner = inner;
            m_owner = owner;
        }

        public bool IsValid => m_inner.IsValid;

        public int Read(Span<byte> destination)
        {
            m_owner.Reads++;
            return m_inner.Read(destination);
        }

        public int Write(ReadOnlySpan<byte> source) => m_inner.Write(source);

        public long Seek(long offset, System.IO.SeekOrigin origin) => m_inner.Seek(offset, origin);

        public long Tell() => m_inner.Tell();

        public long Size() => m_inner.Size();

        public void Dispose() => (m_inner as IDisposable)?.Dispose();
    }
}
