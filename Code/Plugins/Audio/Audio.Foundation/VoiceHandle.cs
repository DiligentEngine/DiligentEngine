using System;
using Diligent.Core;

namespace Diligent.Audio;

public readonly struct VoiceTag;

/// A voice the engine plays: stale once it stops or is stolen, so a kept copy never reaches the
/// voice that took its place in the fixed pool.
///
/// The engine names its voices with a Core handle (Handle&lt;VoiceTag&gt;) and hands out this copy
/// of it: the same index and generation, and invalid when the generation is nought, as a Core
/// handle is.
public readonly struct VoiceHandle : IEquatable<VoiceHandle>
{
    public VoiceHandle()
    {
        Index = Handle<VoiceTag>.InvalidIndex;
        Generation = 0;
    }

    public VoiceHandle(uint index, uint generation)
    {
        Index = index;
        Generation = generation;
    }

    public uint Index { get; }

    public uint Generation { get; }

    public bool IsValid => Generation != 0;

    /// The Beef wrote `[Commutable]` so it derived the inequality from the one declaration; C#
    /// requires both, and the analyzers require Equals and GetHashCode beside them.
    public static bool operator ==(VoiceHandle a, VoiceHandle b) => a.Equals(b);

    public static bool operator !=(VoiceHandle a, VoiceHandle b) => !a.Equals(b);

    public bool Equals(VoiceHandle other)
        => (Index == other.Index) && (Generation == other.Generation);

    public override bool Equals(object? obj) => obj is VoiceHandle other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Index, Generation);
}
