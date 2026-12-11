using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Physics;

/// The per scene physics settings.
///
/// The collision GROUPS are a designer's tool: the names give the matrix's rows meaning in an
/// editor, and a row beyond what the matrix holds collides with everything, so adding a group
/// never silently switches collisions off.
///
/// The lists are OWNED by this block rather than by a manager, because a settings block is one per
/// scene and is a plain object rather than a component in a pool.
[Reflect]
[DisplayName("Physics")]
[Category("Physics")]
public sealed class PhysicsSceneSettings : ISerializable
{
    public Float3 Gravity = new Float3(0.0f, -9.81f, 0.0f);

    public int CollisionSteps = 1;

    public bool DebugDraw;

    // The world's budgets: a scene with more bodies than MaxBodies refuses the rest, saying so.
    // The defaults are PhysicsWorldSettings'; a large level raises them.
    [Range(1, 1048576, 1)]
    public uint MaxBodies = 4096;

    [Range(1, 1048576, 1)]
    public uint MaxBodyPairs = 4096;

    [Range(1, 1048576, 1)]
    public uint MaxContactConstraints = 2048;

    [Hidden]
    public List<string> GroupNames { get; } = [];

    [Hidden]
    public List<uint> GroupCollides { get; } = [];

    /// Whether two groups collide. A row the matrix does not reach collides with everything, which
    /// is what makes an unconfigured scene behave.
    public bool GroupCollidesWith(byte a, byte b)
    {
        if ((a >= GroupCollides.Count) || (b >= GroupCollides.Count))
        {
            return true;
        }

        // BOTH rows have to agree, so a matrix edited on one side only still reads as a refusal
        // rather than depending on which body is asked first.
        return ((GroupCollides[a] & (1u << b)) != 0) && ((GroupCollides[b] & (1u << a)) != 0);
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.Key("gravity");
        Serializing.Serialize(ar, ref Gravity);
        SerializeValue(ar, "collisionSteps", ref CollisionSteps);
        SerializeValue(ar, "debugDraw", ref DebugDraw);

        // Data version 2: the budgets. A version 1 block keeps the defaults.
        if ((ar.Mode == SerializeMode.Write) || (ar.Version >= 2))
        {
            SerializeValue(ar, "maxBodies", ref MaxBodies);
            SerializeValue(ar, "maxBodyPairs", ref MaxBodyPairs);
            SerializeValue(ar, "maxContactConstraints", ref MaxContactConstraints);
        }

        // The Beef hand wrote both array bodies, since its String list owned its elements.
        // Core's own list serializers have the SAME wire shape (a count, then each element
        // through Text or the dispatcher), so these are them.
        ar.Key("groupNames");
        SerializeList(ar, GroupNames);
        ar.Key("groupCollides");
        SerializeList(ar, GroupCollides);
    }
}
