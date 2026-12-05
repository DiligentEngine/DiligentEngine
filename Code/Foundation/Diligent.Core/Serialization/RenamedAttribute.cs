using System;

namespace Diligent.Core.Serialization;

/// A field whose wire key changed at data version <see cref="Since"/>, which data stored before
/// it still carries under <see cref="FormerKey"/>: [Serializable]'s body reads such data (its
/// legacy reader, minReadVersion) from the former key and writes only the field's own, so a file
/// saved again holds the new key alone. The field keeps its place, so a positional payload reads
/// it as before.
[AttributeUsage(AttributeTargets.Field, AllowMultiple = false, Inherited = false)]
public sealed class RenamedAttribute : Attribute
{
    public RenamedAttribute(uint since, string formerKey)
    {
        Since = since;
        FormerKey = formerKey;
    }

    /// The data version that took the field's current key.
    public uint Since { get; }

    /// The key data stored before <see cref="Since"/> carries the field under.
    public string FormerKey { get; }
}
