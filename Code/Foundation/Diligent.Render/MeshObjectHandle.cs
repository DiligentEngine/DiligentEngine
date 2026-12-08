using System;

namespace Diligent.Render;

/// An object in a MeshScene: its index and the generation it was made in, so a handle kept past
/// its object's removal reads as gone, never as the object that took its index.
public struct MeshObjectHandle : IEquatable<MeshObjectHandle>
{
    public const uint None = 0xFFFFFFFF;

    public uint Index = None;
    public uint Generation = 0;

    public MeshObjectHandle()
    {
    }

    public MeshObjectHandle(uint index, uint generation)
    {
        Index = index;
        Generation = generation;
    }

    /// Whether the scene ever gave it out: an Add refused returns one unassigned. NOT whether its
    /// object is still there, which is MeshScene.IsValid's question.
    public readonly bool IsAssigned => Index != None;

    public static bool operator ==(MeshObjectHandle a, MeshObjectHandle b) => a.Equals(b);

    public static bool operator !=(MeshObjectHandle a, MeshObjectHandle b) => !a.Equals(b);

    public readonly bool Equals(MeshObjectHandle other) =>
        (Index == other.Index) && (Generation == other.Generation);

    public override readonly bool Equals(object? obj) =>
        (obj is MeshObjectHandle other) && Equals(other);

    /// The Beef's own packing, kept: the pair is a dictionary key within one run, and the two
    /// halves of a 64 bit word cannot collide with one another.
    public override readonly int GetHashCode() =>
        unchecked((int)(((ulong)Generation << 32) | Index));
}
