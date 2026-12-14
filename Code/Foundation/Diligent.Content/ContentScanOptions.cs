using System;
using Diligent.Core.Serialization;

namespace Diligent.Content;

/// How a ContentDatabase reads its envelopes' headers, beyond its format.
public struct ContentScanOptions
{
    public ContentScanOptions()
    {
    }

    /// Reads the headers at the scan and on refresh; null, the database's own factory does. A
    /// factory that reads only the leading ContentDatabase.HeaderKeyCount keys spares parsing each
    /// file whole (XmlLeadingSerializerFactory). BORROWED: it outlives the database.
    public SerializerFactory? HeaderFactory { get; set; } = null;

    /// Told how many envelopes the scan at construction has read so far, as it reads them.
    /// BORROWED: called during the construction only.
    public Action<int>? OnScanned { get; set; } = null;

    /// When another envelope claims a guid the index holds: whether the record held keeps it (by
    /// the two records' paths, held then claiming). Null, the first read keeps it. A project keeps
    /// its own record over a plugin's, whichever was read first. BORROWED: it outlives the
    /// database.
    public Func<string, string, bool>? KeepsIdentity { get; set; } = null;
}
