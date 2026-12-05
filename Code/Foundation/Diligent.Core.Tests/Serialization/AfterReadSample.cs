using Diligent.Core.Serialization;

namespace Diligent.Core.Tests;

/// A serializable type with the after-read hook: it counts how often it was called and sees the
/// fields already read.
[Serialized(1, afterRead: true)]
internal sealed partial class AfterReadSample
{
    public int Value;

    [NotSerialized]
    public int ReadCount;

    [NotSerialized]
    public int ValueSeen;

    [NotSerialized]
    public uint VersionSeen;

    public void AfterRead(uint readVersion)
    {
        ReadCount++;
        ValueSeen = Value;
        VersionSeen = readVersion;
    }
}
