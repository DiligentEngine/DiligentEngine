namespace Diligent.Shaders;

using global::System;

/// Identifies one compiled permutation of a named shader.
///
/// The name is held as a HASH rather than a string so the key is small, copyable and
/// hashable without owning anything, which is what lets it sit in a map alongside a
/// module reference.
public readonly struct ShaderVariantKey : IEquatable<ShaderVariantKey>
{
    public ShaderVariantKey(ulong nameHash, ShaderStage stage, ShaderFlags flags)
    {
        NameHash = nameHash;
        Stage = stage;
        Flags = flags;
    }

    public ulong NameHash { get; }

    public ShaderStage Stage { get; }

    public ShaderFlags Flags { get; }

    /// The Beef's own mixing, kept rather than handed to HashCode.Combine: a key written
    /// into a pack is compared against one computed here, and a hash that changed with the
    /// runtime would be a silent miss rather than a failure.
    public override int GetHashCode()
    {
        int hash = (int)(NameHash ^ (NameHash >> 32));
        hash = unchecked((hash * 31) + (int)Stage);
        hash = unchecked((hash * 31) + (int)Flags);
        return hash;
    }

    public bool Equals(ShaderVariantKey other) =>
        (NameHash == other.NameHash) && (Stage == other.Stage) && (Flags == other.Flags);

    public override bool Equals(object? obj) =>
        (obj is ShaderVariantKey other) && Equals(other);

    public static bool operator ==(ShaderVariantKey a, ShaderVariantKey b) => a.Equals(b);

    public static bool operator !=(ShaderVariantKey a, ShaderVariantKey b) => !a.Equals(b);
}
