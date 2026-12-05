using Diligent.Core.Serialization;

namespace Diligent.Core.Tests;

/// A serializable type that declares a data version, so its payload carries a version envelope a
/// later build can branch on.
[Serialized(3)]
internal sealed partial class VersionedSample
{
    public int Value;
}

/// A record whose layout grew at its end: version 2 appended `Added`, and its legacy reader still
/// decodes version 1, so data stored before the field reads with it at its default.
[Serialized(2, minReadVersion: 1)]
internal sealed partial class GrownVersionedSample
{
    public int Value;

    [Appended(2)]
    public int Added = -2;
}

/// A record whose layout lost a field: version 2 dropped `oldCount`, which version 1 stored
/// between the other two. Its legacy reader still decodes version 1, the dropped value into
/// `Carried`, which nothing writes.
[Serialized(2, minReadVersion: 1)]
internal sealed partial class ShrunkVersionedSample
{
    public int Before;

    [Retired(2, "oldCount")]
    public int Carried;

    public int After;
}

/// A record whose field took a new key at version 2: version 1 stored `Moved` as `oldName`. Its
/// legacy reader still decodes version 1.
[Serialized(2, minReadVersion: 1)]
internal sealed partial class RenamedVersionedSample
{
    public int Before;

    [Renamed(2, "oldName")]
    public int Moved;

    public int After;
}
