using System;

namespace Diligent.RenderGraph;

/// A handle to a graph pass.
///
/// No generation: passes live only for the frame they were declared in, and the graph is rebuilt
/// from nothing each time.
public struct PassHandle : IEquatable<PassHandle>
{
    public const uint InvalidIndex = 0xFFFFFFFF;

    public uint Index = InvalidIndex;

    public PassHandle()
    {
    }

    public PassHandle(uint index)
    {
        Index = index;
    }

    /// NEW rather than `default`: Index carries an initialiser, and C# runs those only for `new`,
    /// so a `default` PassHandle would read as index 0 (a real pass) instead of invalid.
    public static PassHandle Invalid => new PassHandle();

    public bool IsValid => Index != InvalidIndex;

    public bool Equals(PassHandle other) => Index == other.Index;

    public override bool Equals(object? obj) => obj is PassHandle other && Equals(other);

    public override int GetHashCode() => (int)Index;

    public static bool operator ==(PassHandle a, PassHandle b) => a.Equals(b);

    public static bool operator !=(PassHandle a, PassHandle b) => !a.Equals(b);
}
