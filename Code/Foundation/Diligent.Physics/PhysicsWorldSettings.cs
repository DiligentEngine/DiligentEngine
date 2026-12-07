using System;
using Diligent.Core;

namespace Diligent.Physics;

/// How a world is brought up.
public sealed class PhysicsWorldSettings
{
    /// The most collision groups a body may be assigned to, which is the width of the matrix
    /// below.
    public const int CollisionGroupCount = 32;

    private readonly uint[] m_groupCollides = new uint[CollisionGroupCount];

    public PhysicsWorldSettings() => Array.Fill(m_groupCollides, 0xFFFFFFFF);

    public Float3 Gravity { get; set; } = new Float3(0.0f, -9.81f, 0.0f);

    public uint MaxBodies { get; set; } = 4096;

    public uint MaxBodyPairs { get; set; } = 4096;

    public uint MaxContactConstraints { get; set; } = 2048;

    /// The group matrix: bit j of entry i says group i collides with group j.
    ///
    /// A writer keeps it SYMMETRIC and the filter tests both directions anyway, so a matrix that
    /// disagrees with itself refuses the pair rather than deciding by which body was asked about
    /// first. Everything collides with everything by default.
    public Span<uint> GroupCollides => m_groupCollides;

    public void CopyFrom(PhysicsWorldSettings other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Gravity = other.Gravity;
        MaxBodies = other.MaxBodies;
        MaxBodyPairs = other.MaxBodyPairs;
        MaxContactConstraints = other.MaxContactConstraints;
        other.GroupCollides.CopyTo(m_groupCollides);
    }
}
