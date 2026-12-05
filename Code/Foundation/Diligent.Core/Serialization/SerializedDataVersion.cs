namespace Diligent.Core.Serialization;

/// One entry of a data-version scope: a stable type id, and the version the DATA carries.
///
/// Writing records the type's current version; reading records whatever the stream stored, so a
/// Serialize body can branch on the version its data was written with.
public readonly struct SerializedDataVersion
{
    public SerializedDataVersion(ulong typeId, uint version)
    {
        TypeId = typeId;
        Version = version;
    }

    public ulong TypeId { get; }

    public uint Version { get; }
}
